package api

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"io"
	"mime"
	"net/http"
	"net/netip"
	"net/url"
	"strconv"
	"strings"
	"time"
	"unicode/utf8"

	bolt "go.etcd.io/bbolt"
)

type HTTPConfig struct {
	RequestTimeout time.Duration
	RatePerMinute  int
	RateCapacity   int
	TrustedProxy   netip.Prefix
	Loot           *LootConfig
	// Nil until the Postgres-backed account system is in the boot path.
	Auth *AuthService
	// Nil when GorillaEye has no simulation config and run validation is off.
	Runs *RunService
}

type API struct {
	store   *Store
	limiter *limiter
	config  HTTPConfig
}

func NewHandler(store *Store, config HTTPConfig) http.Handler {
	if config.RequestTimeout <= 0 {
		config.RequestTimeout = 5 * time.Second
	}
	if config.RatePerMinute <= 0 {
		config.RatePerMinute = 120
	}
	if config.RateCapacity <= 0 {
		config.RateCapacity = 4096
	}
	service := &API{store, newLimiter(config.RatePerMinute, config.RateCapacity), config}
	timed := http.TimeoutHandler(http.HandlerFunc(service.serve), config.RequestTimeout, `{"error":{"code":"request_timeout","message":"Request timed out; retry with the same idempotency key"}}`)
	return http.HandlerFunc(func(writer http.ResponseWriter, request *http.Request) {
		writer.Header().Set("Content-Type", "application/json; charset=utf-8")
		writer.Header().Set("Cache-Control", "no-store")
		writer.Header().Set("X-Content-Type-Options", "nosniff")
		timed.ServeHTTP(writer, request)
	})
}

func writeJSON(writer http.ResponseWriter, status int, value any) {
	writer.WriteHeader(status)
	_ = json.NewEncoder(writer).Encode(value)
}

func writeError(writer http.ResponseWriter, err error) {
	problem := &apiError{503, "unavailable", "Service temporarily unavailable; retry safely"}
	var known *apiError
	if errors.As(err, &known) {
		problem = known
	}
	if errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded) {
		problem = &apiError{503, "request_timeout", "Request timed out; retry safely"}
	}
	if problem.Status == 401 {
		writer.Header().Set("WWW-Authenticate", "Bearer")
	}
	writeJSON(writer, problem.Status, map[string]any{"error": map[string]string{"code": problem.Code, "message": problem.Message}})
}

func decode(writer http.ResponseWriter, request *http.Request, target any, fields ...string) error {
	return decodeLimited(writer, request, 4096, target, fields...)
}

func decodeLimited(writer http.ResponseWriter, request *http.Request, limit int64, target any, fields ...string) error {
	mediaType, _, err := mime.ParseMediaType(request.Header.Get("Content-Type"))
	if err != nil || mediaType != "application/json" {
		return fault(415, "unsupported_media_type", "Content-Type must be application/json")
	}
	data, err := io.ReadAll(http.MaxBytesReader(writer, request.Body, limit))
	if err != nil {
		var tooLarge *http.MaxBytesError
		if errors.As(err, &tooLarge) {
			return fault(413, "body_too_large", "JSON body exceeds "+strconv.FormatInt(limit, 10)+" bytes")
		}
		return fault(400, "invalid_json", "Could not read JSON body")
	}
	invalid := func() error {
		return fault(400, "invalid_json", "Expected one JSON object with exactly the required fields and valid types")
	}
	if !utf8.Valid(data) {
		return invalid()
	}
	decoder := json.NewDecoder(bytes.NewReader(data))
	opening, err := decoder.Token()
	if err != nil || opening != json.Delim('{') {
		return invalid()
	}
	allowed := make(map[string]bool, len(fields))
	required := make(map[string]bool, len(fields))
	for _, field := range fields {
		name := strings.TrimSuffix(field, "?")
		allowed[name] = true
		if name == field {
			required[name] = true
		}
	}
	seen := make(map[string]bool, len(fields))
	for decoder.More() {
		keyToken, err := decoder.Token()
		if err != nil {
			return invalid()
		}
		key, ok := keyToken.(string)
		if !ok || !allowed[key] || seen[key] {
			return invalid()
		}
		seen[key] = true
		var value json.RawMessage
		if err := decoder.Decode(&value); err != nil || bytes.Equal(bytes.TrimSpace(value), []byte("null")) {
			return invalid()
		}
	}
	if closing, err := decoder.Token(); err != nil || closing != json.Delim('}') {
		return invalid()
	}
	if _, err := decoder.Token(); err != io.EOF {
		return invalid()
	}
	for field := range required {
		if !seen[field] {
			return invalid()
		}
	}
	if err := json.Unmarshal(data, target); err != nil {
		return invalid()
	}
	return nil
}

func (service *API) serve(writer http.ResponseWriter, request *http.Request) {
	path := request.URL.Path
	if path == "/healthz" || path == "/readyz" {
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		if path == "/readyz" {
			if err := service.store.Ready(); err != nil {
				writeError(writer, err)
				return
			}
		}
		writeJSON(writer, 200, map[string]string{"status": "ok"})
		return
	}
	ip := clientIP(request, service.config.TrustedProxy)
	if !service.limiter.allow(ip, time.Now()) {
		writer.Header().Set("Retry-After", "60")
		writeError(writer, fault(429, "rate_limited", "Request rate exceeded; retry later"))
		return
	}
	ctx := request.Context()
	if service.config.Auth != nil && service.config.Auth.handles(path) {
		service.config.Auth.serve(writer, request, ip)
		return
	}
	if service.config.Runs != nil && service.config.Runs.handles(path) {
		service.config.Runs.serve(writer, request)
		return
	}
	if path == "/v1/config" || path == "/v1/leaderboard/status" {
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		if path == "/v1/config" {
			writeJSON(writer, 200, map[string]any{"values": reconstructedConfig(), "source": "reconstructed_defaults"})
		} else {
			writeJSON(writer, 200, map[string]any{"period": "all_time", "next_reset": nil, "rewards_enabled": false, "rank_promotions_enabled": false, "reason": "Original season schedule, promotion rules and reward grants are unavailable"})
		}
		return
	}
	if path == "/v1/title-data" {
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		writeJSON(writer, 200, map[string]any{"source": "reconstructed_shipped_defaults", "config": reconstructedConfig(), "reset_policy": "all_time", "rewards_status": "original_rules_unavailable"})
		return
	}
	if path == "/v1/players" || path == "/v1/players/recover" {
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		var body struct {
			DisplayName     string `json:"display_name"`
			RegistrationKey string `json:"registration_key"`
		}
		if err := decode(writer, request, &body, "display_name", "registration_key"); err != nil {
			writeError(writer, err)
			return
		}
		reply, err := service.store.register(ctx, body.DisplayName, body.RegistrationKey, path == "/v1/players/recover")
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, reply)
		return
	}
	if path == "/v1/leaderboard" {
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		limit, offset, err := pagination(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		mode, class, err := boardQuery(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		entries, err := service.store.Board(ctx, mode, class, limit, offset, "")
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{"entries": entries})
		return
	}
	if path != "/v1/inventory" && path != "/v1/inventory/consume" && path != "/v1/inventory/open" && path != "/v1/catalog" && path != "/v1/stats/slot" && path != "/v1/stats/level" && path != "/v1/stats/endless" && path != "/v1/me" && path != "/v1/leaderboard/me" {
		writeError(writer, fault(404, "not_found", "Route not found"))
		return
	}
	authorization := request.Header.Get("Authorization")
	if !strings.HasPrefix(authorization, "Bearer ") {
		writeError(writer, fault(401, "unauthorized", "Valid bearer token required"))
		return
	}
	id, err := service.store.Authenticate(ctx, strings.TrimPrefix(authorization, "Bearer "))
	if err != nil {
		writeError(writer, err)
		return
	}
	switch path {
	case "/v1/inventory":
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		items := make([]InventoryItem, 0)
		err := service.store.db.View(func(tx *bolt.Tx) error {
			var player playerRecord
			if err := get(tx, "players", id, &player); err != nil {
				return err
			}
			for _, item := range player.Items {
				if item.RemainingUses > 0 {
					items = append(items, item)
				}
			}
			return ctx.Err()
		})
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{"inventory": items})
	case "/v1/catalog":
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		writeError(writer, fault(503, "catalog_unavailable", "Original catalog and purchase definitions are unavailable"))
	case "/v1/inventory/open":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		var body OpenContainerRequest
		if err := decode(writer, request, &body, "instance_id", "key_instance_id?", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		if body.InstanceID == "" || !validIdempotency(body.IdempotencyKey) {
			writeError(writer, fault(400, "invalid_request", "Item and idempotency key required"))
			return
		}
		reply, err := service.store.OpenContainer(ctx, id, body, service.config.Loot)
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, reply)
	case "/v1/inventory/consume":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		var body struct {
			InstanceID     string `json:"instance_id"`
			IdempotencyKey string `json:"idempotency_key"`
		}
		if err := decode(writer, request, &body, "instance_id", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		if body.InstanceID == "" || !validIdempotency(body.IdempotencyKey) {
			writeError(writer, fault(400, "invalid_request", "Item and idempotency key required"))
			return
		}
		var reply ConsumeResult
		err := service.store.update(ctx, func(tx *bolt.Tx) error {
			var player playerRecord
			if err := get(tx, "players", id, &player); err != nil {
				return err
			}
			key := digest(body.IdempotencyKey)
			if previous, exists := player.Consumes[key]; exists {
				if previous.InstanceID != body.InstanceID {
					return fault(409, "idempotency_conflict", "Consumption key belongs to another item")
				}
				reply = previous
				return nil
			}
			item, exists := player.Items[body.InstanceID]
			if !exists || item.RemainingUses < 1 {
				return fault(404, "item_not_owned", "No remaining owned item")
			}
			if item.ItemID != "gold_x2" && item.ItemID != "diamond_x2" {
				return fault(501, "item_rules_unavailable", "Consumption rules for this item are unavailable")
			}
			item.RemainingUses--
			player.Items[body.InstanceID] = item
			reply = ConsumeResult{item.InstanceID, item.RemainingUses}
			if player.Consumes == nil {
				player.Consumes = make(map[string]ConsumeResult)
			}
			player.Consumes[key] = reply
			return put(tx, "players", id, player)
		})
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{"consumed": reply})
	case "/v1/stats/slot":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		var body struct {
			Level int `json:"level"`
		}
		if err := decode(writer, request, &body, "level"); err != nil {
			writeError(writer, err)
			return
		}
		player, err := service.store.SlotLevel(ctx, id, body.Level)
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{"player": player})
	case "/v1/me":
		switch request.Method {
		case http.MethodGet:
			reply, err := service.store.Me(ctx, id)
			if err != nil {
				writeError(writer, err)
				return
			}
			writeJSON(writer, 200, reply)
		case http.MethodPatch:
			var body struct {
				DisplayName string `json:"display_name"`
			}
			if err := decode(writer, request, &body, "display_name"); err != nil {
				writeError(writer, err)
				return
			}
			player, err := service.store.Rename(ctx, id, body.DisplayName)
			if err != nil {
				writeError(writer, err)
				return
			}
			writeJSON(writer, 200, map[string]any{"player": player})
		default:
			methodError(writer, "GET, PATCH")
		}
	case "/v1/leaderboard/me":
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		mode, class, err := boardQuery(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		entries, err := service.store.Board(ctx, mode, class, 1, 0, id)
		if err != nil {
			writeError(writer, err)
			return
		}
		if len(entries) != 1 {
			writeJSON(writer, 200, map[string]any{"entry": nil})
			return
		}
		writeJSON(writer, 200, map[string]any{"entry": entries[0]})
	case "/v1/stats/level":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		var body struct {
			Level int `json:"level"`
		}
		if err := decode(writer, request, &body, "level"); err != nil {
			writeError(writer, err)
			return
		}
		reply, err := service.store.SubmitLevel(ctx, id, body.Level)
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, reply)
	case "/v1/stats/endless":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		var body struct {
			Score          int    `json:"score"`
			IdempotencyKey string `json:"idempotency_key"`
		}
		if err := decode(writer, request, &body, "score", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		reply, err := service.store.SubmitEndless(ctx, id, body.Score, body.IdempotencyKey)
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, reply)
	default:
		writeError(writer, fault(404, "not_found", "Route not found"))
	}
}

func methodError(writer http.ResponseWriter, allowed string) {
	writer.Header().Set("Allow", allowed)
	writeError(writer, fault(405, "method_not_allowed", "Method not allowed"))
}
func pagination(request *http.Request) (int, int, error) {
	values, err := url.ParseQuery(request.URL.RawQuery)
	limit, offset := 100, 0
	for name, list := range values {
		if (name == "mode" || name == "class") && len(list) == 1 {
			continue
		}
		if len(list) != 1 || (name != "limit" && name != "offset") {
			return 0, 0, fault(400, "invalid_pagination", "Use a single limit and offset")
		}
		value, parseErr := strconv.Atoi(list[0])
		if parseErr != nil {
			err = parseErr
			break
		}
		if name == "limit" {
			limit = value
		} else {
			offset = value
		}
	}
	if err != nil || limit < 1 || limit > 100 || offset < 0 {
		return 0, 0, fault(400, "invalid_pagination", "limit must be 1 to 100; offset must be nonnegative")
	}
	return limit, offset, nil
}

func boardQuery(request *http.Request) (string, *int, error) {
	if _, _, err := pagination(request); err != nil {
		return "", nil, err
	}
	values := request.URL.Query()
	mode := values.Get("mode")
	var class *int
	if values.Has("class") {
		parsed, err := strconv.Atoi(values.Get("class"))
		if err != nil {
			return "", nil, fault(400, "invalid_board", "Invalid class")
		}
		class = &parsed
	}
	return mode, class, nil
}
