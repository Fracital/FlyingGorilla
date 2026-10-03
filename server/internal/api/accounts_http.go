package api

import (
	"bytes"
	"context"
	"crypto/sha256"
	"encoding/json"
	"errors"
	"net/http"
	"strings"
	"time"

	"fg-api/internal/accounts"
	"fg-api/internal/auth"
	"fg-api/internal/economy"
	"fg-api/internal/inventory"
	"fg-api/internal/loot"
	"fg-api/internal/passkeys"
	"fg-api/internal/runs"
	"fg-api/internal/skins"
	"fg-api/internal/slot"
)

// Revocations is the denylist that makes stateless access tokens revocable.
type Revocations interface {
	RevokeSession(ctx context.Context, sessionID string, ttl time.Duration) error
	SessionRevoked(ctx context.Context, sessionID string) (bool, error)
}

// AuthService serves the account and session routes.
type AuthService struct {
	Accounts    *accounts.Store
	Economy     *economy.Store
	Inventory   *inventory.Store
	Loot        *loot.Store
	Runs        *runs.Store
	Skins       *skins.Store
	Slot        *slot.Store
	Tokens      *auth.Tokens
	Revocations Revocations
	Argon2      auth.Argon2Params
	Passkeys    *passkeys.Service
}

type tokenPair struct {
	AccessToken  string `json:"access_token"`
	RefreshToken string `json:"refresh_token"`
	ExpiresIn    int    `json:"expires_in"`
	SessionID    string `json:"session_id"`
}

type passkeyAssertionRequest struct {
	CeremonyID string          `json:"ceremony_id"`
	Credential json.RawMessage `json:"credential"`
}

func accountView(account accounts.Account) map[string]any {
	view := map[string]any{
		"id":           account.ID,
		"display_name": account.DisplayName,
		"is_anonymous": account.IsAnonymous,
		"created_at":   account.CreatedAt.UTC().Format(time.RFC3339),
	}
	if account.Username != "" {
		view["username"] = account.Username
	}
	return view
}

func ipDigest(ip string) []byte {
	if ip == "" {
		return nil
	}
	sum := sha256.Sum256([]byte("fg-api/ip/v1:" + ip))
	return sum[:]
}

// storeFault maps store errors to client-facing problems without leaking which
// half of a credential pair was wrong.
func storeFault(err error) error {
	switch {
	case errors.Is(err, accounts.ErrNotFound):
		return fault(404, "account_not_found", "Account not found")
	case errors.Is(err, accounts.ErrUsernameTaken):
		return fault(409, "username_taken", "That username is already taken")
	case errors.Is(err, accounts.ErrAlreadyClaimed):
		return fault(409, "already_claimed", "This account already has a username and password")
	case errors.Is(err, accounts.ErrNotClaimed):
		return fault(409, "not_claimed", "Set a username and password first")
	case errors.Is(err, accounts.ErrDisabled):
		return fault(403, "account_disabled", "This account is disabled")
	case errors.Is(err, accounts.ErrDeviceLinked):
		return fault(409, "device_linked", "That device is already linked to another account")
	case errors.Is(err, accounts.ErrSessionNotFound):
		return fault(401, "invalid_refresh_token", "Refresh token is invalid or expired")
	case errors.Is(err, accounts.ErrSessionReplayed):
		return fault(401, "refresh_token_reused", "Refresh token was already used; all sessions in this family were signed out")
	case errors.Is(err, accounts.ErrIdempotencyConflict):
		return fault(409, "idempotency_conflict", "That idempotency key was already used with a different value")
	}
	return err
}

func passwordFault(err error) error {
	switch {
	case errors.Is(err, auth.ErrPasswordTooShort), errors.Is(err, auth.ErrPasswordTooLong),
		errors.Is(err, auth.ErrPasswordCommon), errors.Is(err, auth.ErrPasswordControl):
		return fault(400, "weak_password", err.Error())
	case errors.Is(err, auth.ErrInvalidUsername), errors.Is(err, auth.ErrReservedUsername):
		return fault(400, "invalid_username", err.Error())
	}
	return err
}

func inventoryFault(err error) error {
	switch {
	case errors.Is(err, inventory.ErrInvalidRequest):
		return fault(400, "invalid_request", "instance_id and an idempotency_key of 8-128 characters are required")
	case errors.Is(err, inventory.ErrItemNotOwned):
		return fault(409, "item_not_owned", "You do not own an openable copy of that item")
	case errors.Is(err, inventory.ErrKeyNotOwned):
		return fault(409, "key_not_owned", "That container needs a key you own")
	case errors.Is(err, inventory.ErrUnknownTable), errors.Is(err, loot.ErrUnknownContainer):
		return fault(409, "not_a_container", "That item cannot be opened")
	// Fail closed: the chest is still owned and can be opened once a revision is active.
	case errors.Is(err, inventory.ErrRulesUnavailable), errors.Is(err, loot.ErrNoActiveRevision):
		return fault(503, "loot_unavailable", "Chest opening is temporarily unavailable")
	case errors.Is(err, inventory.ErrInventoryLimit):
		return fault(409, "inventory_limit", "You already hold the maximum of that reward")
	case errors.Is(err, inventory.ErrIdempotencyConflict):
		return fault(409, "idempotency_conflict", "That idempotency key was already used with a different request")
	}
	return err
}

func economyFault(err error) error {
	switch {
	case errors.Is(err, economy.ErrInvalidRequest):
		return fault(400, "invalid_amount", "Currency amount must be positive and normalized")
	case errors.Is(err, economy.ErrNotFound):
		return fault(404, "account_not_found", "Account not found")
	case errors.Is(err, economy.ErrInsufficientBalance):
		return fault(409, "insufficient_balance", "You do not have enough currency")
	case errors.Is(err, economy.ErrIdempotencyConflict):
		return fault(409, "idempotency_conflict", "That idempotency key was already used with a different operation")
	}
	return err
}

func skinFault(err error) error {
	switch {
	case errors.Is(err, skins.ErrInvalidRequest):
		return fault(400, "invalid_gatcha_request", "count must be 1-10 and idempotency_key must be 8-128 characters")
	case errors.Is(err, skins.ErrNotFound):
		return fault(404, "account_not_found", "Account not found")
	case errors.Is(err, skins.ErrNotOwned):
		return fault(409, "skin_not_owned", "That cosmetic is not owned")
	case errors.Is(err, skins.ErrNotEligible):
		return fault(409, "skin_not_eligible", "That cosmetic's unlock requirement has not been met")
	case errors.Is(err, skins.ErrInsufficientCandy):
		return fault(409, "insufficient_candy", "That gorilla does not have enough candy")
	case errors.Is(err, skins.ErrMaxLevel):
		return fault(409, "max_skin_level", "That gorilla is already at maximum level")
	case errors.Is(err, skins.ErrCatalogUnavailable):
		return fault(503, "skin_catalog_unavailable", "Skin draw catalog is unavailable")
	case errors.Is(err, skins.ErrIdempotencyConflict):
		return fault(409, "idempotency_conflict", "That idempotency key was already used with a different draw")
	case errors.Is(err, economy.ErrInsufficientBalance):
		return fault(409, "insufficient_balance", "You do not have enough diamonds")
	case errors.Is(err, economy.ErrInvalidRequest):
		return fault(400, "invalid_amount", "Gatcha cost is invalid")
	}
	return err
}

func slotFault(err error) error {
	switch {
	case errors.Is(err, slot.ErrInvalidRequest):
		return fault(400, "invalid_slot_request", "grade must be 0-100 and idempotency_key must be 8-128 characters")
	case errors.Is(err, slot.ErrNotFound):
		return fault(404, "account_not_found", "Account not found")
	case errors.Is(err, slot.ErrIdempotencyConflict):
		return fault(409, "idempotency_conflict", "That idempotency key was already used with a different spin")
	case errors.Is(err, economy.ErrInsufficientBalance):
		return fault(409, "insufficient_balance", "You do not have enough gold")
	case errors.Is(err, economy.ErrInvalidRequest):
		return fault(400, "invalid_amount", "Slot cost is invalid")
	}
	return err
}

// issue mints an access token plus a brand-new refresh-token family.
func earnedChest(chest *accounts.EarnedChest) *InventoryItem {
	if chest == nil {
		return nil
	}
	return &InventoryItem{
		ItemID:        chest.ItemID,
		InstanceID:    chest.InstanceID,
		RemainingUses: chest.RemainingUses,
	}
}

func (service *AuthService) issue(ctx context.Context, account accounts.Account, request *http.Request, ip string) (tokenPair, error) {
	refresh, err := auth.NewRefreshToken()
	if err != nil {
		return tokenPair{}, err
	}
	session, err := service.Accounts.CreateSession(ctx, account.ID, refresh.Digest,
		service.Tokens.RefreshTTL(), request.UserAgent(), ipDigest(ip))
	if err != nil {
		return tokenPair{}, storeFault(err)
	}
	access, claims, err := service.Tokens.MintAccess(auth.Principal{
		AccountID: account.ID, SessionID: session.ID, IsAnonymous: account.IsAnonymous,
	})
	if err != nil {
		return tokenPair{}, err
	}
	return tokenPair{
		AccessToken:  access,
		RefreshToken: refresh.Plaintext,
		ExpiresIn:    int(claims.ExpiresAt - claims.IssuedAt),
		SessionID:    session.ID,
	}, nil
}

// revoke best-effort adds sessions to the denylist for as long as an access
// token could still be live.
func (service *AuthService) revoke(ctx context.Context, sessionIDs ...string) {
	if service.Revocations == nil {
		return
	}
	for _, id := range sessionIDs {
		if id == "" {
			continue
		}
		_ = service.Revocations.RevokeSession(ctx, id, service.Tokens.AccessTTL())
	}
}

func (service *AuthService) principal(request *http.Request) (auth.Principal, error) {
	authorization := request.Header.Get("Authorization")
	if !strings.HasPrefix(authorization, "Bearer ") {
		return auth.Principal{}, fault(401, "unauthorized", "Valid bearer token required")
	}
	principal, err := service.Tokens.VerifyAccess(request.Context(), strings.TrimPrefix(authorization, "Bearer "), service.Revocations)
	if err != nil {
		return auth.Principal{}, fault(401, "unauthorized", "Access token is invalid, expired, or signed out")
	}
	return principal, nil
}

func (service *AuthService) passkeyUser(ctx context.Context, account accounts.Account) (passkeys.User, error) {
	if service.Passkeys == nil {
		return passkeys.User{}, passkeys.ErrDisabled
	}
	return service.Passkeys.Store.User(ctx, account.ID, account.Username, account.DisplayName, service.Passkeys.Config.RPID)
}

func passkeyFault(err error) error {
	if errors.Is(err, passkeys.ErrDisabled) {
		return fault(404, "passkeys_disabled", "Passkeys are not enabled")
	}
	if errors.Is(err, passkeys.ErrInvalidCeremony) {
		return fault(400, "invalid_passkey_ceremony", "Passkey ceremony is invalid or expired")
	}
	if errors.Is(err, passkeys.ErrInvalidName) {
		return fault(400, "invalid_passkey_name", "Passkey name must be 1 to 32 characters")
	}
	if errors.Is(err, passkeys.ErrNotFound) {
		return fault(404, "passkey_not_found", "Passkey was not found")
	}
	return fault(400, "invalid_passkey", "Passkey response could not be validated")
}

// handles reports whether this service owns the path. The account system is
// Postgres-backed and lives on /v2; /v1 stays with the legacy bbolt store.
func (service *AuthService) handles(path string) bool {
	return path == "/v2/accounts/anonymous" ||
		path == "/v2/me" ||
		path == "/v2/wallet" ||
		path == "/v2/wallet/banana-value" ||
		path == "/v2/wallet/consume" ||
		path == "/v2/skins" ||
		path == "/v2/skins/select" ||
		path == "/v2/skins/claim" ||
		path == "/v2/skins/upgrade" ||
		path == "/v2/gatcha/draw" ||
		path == "/v2/slot/spin" ||
		path == "/v2/slot/chest" ||
		path == "/v2/runs/bananas" ||
		path == "/v2/socket/stats/endless" ||
		path == "/v2/socket/stats/slot" ||
		path == "/v2/inventory" ||
		path == "/v2/inventory/consume" ||
		path == "/v2/inventory/open" ||
		path == "/v2/leaderboard" ||
		path == "/v2/leaderboard/me" ||
		path == "/v2/account" ||
		strings.HasPrefix(path, "/v2/account/") ||
		strings.HasPrefix(path, "/v2/auth/")
}

func (service *AuthService) serve(writer http.ResponseWriter, request *http.Request, ip string) {
	ctx := request.Context()
	path := request.URL.Path

	switch path {
	case "/v2/accounts/anonymous":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		var body struct {
			DeviceKey string `json:"device_key"`
		}
		if err := decode(writer, request, &body, "device_key"); err != nil {
			writeError(writer, err)
			return
		}
		deviceDigest, err := auth.DeviceKeyDigest(body.DeviceKey)
		if err != nil {
			writeError(writer, fault(400, "invalid_device_key", "device_key must be 64 hex characters"))
			return
		}
		displayName, err := auth.GenerateDisplayName()
		if err != nil {
			writeError(writer, err)
			return
		}
		account, created, err := service.Accounts.EnsureAnonymous(ctx, deviceDigest, displayName)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		if !created {
			_ = service.Accounts.TouchDevice(ctx, deviceDigest)
		}
		tokens, err := service.issue(ctx, account, request, ip)
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{"account": accountView(account), "tokens": tokens, "created": created})

	case "/v2/leaderboard":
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
		entries, err := service.leaderboard(ctx, mode, class, limit, offset, "")
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{"entries": entries})

	case "/v2/leaderboard/me":
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		mode, class, err := boardQuery(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		entries, err := service.leaderboard(ctx, mode, class, 1, 0, principal.AccountID)
		if err != nil {
			writeError(writer, err)
			return
		}
		if len(entries) == 0 {
			writeJSON(writer, 200, map[string]any{"entry": nil})
			return
		}
		writeJSON(writer, 200, map[string]any{"entry": entries[0]})

	// Banana Rush has no validated run, so this is how its pickups are committed.
	case "/v2/runs/bananas":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Economy == nil {
			writeError(writer, fault(503, "wallet_unavailable", "Wallet service is unavailable"))
			return
		}
		var body struct {
			Bananas        int    `json:"bananas"`
			IdempotencyKey string `json:"idempotency_key"`
		}
		if err := decode(writer, request, &body, "bananas", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		if body.Bananas <= 0 || body.Bananas > 100000 || len(body.IdempotencyKey) < 8 || len(body.IdempotencyKey) > 128 {
			writeError(writer, fault(400, "invalid_request", "bananas must be 1-100000 and idempotency_key must be 8-128 characters"))
			return
		}
		wallet, err := service.Economy.ClaimBananaPickups(ctx, principal.AccountID, body.Bananas, body.IdempotencyKey)
		if err != nil {
			writeError(writer, economyFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"accepted": true, "wallet": wallet})

	case "/v2/socket/stats/endless":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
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
		if body.Score < 0 || len(body.IdempotencyKey) < 8 || len(body.IdempotencyKey) > 128 {
			writeError(writer, fault(400, "invalid_score", "score must be nonnegative and idempotency_key must be 8-128 characters"))
			return
		}
		submission, err := service.Accounts.SubmitEndless(ctx, principal.AccountID, body.Score, sha256.Sum256([]byte(body.IdempotencyKey)))
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"accepted": true, "earned_chest": earnedChest(submission.EarnedChest)})

	case "/v2/socket/stats/slot":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		var body struct {
			Level          int    `json:"level"`
			IdempotencyKey string `json:"idempotency_key"`
		}
		if err := decode(writer, request, &body, "level", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		if body.Level < 0 || body.Level > 100 || len(body.IdempotencyKey) < 8 || len(body.IdempotencyKey) > 128 {
			writeError(writer, fault(400, "invalid_slot_level", "level must be 0-100 and idempotency_key must be 8-128 characters"))
			return
		}
		if _, err := service.Accounts.SubmitSlot(ctx, principal.AccountID, body.Level); err != nil {
			writeError(writer, storeFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"accepted": true})

	case "/v2/auth/login":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		var body struct {
			Username string `json:"username"`
			Password string `json:"password"`
		}
		if err := decode(writer, request, &body, "username", "password"); err != nil {
			writeError(writer, err)
			return
		}
		badCredentials := fault(401, "invalid_credentials", "Username or password is incorrect")
		username, err := auth.NormalizeUsername(body.Username)
		if err != nil {
			auth.DummyVerify(body.Password, service.Argon2)
			writeError(writer, badCredentials)
			return
		}
		account, err := service.Accounts.ByUsername(ctx, username)
		if errors.Is(err, accounts.ErrNotFound) {
			auth.DummyVerify(body.Password, service.Argon2)
			writeError(writer, badCredentials)
			return
		}
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		if account.Disabled || account.PasswordHash == "" {
			auth.DummyVerify(body.Password, service.Argon2)
			writeError(writer, badCredentials)
			return
		}
		rehash, err := auth.VerifyPassword(body.Password, account.PasswordHash, service.Argon2)
		if err != nil {
			writeError(writer, badCredentials)
			return
		}
		if rehash {
			if upgraded, hashErr := auth.HashPassword(body.Password, service.Argon2); hashErr == nil {
				_ = service.Accounts.SetPassword(ctx, account.ID, upgraded)
			}
		}
		tokens, err := service.issue(ctx, account, request, ip)
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{"account": accountView(account), "tokens": tokens})

	case "/v2/auth/passkey/begin":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		if service.Passkeys == nil {
			writeError(writer, passkeyFault(passkeys.ErrDisabled))
			return
		}
		if err := decode(writer, request, &struct{}{}); err != nil {
			writeError(writer, err)
			return
		}
		ceremonyID, options, err := service.Passkeys.BeginDiscoverableAssertion(ctx)
		if err != nil {
			writeError(writer, passkeyFault(err))
			return
		}
		writeJSON(writer, http.StatusOK, map[string]any{"ceremony_id": ceremonyID, "options": options})

	case "/v2/auth/passkey":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		if service.Passkeys == nil {
			writeError(writer, passkeyFault(passkeys.ErrDisabled))
			return
		}
		var body passkeyAssertionRequest
		if err := decodeLimited(writer, request, 16<<10, &body, "ceremony_id", "credential"); err != nil {
			writeError(writer, err)
			return
		}
		user, err := service.Passkeys.FinishDiscoverableAssertion(ctx, body.CeremonyID, bytes.NewReader(body.Credential), func(ctx context.Context, accountID string) (passkeys.User, error) {
			account, loadErr := service.Accounts.ByID(ctx, accountID)
			if loadErr != nil || account.Disabled {
				return passkeys.User{}, accounts.ErrNotFound
			}
			return service.passkeyUser(ctx, account)
		})
		if err != nil {
			writeError(writer, passkeyFault(err))
			return
		}
		account, err := service.Accounts.ByID(ctx, user.ID)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		tokens, err := service.issue(ctx, account, request, ip)
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{"account": accountView(account), "tokens": tokens})

	case "/v2/account/passkeys/begin":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		account, err := service.Accounts.ByID(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		user, err := service.passkeyUser(ctx, account)
		if err != nil {
			writeError(writer, passkeyFault(err))
			return
		}
		ceremonyID, options, err := service.Passkeys.BeginEnrollment(ctx, user)
		if err != nil {
			writeError(writer, passkeyFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"ceremony_id": ceremonyID, "options": options})

	case "/v2/account/passkeys/finish":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		account, err := service.Accounts.ByID(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		var body struct {
			CeremonyID string          `json:"ceremony_id"`
			Name       string          `json:"name"`
			Credential json.RawMessage `json:"credential"`
		}
		if err := decodeLimited(writer, request, 16<<10, &body, "ceremony_id", "name", "credential"); err != nil {
			writeError(writer, err)
			return
		}
		user, err := service.passkeyUser(ctx, account)
		if err != nil {
			writeError(writer, passkeyFault(err))
			return
		}
		if err := service.Passkeys.FinishEnrollment(ctx, user, body.CeremonyID, body.Name, bytes.NewReader(body.Credential)); err != nil {
			writeError(writer, passkeyFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"enrolled": true})

	case "/v2/account/passkeys":
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Passkeys == nil {
			writeError(writer, passkeyFault(passkeys.ErrDisabled))
			return
		}
		credentials, err := service.Passkeys.Store.ListCredentials(ctx, principal.AccountID, service.Passkeys.Config.RPID)
		if err != nil {
			writeError(writer, passkeyFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"passkeys": credentials})

	case "/v2/auth/refresh":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		var body struct {
			RefreshToken string `json:"refresh_token"`
		}
		if err := decode(writer, request, &body, "refresh_token"); err != nil {
			writeError(writer, err)
			return
		}
		next, err := auth.NewRefreshToken()
		if err != nil {
			writeError(writer, err)
			return
		}
		session, retired, err := service.Accounts.RotateSession(ctx,
			auth.RefreshTokenDigest(body.RefreshToken), next.Digest,
			service.Tokens.RefreshTTL(), request.UserAgent(), ipDigest(ip))
		if err != nil {
			service.revoke(ctx, retired...)
			writeError(writer, storeFault(err))
			return
		}
		service.revoke(ctx, retired...)
		account, err := service.Accounts.ByID(ctx, session.AccountID)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		access, claims, err := service.Tokens.MintAccess(auth.Principal{
			AccountID: account.ID, SessionID: session.ID, IsAnonymous: account.IsAnonymous,
		})
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{
			"account": accountView(account),
			"tokens": tokenPair{
				AccessToken:  access,
				RefreshToken: next.Plaintext,
				ExpiresIn:    int(claims.ExpiresAt - claims.IssuedAt),
				SessionID:    session.ID,
			},
		})

	case "/v2/auth/logout":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if err := service.Accounts.RevokeSession(ctx, principal.AccountID, principal.SessionID); err != nil &&
			!errors.Is(err, accounts.ErrSessionNotFound) {
			writeError(writer, storeFault(err))
			return
		}
		service.revoke(ctx, principal.SessionID)
		writeJSON(writer, 200, map[string]any{"signed_out": 1})

	case "/v2/auth/logout-all":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		ids, err := service.Accounts.RevokeAllSessions(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		service.revoke(ctx, ids...)
		writeJSON(writer, 200, map[string]any{"signed_out": len(ids)})

	case "/v2/account":
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		switch request.Method {
		case http.MethodGet:
			account, err := service.Accounts.ByID(ctx, principal.AccountID)
			if err != nil {
				writeError(writer, storeFault(err))
				return
			}
			writeJSON(writer, 200, map[string]any{"account": accountView(account)})
		case http.MethodPatch:
			var body struct {
				DisplayName string `json:"display_name"`
			}
			if err := decode(writer, request, &body, "display_name"); err != nil {
				writeError(writer, err)
				return
			}
			displayName := strings.TrimSpace(body.DisplayName)
			if displayName == "" || len([]rune(displayName)) > 32 {
				writeError(writer, fault(400, "invalid_display_name", "Display name must be 1 to 32 characters"))
				return
			}
			account, err := service.Accounts.SetDisplayName(ctx, principal.AccountID, displayName)
			if err != nil {
				writeError(writer, storeFault(err))
				return
			}
			writeJSON(writer, 200, map[string]any{"account": accountView(account)})
		case http.MethodDelete:
			ids, err := service.Accounts.RevokeAllSessions(ctx, principal.AccountID)
			if err != nil {
				writeError(writer, storeFault(err))
				return
			}
			if err := service.Accounts.Delete(ctx, principal.AccountID); err != nil {
				writeError(writer, storeFault(err))
				return
			}
			service.revoke(ctx, ids...)
			writeJSON(writer, 200, map[string]any{"deleted": true})
		default:
			methodError(writer, "GET, PATCH, DELETE")
		}

	case "/v2/account/username":
		if request.Method != http.MethodPatch {
			methodError(writer, "PATCH")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		var body struct {
			Username string `json:"username"`
		}
		if err := decode(writer, request, &body, "username"); err != nil {
			writeError(writer, err)
			return
		}
		username, err := auth.NormalizeUsername(body.Username)
		if err != nil {
			writeError(writer, passwordFault(err))
			return
		}
		account, err := service.Accounts.SetUsername(ctx, principal.AccountID, username)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"account": accountView(account)})

	// The legacy /v1/me is bound to the bbolt token store and cannot validate an
	// account-system access token; this serves the same shape from Postgres.
	case "/v2/me":
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		account, err := service.Accounts.ByID(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		progress, err := service.Accounts.Progress(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		if service.Economy == nil {
			writeError(writer, fault(503, "wallet_unavailable", "Wallet service is unavailable"))
			return
		}
		wallet, err := service.Economy.Wallet(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, economyFault(err))
			return
		}
		if service.Skins == nil {
			writeError(writer, fault(503, "skins_unavailable", "Skin service is unavailable"))
			return
		}
		skinState, err := service.Skins.State(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, skinFault(err))
			return
		}
		// Locked only while another live socket for this account is mid-run.
		activeRun := request.Header.Get(socketPlayingHeader) == "1"
		writeJSON(writer, 200, MeReply{Player: Player{
			ID:               account.ID,
			DisplayName:      account.DisplayName,
			ClearedLevel:     progress.ClearedLevel,
			PlayerRank:       progress.PlayerRank,
			EndlessBest:      progress.EndlessBest,
			SlotMachineLevel: progress.SlotMachineLevel,
			ChestProgress:    progress.ChestProgress,
		}, Wallet: &wallet, Skins: &skinState, ActiveRun: activeRun})

	case "/v2/wallet":
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Economy == nil {
			writeError(writer, fault(503, "wallet_unavailable", "Wallet service is unavailable"))
			return
		}
		wallet, err := service.Economy.Wallet(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, economyFault(err))
			return
		}
		writeJSON(writer, 200, wallet)

	case "/v2/skins":
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Skins == nil {
			writeError(writer, fault(503, "skins_unavailable", "Skin service is unavailable"))
			return
		}
		state, err := service.Skins.State(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, skinFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"skins": state})

	case "/v2/skins/select":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Skins == nil {
			writeError(writer, fault(503, "skins_unavailable", "Skin service is unavailable"))
			return
		}
		var body skins.SelectRequest
		if err := decode(writer, request, &body, "kind", "item_id"); err != nil {
			writeError(writer, err)
			return
		}
		state, err := service.Skins.Select(ctx, principal.AccountID, body)
		if err != nil {
			writeError(writer, skinFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"skins": state})

	case "/v2/skins/claim":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Skins == nil {
			writeError(writer, fault(503, "skins_unavailable", "Skin service is unavailable"))
			return
		}
		var body skins.ClaimRequest
		if err := decode(writer, request, &body, "kind", "item_id", "source", "value"); err != nil {
			writeError(writer, err)
			return
		}
		state, err := service.Skins.Claim(ctx, principal.AccountID, body)
		if err != nil {
			writeError(writer, skinFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"skins": state})

	case "/v2/skins/upgrade":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Skins == nil {
			writeError(writer, fault(503, "skins_unavailable", "Skin service is unavailable"))
			return
		}
		var body skins.UpgradeRequest
		if err := decode(writer, request, &body, "item_id", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		reply, err := service.Skins.Upgrade(ctx, principal.AccountID, body)
		if err != nil {
			writeError(writer, skinFault(err))
			return
		}
		writeJSON(writer, 200, reply)

	case "/v2/gatcha/draw":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Skins == nil || service.Economy == nil {
			writeError(writer, fault(503, "skins_unavailable", "Skin service is unavailable"))
			return
		}
		var body skins.DrawRequest
		if err := decode(writer, request, &body, "count", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		reply, err := service.Skins.Draw(ctx, principal.AccountID, body, service.Economy)
		if err != nil {
			writeError(writer, skinFault(err))
			return
		}
		writeJSON(writer, 200, reply)

	case "/v2/slot/spin":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Slot == nil || service.Economy == nil {
			writeError(writer, fault(503, "slot_unavailable", "Slot service is unavailable"))
			return
		}
		var body slot.SpinRequest
		if err := decode(writer, request, &body, "grade", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		reply, err := service.Slot.Spin(ctx, principal.AccountID, body, service.Economy)
		if err != nil {
			writeError(writer, slotFault(err))
			return
		}
		writeJSON(writer, 200, reply)

	// The casino chest pays out from the server's own draw so the reward persists.
	case "/v2/slot/chest":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Slot == nil || service.Economy == nil {
			writeError(writer, fault(503, "slot_unavailable", "Slot service is unavailable"))
			return
		}
		var body slot.ChestRequest
		if err := decode(writer, request, &body, "rarity", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		reply, err := service.Slot.ClaimChest(ctx, principal.AccountID, body, service.Economy)
		if err != nil {
			writeError(writer, slotFault(err))
			return
		}
		writeJSON(writer, 200, reply)

	// A lottery CoinValue prize grows the server-owned banana multiplier.
	case "/v2/wallet/banana-value":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Economy == nil {
			writeError(writer, fault(503, "wallet_unavailable", "Wallet service is unavailable"))
			return
		}
		var body struct {
			Value          economy.Value `json:"value"`
			IdempotencyKey string        `json:"idempotency_key"`
		}
		if err := decode(writer, request, &body, "value", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		wallet, err := service.Economy.ClaimBananaValue(ctx, principal.AccountID, body.Value, body.IdempotencyKey)
		if err != nil {
			writeError(writer, economyFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"accepted": true, "wallet": wallet})

	case "/v2/inventory/consume":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		var body inventory.ConsumeRequest
		if err := decode(writer, request, &body, "instance_id", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		if service.Inventory == nil || service.Economy == nil {
			writeError(writer, fault(503, "wallet_unavailable", "Inventory service is unavailable"))
			return
		}
		reply, err := service.Inventory.Consume(ctx, principal.AccountID, body, service.Economy)
		if err != nil {
			writeError(writer, inventoryFault(err))
			return
		}
		writeJSON(writer, 200, reply)

	case "/v2/wallet/consume":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if service.Economy == nil {
			writeError(writer, fault(503, "wallet_unavailable", "Wallet service is unavailable"))
			return
		}
		var body struct {
			Currency       string  `json:"currency"`
			Base           float64 `json:"base"`
			KPower         int64   `json:"k_power"`
			IdempotencyKey string  `json:"idempotency_key"`
		}
		if err := decode(writer, request, &body, "currency", "base", "k_power", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		if len(body.IdempotencyKey) < 8 || len(body.IdempotencyKey) > 128 {
			writeError(writer, fault(400, "invalid_idempotency_key", "idempotency_key must be 8 to 128 characters"))
			return
		}
		wallet, err := service.Economy.Debit(ctx, principal.AccountID, body.Currency,
			economy.Value{Base: body.Base, KPower: body.KPower}, body.IdempotencyKey)
		if err != nil {
			writeError(writer, economyFault(err))
			return
		}
		writeJSON(writer, 200, wallet)

	case "/v2/account/claim":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		var body struct {
			Username string `json:"username"`
			Password string `json:"password"`
		}
		if err := decode(writer, request, &body, "username", "password"); err != nil {
			writeError(writer, err)
			return
		}
		username, err := auth.NormalizeUsername(body.Username)
		if err != nil {
			writeError(writer, passwordFault(err))
			return
		}
		hash, err := auth.HashPassword(body.Password, service.Argon2)
		if err != nil {
			writeError(writer, passwordFault(err))
			return
		}
		account, err := service.Accounts.Claim(ctx, principal.AccountID, username, hash)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		// The claim changes the anonymous flag, so reissue rather than leave a stale token.
		tokens, err := service.issue(ctx, account, request, ip)
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{"account": accountView(account), "tokens": tokens})

	case "/v2/account/password":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		var body struct {
			CurrentPassword string `json:"current_password"`
			NewPassword     string `json:"new_password"`
		}
		if err := decode(writer, request, &body, "current_password", "new_password"); err != nil {
			writeError(writer, err)
			return
		}
		account, err := service.Accounts.ByID(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		if account.IsAnonymous || account.PasswordHash == "" {
			writeError(writer, storeFault(accounts.ErrNotClaimed))
			return
		}
		if _, err := auth.VerifyPassword(body.CurrentPassword, account.PasswordHash, service.Argon2); err != nil {
			writeError(writer, fault(401, "invalid_credentials", "Current password is incorrect"))
			return
		}
		hash, err := auth.HashPassword(body.NewPassword, service.Argon2)
		if err != nil {
			writeError(writer, passwordFault(err))
			return
		}
		if err := service.Accounts.SetPassword(ctx, account.ID, hash); err != nil {
			writeError(writer, storeFault(err))
			return
		}
		// A password change signs out every other device, then re-arms this one.
		ids, err := service.Accounts.RevokeAllSessions(ctx, account.ID)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		service.revoke(ctx, ids...)
		tokens, err := service.issue(ctx, account, request, ip)
		if err != nil {
			writeError(writer, err)
			return
		}
		writeJSON(writer, 200, map[string]any{"tokens": tokens, "signed_out": len(ids)})

	case "/v2/account/link-device":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		var body struct {
			DeviceKey string `json:"device_key"`
		}
		if err := decode(writer, request, &body, "device_key"); err != nil {
			writeError(writer, err)
			return
		}
		deviceDigest, err := auth.DeviceKeyDigest(body.DeviceKey)
		if err != nil {
			writeError(writer, fault(400, "invalid_device_key", "device_key must be 64 hex characters"))
			return
		}
		if err := service.Accounts.LinkDevice(ctx, principal.AccountID, deviceDigest); err != nil {
			writeError(writer, storeFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"linked": true})

	case "/v2/account/sessions":
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		sessions, err := service.Accounts.ListSessions(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, storeFault(err))
			return
		}
		views := make([]map[string]any, 0, len(sessions))
		for _, session := range sessions {
			views = append(views, map[string]any{
				"id":           session.ID,
				"issued_at":    session.IssuedAt.UTC().Format(time.RFC3339),
				"last_seen_at": session.IssuedAt.UTC().Format(time.RFC3339),
				"expires_at":   session.ExpiresAt.UTC().Format(time.RFC3339),
				"user_agent":   session.UserAgent,
				"current":      session.ID == principal.SessionID,
			})
		}
		writeJSON(writer, 200, map[string]any{"sessions": views})

	case "/v2/inventory":
		if request.Method != http.MethodGet {
			methodError(writer, "GET")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		items, err := service.Inventory.List(ctx, principal.AccountID)
		if err != nil {
			writeError(writer, inventoryFault(err))
			return
		}
		writeJSON(writer, 200, map[string]any{"inventory": items})

	case "/v2/inventory/open":
		if request.Method != http.MethodPost {
			methodError(writer, "POST")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		var body inventory.OpenRequest
		if err := decode(writer, request, &body, "instance_id", "key_instance_id", "idempotency_key"); err != nil {
			writeError(writer, err)
			return
		}
		var config *loot.Config
		if service.Loot != nil {
			config, err = service.Loot.Active(ctx)
			if err != nil && !errors.Is(err, loot.ErrNoActiveRevision) {
				writeError(writer, inventoryFault(err))
				return
			}
		}
		reply, err := service.Inventory.OpenContainer(ctx, principal.AccountID, body, config)
		if err != nil {
			writeError(writer, inventoryFault(err))
			return
		}
		writeJSON(writer, 200, reply)

	default:
		credentialID, passkeyPath := strings.CutPrefix(path, "/v2/account/passkeys/")
		if passkeyPath && credentialID != "" && !strings.Contains(credentialID, "/") {
			principal, err := service.principal(request)
			if err != nil {
				writeError(writer, err)
				return
			}
			if service.Passkeys == nil {
				writeError(writer, passkeyFault(passkeys.ErrDisabled))
				return
			}
			switch request.Method {
			case http.MethodPatch:
				var body struct {
					Name string `json:"name"`
				}
				if err := decode(writer, request, &body, "name"); err != nil {
					writeError(writer, err)
					return
				}
				err = service.Passkeys.Store.RenameCredential(ctx, principal.AccountID, service.Passkeys.Config.RPID, credentialID, body.Name)
			case http.MethodDelete:
				err = service.Passkeys.Store.DeleteCredential(ctx, principal.AccountID, service.Passkeys.Config.RPID, credentialID)
			default:
				methodError(writer, "PATCH, DELETE")
				return
			}
			if err != nil {
				writeError(writer, passkeyFault(err))
				return
			}
			writeJSON(writer, 200, map[string]any{"updated": true})
			return
		}
		sessionID, found := strings.CutPrefix(path, "/v2/account/sessions/")
		if !found || sessionID == "" || strings.Contains(sessionID, "/") {
			writeError(writer, fault(404, "not_found", "Route not found"))
			return
		}
		if request.Method != http.MethodDelete {
			methodError(writer, "DELETE")
			return
		}
		principal, err := service.principal(request)
		if err != nil {
			writeError(writer, err)
			return
		}
		if err := service.Accounts.RevokeSession(ctx, principal.AccountID, sessionID); err != nil {
			writeError(writer, storeFault(err))
			return
		}
		service.revoke(ctx, sessionID)
		writeJSON(writer, 200, map[string]any{"signed_out": 1})
	}
}

func (service *AuthService) leaderboard(ctx context.Context, mode string, class *int, limit, offset int, accountID string) ([]Entry, error) {
	entries, err := service.Accounts.Leaderboard(ctx, mode, class, limit, offset, accountID)
	if errors.Is(err, accounts.ErrInvalidBoard) {
		return nil, fault(400, "invalid_board", "mode must be level, endless, or slot; class is only valid for endless")
	}
	if err != nil {
		return nil, err
	}
	result := make([]Entry, len(entries))
	for index, entry := range entries {
		result[index] = Entry{
			PlayerID:    entry.AccountID,
			DisplayName: entry.DisplayName,
			Score:       entry.Score,
			Position:    entry.Position,
		}
	}
	return result, nil
}
