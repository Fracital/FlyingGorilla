package api

import (
	"bytes"
	"context"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"net/http/httptest"
	"os"
	"testing"
	"time"

	"fg-api/internal/accounts"
	"fg-api/internal/auth"
	"fg-api/internal/passkeys"
	"fg-api/internal/pg"
	"fg-api/schema"
	"github.com/go-webauthn/webauthn/webauthn"
)

func TestPasskeyAssertionRequestDoesNotRequireEnrollmentName(t *testing.T) {
	payload := []byte(`{"ceremony_id":"assertion-1","credential":{"id":"credential-1","rawId":"Y3JlZGVudGlhbC0x","type":"public-key","response":{"clientDataJSON":"Y2xpZW50","authenticatorData":"YXV0aGVudGljYXRvcg","signature":"c2lnbmF0dXJl","userHandle":null},"clientExtensionResults":{},"authenticatorAttachment":"platform"}}`)
	request := httptest.NewRequest("POST", "/v2/auth/passkey", bytes.NewReader(payload))
	request.Header.Set("Content-Type", "application/json")
	response := httptest.NewRecorder()
	var body passkeyAssertionRequest
	if err := decodeLimited(response, request, 16<<10, &body, "ceremony_id", "credential"); err != nil {
		t.Fatalf("browser assertion envelope rejected: %v", err)
	}
	if body.CeremonyID != "assertion-1" || len(body.Credential) == 0 {
		t.Fatalf("decoded assertion = %+v", body)
	}
}

func TestPasswordAndPasskeyLoginAreIndependent(t *testing.T) {
	dsn := os.Getenv("FG_TEST_POSTGRES_DSN")
	if dsn == "" {
		t.Skip("FG_TEST_POSTGRES_DSN is not set")
	}
	ctx, cancel := context.WithTimeout(context.Background(), 20*time.Second)
	defer cancel()
	pool, err := pg.Connect(ctx, pg.Config{DSN: dsn, MaxConns: 4, MinConns: 1, ConnectTimeout: 5 * time.Second})
	if err != nil {
		t.Fatal(err)
	}
	defer pool.Close()
	if _, err := pg.EnsureSchema(ctx, pool, schema.FS); err != nil {
		t.Fatal(err)
	}
	digest := sha256.Sum256([]byte(t.Name()))
	accountStore := accounts.NewStore(pool)
	account, _, err := accountStore.EnsureAnonymous(ctx, digest, "passkey-login-test")
	if err != nil {
		t.Fatal(err)
	}
	defer pool.Exec(context.Background(), "DELETE FROM accounts WHERE id = $1", account.ID)
	params := auth.Argon2Params{Time: 1, Memory: 8 * 1024, Threads: 1, KeyLen: 32, SaltLen: 16}
	password := "correct horse battery staple"
	hash, err := auth.HashPassword(password, params)
	if err != nil {
		t.Fatal(err)
	}
	username := "pk_" + hex.EncodeToString(digest[:4])
	account, err = accountStore.Claim(ctx, account.ID, username, hash)
	if err != nil {
		t.Fatal(err)
	}
	passkeyStore := passkeys.NewStore(pool, time.Now)
	passkeyService, err := passkeys.New(passkeys.Config{Enabled: true, RPID: "example.com", Origins: []string{"https://example.com"}, DisplayName: "Flying Gorilla"}, passkeyStore)
	if err != nil {
		t.Fatal(err)
	}
	service := &AuthService{
		Accounts: accountStore,
		Tokens: auth.NewTokens(auth.TokenConfig{
			SigningKey: []byte("01234567890123456789012345678901"), KeyID: "test",
			AccessTTL: time.Hour, RefreshTTL: 24 * time.Hour,
		}, time.Now),
		Argon2: params, Passkeys: passkeyService,
	}
	legacy := newFixture(t)
	legacy.handler = newHTTPTestHandler(legacy.store, HTTPConfig{RatePerMinute: 100000, Auth: service})

	plain := call(legacy.handler, "POST", "/v2/auth/login", "", map[string]any{"username": username, "password": password})
	if plain.Code != 200 {
		t.Fatalf("plain login HTTP %d: %s", plain.Code, plain.Body)
	}
	var sessionsBefore int
	if err := pool.QueryRow(ctx, "SELECT count(*) FROM sessions WHERE account_id = $1", account.ID).Scan(&sessionsBefore); err != nil {
		t.Fatal(err)
	}
	if err := passkeyStore.SaveCredential(ctx, account.ID, "example.com", webauthn.Credential{ID: []byte("login-credential"), PublicKey: []byte("public-key")}); err != nil {
		t.Fatal(err)
	}
	passwordLogin := call(legacy.handler, "POST", "/v2/auth/login", "", map[string]any{"username": username, "password": password})
	if passwordLogin.Code != 200 {
		t.Fatalf("password login with enrolled passkey HTTP %d: %s", passwordLogin.Code, passwordLogin.Body)
	}
	var body map[string]json.RawMessage
	if err := json.Unmarshal(passwordLogin.Body.Bytes(), &body); err != nil {
		t.Fatal(err)
	}
	if len(body["tokens"]) == 0 || len(body["ceremony_id"]) != 0 {
		t.Fatalf("password login did not issue tokens directly: %s", passwordLogin.Body)
	}
	var sessionsAfter int
	if err := pool.QueryRow(ctx, "SELECT count(*) FROM sessions WHERE account_id = $1", account.ID).Scan(&sessionsAfter); err != nil {
		t.Fatal(err)
	}
	if sessionsAfter != sessionsBefore+1 {
		t.Fatalf("password login sessions: before=%d after=%d", sessionsBefore, sessionsAfter)
	}
	begin := call(legacy.handler, "POST", "/v2/auth/passkey/begin", "", map[string]any{})
	if begin.Code != 200 {
		t.Fatalf("passkey begin HTTP %d: %s", begin.Code, begin.Body)
	}
	if err := json.Unmarshal(begin.Body.Bytes(), &body); err != nil {
		t.Fatal(err)
	}
	if len(body["ceremony_id"]) == 0 || len(body["options"]) == 0 || len(body["tokens"]) != 0 {
		t.Fatalf("unexpected passkey begin: %s", begin.Body)
	}
}
