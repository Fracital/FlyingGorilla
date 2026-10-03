package api

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"net/http/httptest"
	"net/url"
	"regexp"
	"strings"
	"sync"
	"time"

	"fg-api/internal/runs"
	"github.com/coder/websocket"
)

const (
	socketVersion          = 1
	socketSubprotocol      = "fg.v1"
	socketSubprotocolV2    = "fg.v2"
	defaultSocketMaxBytes  = 64 << 10
	defaultSocketQueue     = 32
	defaultSocketHeartbeat = 20 * time.Second
	// Set when another live socket for the same account holds the play lock.
	socketPlayingHeader = "X-FG-Socket-Playing-Elsewhere"
)

var (
	commandIDPattern = regexp.MustCompile(`^[A-Za-z0-9_-]{1,64}$`)
	operationPattern = regexp.MustCompile(`^[a-z][a-z0-9_.-]{0,63}$`)
)

type socketConfig struct {
	AllowedOrigins  []string
	CommandTimeout  time.Duration
	Heartbeat       time.Duration
	MaxMessageBytes int64
	WriteQueue      int
}

type socketCommand struct {
	Version int             `json:"v"`
	ID      string          `json:"id"`
	Op      string          `json:"op"`
	Body    json.RawMessage `json:"body,omitempty"`
	Auth    string          `json:"auth,omitempty"`
	Binary  bool            `json:"-"`
}

type socketReply struct {
	Version int          `json:"v"`
	ID      string       `json:"id,omitempty"`
	Event   string       `json:"event,omitempty"`
	OK      bool         `json:"ok,omitempty"`
	Body    any          `json:"body,omitempty"`
	Error   *socketError `json:"error,omitempty"`
}

type socketError struct {
	Code    string `json:"code"`
	Message string `json:"message"`
	Status  int    `json:"status,omitempty"`
}

type socketGateway struct {
	api    *API
	config socketConfig
	mutex  sync.Mutex
	peers  map[string]*socketPeer
	// Live play locks: account id -> connection id currently in a run. This is
	// the only thing that gates play, so a dead socket can never hold a lock.
	playing map[string]string
}

type socketPeer struct {
	id        string
	accountID string
	bearer    string
	replies   chan socketReply
}

// playLockHolder reports the connection currently playing for an account,
// dropping the lock if that connection is no longer connected.
func (gateway *socketGateway) playLockHolder(accountID string) string {
	if accountID == "" {
		return ""
	}
	gateway.mutex.Lock()
	defer gateway.mutex.Unlock()
	return gateway.resolvePlayLockLocked(accountID)
}

func (gateway *socketGateway) resolvePlayLockLocked(accountID string) string {
	holder, found := gateway.playing[accountID]
	if !found {
		return ""
	}
	if _, connected := gateway.peers[holder]; !connected {
		delete(gateway.playing, accountID)
		return ""
	}
	return holder
}

func (gateway *socketGateway) acquirePlayLock(accountID, connectionID string) bool {
	if accountID == "" {
		return true
	}
	gateway.mutex.Lock()
	defer gateway.mutex.Unlock()
	if holder := gateway.resolvePlayLockLocked(accountID); holder != "" && holder != connectionID {
		return false
	}
	gateway.playing[accountID] = connectionID
	return true
}

func (gateway *socketGateway) releasePlayLock(accountID, connectionID string) {
	if accountID == "" {
		return
	}
	gateway.mutex.Lock()
	defer gateway.mutex.Unlock()
	if holder, found := gateway.playing[accountID]; found && holder == connectionID {
		delete(gateway.playing, accountID)
	}
}

func newSocketGateway(api *API, config socketConfig) *socketGateway {
	if config.CommandTimeout <= 0 {
		config.CommandTimeout = 5 * time.Second
	}
	if config.Heartbeat <= 0 {
		config.Heartbeat = defaultSocketHeartbeat
	}
	if config.MaxMessageBytes <= 0 {
		config.MaxMessageBytes = defaultSocketMaxBytes
	}
	if config.WriteQueue <= 0 {
		config.WriteQueue = defaultSocketQueue
	}
	return &socketGateway{
		api:     api,
		config:  config,
		peers:   make(map[string]*socketPeer),
		playing: make(map[string]string),
	}
}

func (gateway *socketGateway) ServeHTTP(writer http.ResponseWriter, request *http.Request) {
	if request.Method != http.MethodGet {
		http.Error(writer, "WebSocket upgrade requires GET", http.StatusMethodNotAllowed)
		return
	}
	connection, err := websocket.Accept(writer, request, &websocket.AcceptOptions{
		Subprotocols:   []string{socketSubprotocolV2, socketSubprotocol},
		OriginPatterns: gateway.config.AllowedOrigins,
	})
	if err != nil {
		return
	}
	protocol := connection.Subprotocol()
	if protocol != socketSubprotocol && protocol != socketSubprotocolV2 {
		_ = connection.Close(websocket.StatusPolicyViolation, "fg.v1 or fg.v2 subprotocol required")
		return
	}
	connection.SetReadLimit(gateway.config.MaxMessageBytes)

	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	defer connection.CloseNow()

	connectionID, err := newRunID()
	if err != nil {
		_ = connection.Close(websocket.StatusInternalError, "connection identity unavailable")
		return
	}
	replies := make(chan socketReply, gateway.config.WriteQueue)
	peer := &socketPeer{id: connectionID, replies: replies}
	gateway.mutex.Lock()
	gateway.peers[peer.id] = peer
	gateway.mutex.Unlock()
	defer gateway.disconnect(peer)
	writerDone := make(chan error, 1)
	go func() { writerDone <- gateway.writeLoop(ctx, connection, replies, protocol) }()

	readDone := make(chan error, 1)
	go func() { readDone <- gateway.readLoop(ctx, connection, peer, protocol) }()

	select {
	case <-request.Context().Done():
	case <-writerDone:
	case <-readDone:
	}
	cancel()
}

func (gateway *socketGateway) readLoop(ctx context.Context, connection *websocket.Conn, peer *socketPeer, protocol string) error {
	for {
		messageType, payload, err := connection.Read(ctx)
		if err != nil {
			return err
		}
		var command socketCommand
		var problem *socketError
		if protocol == socketSubprotocolV2 {
			if messageType != websocket.MessageBinary {
				return connection.Close(websocket.StatusUnsupportedData, "binary fg.v2 messages required")
			}
			command, problem = decodeSocketBinaryCommand(payload, gateway.config.MaxMessageBytes)
		} else {
			if messageType != websocket.MessageText {
				return connection.Close(websocket.StatusUnsupportedData, "text JSON messages required")
			}
			command, problem = decodeSocketCommand(payload)
		}
		if problem != nil {
			if protocol == socketSubprotocolV2 && command.ID == "0" {
				return connection.Close(websocket.StatusPolicyViolation, problem.Message)
			}
			if !gateway.enqueueReply(peer.replies, errorReply(command.ID, problem.Code, problem.Message)) {
				return connection.Close(websocket.StatusTryAgainLater, "outbound queue full")
			}
			continue
		}
		if command.Auth == "" {
			command.Auth = peer.bearer
		}

		commandCtx, cancel := context.WithTimeout(ctx, gateway.config.CommandTimeout)
		gateway.bindPeer(commandCtx, peer, command.Auth)
		if command.Op == "run.start" && !gateway.acquirePlayLock(peer.accountID, peer.id) {
			cancel()
			if !gateway.enqueueReply(peer.replies,
				errorReply(command.ID, "run_already_open", "Another device is playing right now")) {
				return connection.Close(websocket.StatusTryAgainLater, "outbound queue full")
			}
			continue
		}
		reply := gateway.dispatch(commandCtx, peer, command)
		cancel()
		if endsRun(command) || (command.Op == "run.start" && !reply.OK) {
			gateway.releasePlayLock(peer.accountID, peer.id)
		}
		if !gateway.enqueueReply(peer.replies, reply) {
			return connection.Close(websocket.StatusTryAgainLater, "outbound queue full")
		}
		if reply.OK && changesAccountState(command) {
			gateway.broadcastStateChanged(peer.accountID, peer.id, command.Op)
		}
		if command.Op == "run.start" || endsRun(command) {
			gateway.broadcastPresence(peer.accountID)
		}
	}
}

// endsRun reports whether a command retires the caller's live play lock.
func endsRun(command socketCommand) bool {
	if command.Op != "run.segment" {
		return false
	}
	var segment struct {
		Final bool `json:"final"`
	}
	return json.Unmarshal(command.Body, &segment) == nil && segment.Final
}

func changesAccountState(command socketCommand) bool {
	switch command.Op {
	case "account.update", "account.delete", "account.username", "account.claim", "account.password",
		"account.passkey.finish", "account.passkey.rename", "account.passkey.delete",
		"account.session.revoke", "account.link_device", "auth.logout", "auth.logout_all",
		"wallet.consume", "inventory.consume", "inventory.open",
		"skins.select", "skins.claim", "skins.upgrade",
		"gatcha.draw", "slot.spin", "stats.endless", "stats.slot",
		"run.bananas":
		return true
	case "run.segment":
		return endsRun(command)
	default:
		return false
	}
}

func (gateway *socketGateway) bindPeer(ctx context.Context, peer *socketPeer, bearer string) {
	if bearer == "" || gateway.api == nil || gateway.api.config.Auth == nil {
		return
	}
	request := httptest.NewRequest(http.MethodGet, "/", nil).WithContext(ctx)
	request.Header.Set("Authorization", "Bearer "+bearer)
	principal, err := gateway.api.config.Auth.principal(request)
	if err != nil {
		return
	}
	peer.bearer = bearer
	previous, released := gateway.setPeerAccount(peer, principal.AccountID)
	if released {
		gateway.abandonOpenRun(previous)
		gateway.broadcastPresence(previous)
	}
}

// setPeerAccount changes a connection's authenticated account atomically. If
// the connection owned the previous account's play lock, the lock is retired
// before the peer can act as the new account.
func (gateway *socketGateway) setPeerAccount(peer *socketPeer, accountID string) (string, bool) {
	gateway.mutex.Lock()
	defer gateway.mutex.Unlock()
	previous := peer.accountID
	if previous == accountID {
		return previous, false
	}
	released := previous != "" && gateway.playing[previous] == peer.id
	if released {
		delete(gateway.playing, previous)
	}
	peer.accountID = accountID
	return previous, released
}

func (gateway *socketGateway) broadcastPresence(accountID string) {
	if accountID == "" {
		return
	}
	gateway.mutex.Lock()
	holder := gateway.resolvePlayLockLocked(accountID)
	recipients := make([]*socketPeer, 0, 2)
	for _, candidate := range gateway.peers {
		if candidate.accountID == accountID {
			recipients = append(recipients, candidate)
		}
	}
	gateway.mutex.Unlock()
	for _, candidate := range recipients {
		gateway.enqueueReply(candidate.replies, socketReply{
			Version: socketVersion,
			Event:   "run.presence",
			Body: map[string]any{
				"active": holder != "",
				"owner":  holder != "" && candidate.id == holder,
			},
		})
	}
}

func (gateway *socketGateway) broadcastStateChanged(accountID, sourcePeerID, reason string) {
	if accountID == "" {
		return
	}
	gateway.mutex.Lock()
	recipients := make([]*socketPeer, 0, 1)
	for _, candidate := range gateway.peers {
		if candidate.accountID == accountID && candidate.id != sourcePeerID {
			recipients = append(recipients, candidate)
		}
	}
	gateway.mutex.Unlock()
	for _, candidate := range recipients {
		gateway.enqueueReply(candidate.replies, socketReply{
			Version: socketVersion,
			Event:   "state.changed",
			Body:    map[string]any{"reason": reason},
		})
	}
}

func (gateway *socketGateway) disconnect(peer *socketPeer) {
	gateway.mutex.Lock()
	delete(gateway.peers, peer.id)
	accountID := peer.accountID
	heldLock := gateway.playing[accountID] == peer.id
	if heldLock {
		delete(gateway.playing, accountID)
	}
	gateway.mutex.Unlock()
	if accountID == "" {
		return
	}
	if heldLock {
		gateway.abandonOpenRun(accountID)
	}
	gateway.broadcastPresence(accountID)
}

func (gateway *socketGateway) abandonOpenRun(accountID string) {
	if accountID == "" || gateway.api == nil || gateway.api.config.Runs == nil {
		return
	}
	ctx, cancel := context.WithTimeout(context.Background(), gateway.config.CommandTimeout)
	defer cancel()
	service := gateway.api.config.Runs
	if open, err := service.Runs.OpenForAccount(ctx, accountID, "level"); err == nil {
		if settleErr := service.Runs.Settle(ctx, open.ID, "abandoned", "", runs.Reward{}); settleErr == nil {
			_ = service.Cache.DeleteRunState(ctx, open.ID)
		}
	}
}

func (gateway *socketGateway) writeLoop(ctx context.Context, connection *websocket.Conn, replies <-chan socketReply, protocol string) error {
	ticker := time.NewTicker(gateway.config.Heartbeat)
	defer ticker.Stop()
	for {
		select {
		case <-ctx.Done():
			return ctx.Err()
		case reply := <-replies:
			messageType := websocket.MessageText
			var payload []byte
			var err error
			if protocol == socketSubprotocolV2 {
				messageType = websocket.MessageBinary
				payload, err = encodeSocketBinaryReply(reply, gateway.config.MaxMessageBytes)
			} else {
				payload, err = json.Marshal(reply)
			}
			if err != nil {
				return err
			}
			writeCtx, cancel := context.WithTimeout(ctx, gateway.config.CommandTimeout)
			err = connection.Write(writeCtx, messageType, payload)
			cancel()
			if err != nil {
				return err
			}
		case <-ticker.C:
			pingCtx, cancel := context.WithTimeout(ctx, gateway.config.CommandTimeout)
			err := connection.Ping(pingCtx)
			cancel()
			if err != nil {
				return err
			}
		}
	}
}

func (gateway *socketGateway) enqueueReply(replies chan<- socketReply, reply socketReply) bool {
	select {
	case replies <- reply:
		return true
	default:
		return false
	}
}

func decodeSocketCommand(payload []byte) (socketCommand, *socketError) {
	var command socketCommand
	decoder := json.NewDecoder(bytes.NewReader(payload))
	decoder.DisallowUnknownFields()
	if err := decoder.Decode(&command); err != nil {
		return command, &socketError{Code: "invalid_envelope", Message: "Command must be one strict JSON object"}
	}
	if err := decoder.Decode(&struct{}{}); !errors.Is(err, io.EOF) {
		return command, &socketError{Code: "invalid_envelope", Message: "Command must contain exactly one JSON object"}
	}
	if command.Version != socketVersion {
		return command, &socketError{Code: "unsupported_version", Message: fmt.Sprintf("Protocol version %d is not supported", command.Version)}
	}
	if !commandIDPattern.MatchString(command.ID) {
		return command, &socketError{Code: "invalid_id", Message: "Command id must be 1-64 URL-safe characters"}
	}
	if !operationPattern.MatchString(command.Op) {
		return command, &socketError{Code: "invalid_operation", Message: "Operation name is invalid"}
	}
	if len(command.Auth) > 4096 {
		return command, &socketError{Code: "invalid_auth", Message: "Authentication value is too large"}
	}
	return command, nil
}

func (gateway *socketGateway) dispatch(ctx context.Context, peer *socketPeer, command socketCommand) socketReply {
	if err := ctx.Err(); err != nil {
		return errorReply(command.ID, "request_timeout", "Command timed out")
	}
	switch command.Op {
	case "hello":
		version := socketVersion
		subprotocol := socketSubprotocol
		if command.Binary {
			version = int(socketBinaryVersion)
			subprotocol = socketSubprotocolV2
		}
		return successReply(command.ID, map[string]any{
			"version":           version,
			"subprotocol":       subprotocol,
			"heartbeat_seconds": int(gateway.config.Heartbeat / time.Second),
			"max_message_bytes": gateway.config.MaxMessageBytes,
		})
	case "ping":
		return successReply(command.ID, map[string]any{"unix_milliseconds": time.Now().UnixMilli()})
	default:
		return gateway.dispatchProduct(ctx, peer, command)
	}
}

type socketRoute struct {
	Method        string
	Path          string
	Authenticated bool
}

var socketRoutes = map[string]socketRoute{
	"config.get":             {http.MethodGet, "/v1/config", false},
	"title.get":              {http.MethodGet, "/v1/title-data", false},
	"auth.anonymous":         {http.MethodPost, "/v2/accounts/anonymous", false},
	"auth.login":             {http.MethodPost, "/v2/auth/login", false},
	"auth.passkey.begin":     {http.MethodPost, "/v2/auth/passkey/begin", false},
	"auth.passkey":           {http.MethodPost, "/v2/auth/passkey", false},
	"auth.refresh":           {http.MethodPost, "/v2/auth/refresh", false},
	"auth.logout":            {http.MethodPost, "/v2/auth/logout", true},
	"auth.logout_all":        {http.MethodPost, "/v2/auth/logout-all", true},
	"account.get":            {http.MethodGet, "/v2/account", true},
	"account.update":         {http.MethodPatch, "/v2/account", true},
	"account.delete":         {http.MethodDelete, "/v2/account", true},
	"account.username":       {http.MethodPatch, "/v2/account/username", true},
	"account.claim":          {http.MethodPost, "/v2/account/claim", true},
	"account.password":       {http.MethodPost, "/v2/account/password", true},
	"account.passkey.begin":  {http.MethodPost, "/v2/account/passkeys/begin", true},
	"account.passkey.finish": {http.MethodPost, "/v2/account/passkeys/finish", true},
	"account.passkeys":       {http.MethodGet, "/v2/account/passkeys", true},
	"account.link_device":    {http.MethodPost, "/v2/account/link-device", true},
	"account.sessions":       {http.MethodGet, "/v2/account/sessions", true},
	"state.get":              {http.MethodGet, "/v2/me", true},
	"wallet.get":             {http.MethodGet, "/v2/wallet", true},
	"wallet.consume":         {http.MethodPost, "/v2/wallet/consume", true},
	"inventory.get":          {http.MethodGet, "/v2/inventory", true},
	"inventory.consume":      {http.MethodPost, "/v2/inventory/consume", true},
	"inventory.open":         {http.MethodPost, "/v2/inventory/open", true},
	"skins.get":              {http.MethodGet, "/v2/skins", true},
	"skins.select":           {http.MethodPost, "/v2/skins/select", true},
	"skins.claim":            {http.MethodPost, "/v2/skins/claim", true},
	"skins.upgrade":          {http.MethodPost, "/v2/skins/upgrade", true},
	"gatcha.draw":            {http.MethodPost, "/v2/gatcha/draw", true},
	"slot.spin":              {http.MethodPost, "/v2/slot/spin", true},
	"slot.chest":             {http.MethodPost, "/v2/slot/chest", true},
	"wallet.banana_value":    {http.MethodPost, "/v2/wallet/banana-value", true},
	"stats.endless":          {http.MethodPost, "/v2/socket/stats/endless", true},
	"stats.slot":             {http.MethodPost, "/v2/socket/stats/slot", true},
	"run.bananas":            {http.MethodPost, "/v2/runs/bananas", true},
	"leaderboard.get":        {http.MethodGet, "/v2/leaderboard", false},
	"leaderboard.self":       {http.MethodGet, "/v2/leaderboard/me", true},
	"run.start":              {http.MethodPost, "/v2/runs/start", true},
}

func (gateway *socketGateway) dispatchProduct(ctx context.Context, peer *socketPeer, command socketCommand) socketReply {
	route, found := socketRoutes[command.Op]
	if !found {
		if command.Op == "account.session.revoke" {
			return gateway.dispatchDynamic(ctx, peer, command, http.MethodDelete, "/v2/account/sessions/", "session_id")
		}
		if command.Op == "account.passkey.rename" {
			return gateway.dispatchDynamic(ctx, peer, command, http.MethodPatch, "/v2/account/passkeys/", "credential_id")
		}
		if command.Op == "account.passkey.delete" {
			return gateway.dispatchDynamic(ctx, peer, command, http.MethodDelete, "/v2/account/passkeys/", "credential_id")
		}
		if command.Op == "run.segment" {
			return gateway.dispatchDynamic(ctx, peer, command, http.MethodPost, "/v2/runs/", "run_id")
		}
		return errorReply(command.ID, "unknown_operation", "Operation is not available")
	}
	if route.Authenticated && command.Auth == "" {
		return errorReply(command.ID, "unauthorized", "Valid bearer token required")
	}
	if route.Method == http.MethodGet {
		path, problem := socketGETPath(route.Path, command.Body)
		if problem != nil {
			return errorReply(command.ID, problem.Code, problem.Message)
		}
		route.Path = path
		command.Body = nil
	}
	return gateway.invokeRoute(ctx, peer, command, route.Method, route.Path, command.Body)
}

func socketGETPath(path string, body json.RawMessage) (string, *socketError) {
	if len(body) == 0 || bytes.Equal(bytes.TrimSpace(body), []byte(`{}`)) {
		if strings.HasPrefix(path, "/v2/leaderboard") {
			return path + "?mode=level", nil
		}
		return path, nil
	}
	var values map[string]json.RawMessage
	if problem := decodeSocketBody(body, &values); problem != nil {
		return "", problem
	}
	query := url.Values{}
	for key, raw := range values {
		var value any
		decoder := json.NewDecoder(bytes.NewReader(raw))
		decoder.UseNumber()
		if err := decoder.Decode(&value); err != nil {
			return "", &socketError{Code: "invalid_request", Message: "GET command values must be scalar"}
		}
		switch typed := value.(type) {
		case string:
			query.Set(key, typed)
		case json.Number:
			query.Set(key, typed.String())
		case bool:
			query.Set(key, fmt.Sprint(typed))
		default:
			return "", &socketError{Code: "invalid_request", Message: "GET command values must be scalar"}
		}
	}
	if strings.HasPrefix(path, "/v2/leaderboard") && query.Get("mode") == "" {
		query.Set("mode", "level")
	}
	return path + "?" + query.Encode(), nil
}

func (gateway *socketGateway) dispatchDynamic(ctx context.Context, peer *socketPeer, command socketCommand, method, prefix, field string) socketReply {
	if command.Auth == "" {
		return errorReply(command.ID, "unauthorized", "Valid bearer token required")
	}
	var values map[string]json.RawMessage
	if problem := decodeSocketBody(command.Body, &values); problem != nil {
		return errorReply(command.ID, problem.Code, problem.Message)
	}
	var identifier string
	if err := json.Unmarshal(values[field], &identifier); err != nil || identifier == "" || strings.Contains(identifier, "/") {
		return errorReply(command.ID, "invalid_request", field+" is required")
	}
	delete(values, field)
	body, _ := json.Marshal(values)
	path := prefix + url.PathEscape(identifier)
	if command.Op == "run.segment" {
		path += "/segments"
	}
	return gateway.invokeRoute(ctx, peer, command, method, path, body)
}

func decodeSocketBody(body json.RawMessage, target any) *socketError {
	if len(body) == 0 {
		body = []byte(`{}`)
	}
	decoder := json.NewDecoder(bytes.NewReader(body))
	decoder.DisallowUnknownFields()
	if err := decoder.Decode(target); err != nil {
		return &socketError{Code: "invalid_request", Message: "Command body is invalid"}
	}
	if err := decoder.Decode(&struct{}{}); !errors.Is(err, io.EOF) {
		return &socketError{Code: "invalid_request", Message: "Command body must contain one JSON value"}
	}
	return nil
}

func (gateway *socketGateway) invokeRoute(ctx context.Context, peer *socketPeer, command socketCommand, method, path string, body json.RawMessage) socketReply {
	if len(body) == 0 {
		body = []byte(`{}`)
	}
	request := httptest.NewRequest(method, path, bytes.NewReader(body)).WithContext(ctx)
	request.Header.Set("Content-Type", "application/json")
	if peer != nil {
		if holder := gateway.playLockHolder(peer.accountID); holder != "" && holder != peer.id {
			request.Header.Set(socketPlayingHeader, "1")
		}
	}
	if command.Auth != "" {
		request.Header.Set("Authorization", "Bearer "+command.Auth)
	}
	response := httptest.NewRecorder()
	gateway.api.serve(response, request)

	var payload any
	if response.Body.Len() > 0 {
		if err := json.Unmarshal(response.Body.Bytes(), &payload); err != nil {
			return errorReply(command.ID, "invalid_response", "Server produced an invalid response")
		}
	}
	if response.Code >= 200 && response.Code < 300 {
		return successReply(command.ID, payload)
	}
	var problem struct {
		Error socketError `json:"error"`
	}
	if err := json.Unmarshal(response.Body.Bytes(), &problem); err != nil || problem.Error.Code == "" {
		return errorReply(command.ID, "unavailable", "Service temporarily unavailable")
	}
	return socketReply{Version: socketVersion, ID: command.ID, OK: false, Error: &socketError{
		Code: problem.Error.Code, Message: problem.Error.Message, Status: response.Code,
	}}
}

func successReply(id string, body any) socketReply {
	return socketReply{Version: socketVersion, ID: id, OK: true, Body: body}
}

func errorReply(id, code, message string) socketReply {
	return socketReply{Version: socketVersion, ID: id, OK: false, Error: &socketError{Code: code, Message: message}}
}
