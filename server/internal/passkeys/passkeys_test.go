package passkeys

import (
	"context"
	"crypto/sha256"
	"errors"
	"os"
	"reflect"
	"strings"
	"testing"
	"time"

	"fg-api/internal/accounts"
	"fg-api/internal/pg"
	"fg-api/schema"
	"github.com/go-webauthn/webauthn/webauthn"
)

func TestConfigFromEnvDisabledNeedsNoRPConfig(t *testing.T) {
	t.Setenv("FG_PASSKEYS_ENABLED", "false")
	t.Setenv("FG_PASSKEY_RP_ID", "")
	t.Setenv("FG_PASSKEY_RP_ORIGINS", "")
	t.Setenv("FG_PASSKEY_RP_DISPLAY_NAME", "")
	config, err := ConfigFromEnv()
	if err != nil || config.Enabled {
		t.Fatalf("config = %+v, err = %v", config, err)
	}
}

func TestConfigFromEnvEnabledRequiresValidRPConfig(t *testing.T) {
	t.Setenv("FG_PASSKEYS_ENABLED", "true")
	if _, err := ConfigFromEnv(); err == nil {
		t.Fatal("enabled passkeys accepted missing RP config")
	}
	t.Setenv("FG_PASSKEY_RP_ID", "example.com")
	t.Setenv("FG_PASSKEY_RP_ORIGINS", "https://example.com,https://login.example.com")
	t.Setenv("FG_PASSKEY_RP_DISPLAY_NAME", "Flying Gorilla")
	config, err := ConfigFromEnv()
	if err != nil || len(config.Origins) != 2 {
		t.Fatalf("config = %+v, err = %v", config, err)
	}
}

func TestNormalizeName(t *testing.T) {
	name, err := normalizeName("  Phone passkey  ")
	if err != nil || name != "Phone passkey" {
		t.Fatalf("normalizeName = %q, %v", name, err)
	}
	for _, invalid := range []string{"", "   ", strings.Repeat("x", 33)} {
		if _, err := normalizeName(invalid); !errors.Is(err, ErrInvalidName) {
			t.Fatalf("normalizeName(%q) err = %v", invalid, err)
		}
	}
}

func TestStorePersistsCredentialAndConsumesCeremonyOnce(t *testing.T) {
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
	account, _, err := accounts.NewStore(pool).EnsureAnonymous(ctx, digest, "passkey-store-test")
	if err != nil {
		t.Fatal(err)
	}
	defer pool.Exec(context.Background(), "DELETE FROM accounts WHERE id = $1", account.ID)

	now := time.Date(2026, 9, 17, 12, 0, 0, 0, time.UTC)
	store := NewStore(pool, func() time.Time { return now })
	credential := webauthn.Credential{
		ID: []byte("credential-one"), PublicKey: []byte("public-key"),
		Authenticator: webauthn.Authenticator{SignCount: 41},
	}
	if err := store.SaveNamedCredential(ctx, account.ID, "example.com", "  Laptop  ", credential); err != nil {
		t.Fatal(err)
	}
	user, err := store.User(ctx, account.ID, "player", "Player", "example.com")
	if err != nil || len(user.credentials) != 1 || !reflect.DeepEqual(user.credentials[0], credential) {
		t.Fatalf("credential round trip = %+v, err = %v", user.credentials, err)
	}
	otherRP, err := store.User(ctx, account.ID, "player", "Player", "other.example.com")
	if err != nil || otherRP.HasCredentials() {
		t.Fatalf("credential leaked across RP: %+v, err = %v", otherRP, err)
	}
	credentials, err := store.ListCredentials(ctx, account.ID, "example.com")
	if err != nil || len(credentials) != 1 || credentials[0].Name != "Laptop" {
		t.Fatalf("initial credential metadata = %+v, err = %v", credentials, err)
	}
	if credentials[0].ID == string(credential.ID) {
		t.Fatalf("credential ID was not encoded: %q", credentials[0].ID)
	}
	if err := store.RenameCredential(ctx, account.ID, "other.example.com", credentials[0].ID, "Phone"); !errors.Is(err, ErrNotFound) {
		t.Fatalf("cross-RP rename err = %v", err)
	}
	if err := store.RenameCredential(ctx, account.ID, "example.com", credentials[0].ID, "  Phone  "); err != nil {
		t.Fatal(err)
	}
	credential.Authenticator.SignCount = 42
	if err := store.SaveCredential(ctx, account.ID, "example.com", credential); err != nil {
		t.Fatal(err)
	}
	credentials, err = store.ListCredentials(ctx, account.ID, "example.com")
	if err != nil || len(credentials) != 1 || credentials[0].Name != "Phone" {
		t.Fatalf("assertion update changed credential name: %+v, err = %v", credentials, err)
	}
	if err := store.DeleteCredential(ctx, account.ID, "example.com", credentials[0].ID); err != nil {
		t.Fatal(err)
	}
	credentials, err = store.ListCredentials(ctx, account.ID, "example.com")
	if err != nil || len(credentials) != 0 {
		t.Fatalf("credentials after disabling 2FA = %+v, err = %v", credentials, err)
	}
	second := webauthn.Credential{ID: []byte("credential-two"), PublicKey: []byte("public-key-two")}
	if err := store.SaveCredential(ctx, account.ID, "example.com", second); err != nil {
		t.Fatal(err)
	}
	credentials, err = store.ListCredentials(ctx, account.ID, "example.com")
	if err != nil || len(credentials) != 1 || credentials[0].Name != "Passkey 1" {
		t.Fatalf("credential metadata after re-enabling 2FA = %+v, err = %v", credentials, err)
	}
	if err := store.DeleteCredential(ctx, account.ID, "example.com", credentials[0].ID); err != nil {
		t.Fatal(err)
	}

	ceremonyID, err := store.createCeremony(ctx, account.ID, "example.com", "assertion", webauthn.SessionData{UserID: []byte(account.ID)})
	if err != nil {
		t.Fatal(err)
	}
	consumedAccount, _, err := store.consumeCeremony(ctx, ceremonyID, "example.com", "assertion")
	if err != nil || consumedAccount != account.ID {
		t.Fatalf("consume account = %q, err = %v", consumedAccount, err)
	}
	if _, _, err := store.consumeCeremony(ctx, ceremonyID, "example.com", "assertion"); !errors.Is(err, ErrInvalidCeremony) {
		t.Fatalf("second consume err = %v", err)
	}
}
