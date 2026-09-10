package auth

import (
	"context"
	"errors"
	"strings"
	"testing"
	"time"
)

func testParams() Argon2Params {
	// Cheap parameters keep the suite fast; production values come from env.
	return Argon2Params{Time: 1, Memory: 8 * 1024, Threads: 1, KeyLen: 32, SaltLen: 16}
}

func TestHashPasswordRoundTrip(t *testing.T) {
	params := testParams()
	encoded, err := HashPassword("correct horse battery", params)
	if err != nil {
		t.Fatalf("HashPassword: %v", err)
	}
	if !strings.HasPrefix(encoded, "$argon2id$") {
		t.Fatalf("expected PHC argon2id string, got %q", encoded)
	}
	if _, err := VerifyPassword("correct horse battery", encoded, params); err != nil {
		t.Fatalf("VerifyPassword on correct password: %v", err)
	}
	if _, err := VerifyPassword("correct horse batterz", encoded, params); !errors.Is(err, ErrMismatch) {
		t.Fatalf("expected ErrMismatch for wrong password, got %v", err)
	}
}

func TestHashPasswordSaltsDiffer(t *testing.T) {
	params := testParams()
	first, err := HashPassword("a much longer password", params)
	if err != nil {
		t.Fatalf("HashPassword: %v", err)
	}
	second, err := HashPassword("a much longer password", params)
	if err != nil {
		t.Fatalf("HashPassword: %v", err)
	}
	if first == second {
		t.Fatal("identical passwords produced identical hashes; salt is not random")
	}
}

func TestVerifyPasswordFlagsWeakerParams(t *testing.T) {
	weak := testParams()
	encoded, err := HashPassword("rehash me please", weak)
	if err != nil {
		t.Fatalf("HashPassword: %v", err)
	}
	rehash, err := VerifyPassword("rehash me please", encoded, DefaultArgon2Params())
	if err != nil {
		t.Fatalf("VerifyPassword: %v", err)
	}
	if !rehash {
		t.Fatal("expected rehash to be requested for a weaker stored hash")
	}
	if rehash, err = VerifyPassword("rehash me please", encoded, weak); err != nil || rehash {
		t.Fatalf("expected no rehash at matching params, got rehash=%v err=%v", rehash, err)
	}
}

func TestVerifyPasswordRejectsMalformedHashes(t *testing.T) {
	params := testParams()
	valid, err := HashPassword("a valid password", params)
	if err != nil {
		t.Fatalf("HashPassword: %v", err)
	}
	fields := strings.Split(valid, "$")

	cases := map[string]string{
		"empty":            "",
		"not phc":          "plaintext",
		"wrong algorithm":  "$argon2i$" + strings.Join(fields[2:], "$"),
		"missing sections": "$argon2id$v=19$m=8192,t=1,p=1",
		"bad params":       "$argon2id$v=19$m=0,t=0,p=0$" + fields[4] + "$" + fields[5],
		"bad salt base64":  "$argon2id$" + fields[2] + "$" + fields[3] + "$!!!!$" + fields[5],
		"empty digest":     "$argon2id$" + fields[2] + "$" + fields[3] + "$" + fields[4] + "$",
	}
	for name, encoded := range cases {
		if _, err := VerifyPassword("a valid password", encoded, params); !errors.Is(err, ErrInvalidHash) {
			t.Errorf("%s: expected ErrInvalidHash, got %v", name, err)
		}
	}
}

func TestValidatePassword(t *testing.T) {
	cases := []struct {
		name     string
		password string
		want     error
	}{
		{"ok", "a good enough password", nil},
		{"exactly minimum", strings.Repeat("x", MinPasswordLength), nil},
		{"one under minimum", strings.Repeat("x", MinPasswordLength-1), ErrPasswordTooShort},
		{"over maximum", strings.Repeat("x", MaxPasswordLength+1), ErrPasswordTooLong},
		{"common", "password123", ErrPasswordCommon},
		{"common mixed case", "PassWord123", ErrPasswordCommon},
		{"control character", "abcdefghij\x00", ErrPasswordControl},
		{"newline", "abcdefghij\n", ErrPasswordControl},
	}
	for _, tc := range cases {
		if err := ValidatePassword(tc.password); !errors.Is(err, tc.want) {
			t.Errorf("%s: got %v, want %v", tc.name, err, tc.want)
		}
	}
}

func TestValidatePasswordCountsRunesNotBytes(t *testing.T) {
	// Ten multi-byte runes are long enough even though the byte length differs.
	if err := ValidatePassword(strings.Repeat("é", MinPasswordLength)); err != nil {
		t.Fatalf("expected 10 runes to pass, got %v", err)
	}
	if err := ValidatePassword(strings.Repeat("é", MinPasswordLength-1)); !errors.Is(err, ErrPasswordTooShort) {
		t.Fatalf("expected 9 runes to be too short, got %v", err)
	}
}

func TestNormalizeUsername(t *testing.T) {
	cases := []struct {
		input string
		want  string
		err   error
	}{
		{"  Gorilla_42 ", "gorilla_42", nil},
		{"ABC", "abc", nil},
		{"ab", "", ErrInvalidUsername},
		{strings.Repeat("a", MaxUsernameLength+1), "", ErrInvalidUsername},
		{"has space", "", ErrInvalidUsername},
		{"dash-name", "", ErrInvalidUsername},
		{"emoji🐵", "", ErrInvalidUsername},
		{"Admin", "", ErrReservedUsername},
		{"gorillaeye", "", ErrReservedUsername},
	}
	for _, tc := range cases {
		got, err := NormalizeUsername(tc.input)
		if !errors.Is(err, tc.err) {
			t.Errorf("NormalizeUsername(%q): got err %v, want %v", tc.input, err, tc.err)
			continue
		}
		if got != tc.want {
			t.Errorf("NormalizeUsername(%q): got %q, want %q", tc.input, got, tc.want)
		}
	}
}

func TestGenerateDisplayNameShape(t *testing.T) {
	seen := make(map[string]struct{}, 512)
	for i := 0; i < 512; i++ {
		name, err := GenerateDisplayName()
		if err != nil {
			t.Fatalf("GenerateDisplayName: %v", err)
		}
		if !strings.HasPrefix(name, "Gorilla") || len(name) != len("Gorilla")+4 {
			t.Fatalf("unexpected name shape: %q", name)
		}
		for _, r := range name[len("Gorilla"):] {
			if r < '0' || r > '9' {
				t.Fatalf("non-digit suffix in %q", name)
			}
		}
		seen[name] = struct{}{}
	}
	if len(seen) < 100 {
		t.Fatalf("expected varied names, only got %d distinct of 512", len(seen))
	}
}

func TestDeviceKeyDigest(t *testing.T) {
	key := strings.Repeat("ab", 32)
	first, err := DeviceKeyDigest(key)
	if err != nil {
		t.Fatalf("DeviceKeyDigest: %v", err)
	}
	second, err := DeviceKeyDigest(strings.ToUpper(key))
	if err != nil {
		t.Fatalf("DeviceKeyDigest uppercase: %v", err)
	}
	if first != second {
		t.Fatal("digest should be case-insensitive over hex input")
	}
	other, err := DeviceKeyDigest(strings.Repeat("ac", 32))
	if err != nil {
		t.Fatalf("DeviceKeyDigest: %v", err)
	}
	if first == other {
		t.Fatal("different device keys produced the same digest")
	}
	for _, bad := range []string{"", "abc", strings.Repeat("zz", 32), strings.Repeat("ab", 33)} {
		if _, err := DeviceKeyDigest(bad); err == nil {
			t.Errorf("expected error for device key %q", bad)
		}
	}
}

type stubRevocations struct {
	revoked map[string]bool
	err     error
}

func (s stubRevocations) SessionRevoked(_ context.Context, sessionID string) (bool, error) {
	if s.err != nil {
		return false, s.err
	}
	return s.revoked[sessionID], nil
}

func testTokens(now func() time.Time) *Tokens {
	return NewTokens(TokenConfig{
		SigningKey: []byte(strings.Repeat("k", 32)),
		KeyID:      "deadbeef",
		AccessTTL:  15 * time.Minute,
		RefreshTTL: 24 * time.Hour,
	}, now)
}

func TestAccessTokenRoundTrip(t *testing.T) {
	tokens := testTokens(nil)
	want := Principal{AccountID: "account-1", SessionID: "session-1", IsAnonymous: true}
	token, claims, err := tokens.MintAccess(want)
	if err != nil {
		t.Fatalf("MintAccess: %v", err)
	}
	if claims.ExpiresAt <= claims.IssuedAt {
		t.Fatal("expiry must be after issuance")
	}
	got, err := tokens.VerifyAccess(context.Background(), token, nil)
	if err != nil {
		t.Fatalf("VerifyAccess: %v", err)
	}
	if got != want {
		t.Fatalf("principal round trip: got %+v, want %+v", got, want)
	}
}

func TestMintAccessRequiresIdentity(t *testing.T) {
	tokens := testTokens(nil)
	if _, _, err := tokens.MintAccess(Principal{SessionID: "session-1"}); err == nil {
		t.Fatal("expected error without an account id")
	}
	if _, _, err := tokens.MintAccess(Principal{AccountID: "account-1"}); err == nil {
		t.Fatal("expected error without a session id")
	}
}

func TestVerifyAccessRejectsTamperedTokens(t *testing.T) {
	tokens := testTokens(nil)
	token, _, err := tokens.MintAccess(Principal{AccountID: "account-1", SessionID: "session-1"})
	if err != nil {
		t.Fatalf("MintAccess: %v", err)
	}
	parts := strings.Split(token, ".")

	forged, _, err := testTokens(nil).MintAccess(Principal{AccountID: "attacker", SessionID: "session-1"})
	if err != nil {
		t.Fatalf("MintAccess: %v", err)
	}
	swappedPayload := strings.Split(forged, ".")[0] + "." + parts[1]

	cases := map[string]string{
		"empty":            "",
		"no separator":     parts[0] + parts[1],
		"extra separator":  token + "." + parts[1],
		"bad signature":    parts[0] + "." + strings.Repeat("A", len(parts[1])),
		"swapped payload":  swappedPayload,
		"bad base64":       "!!!." + parts[1],
		"empty claim body": "" + "." + parts[1],
	}
	for name, bad := range cases {
		if _, err := tokens.VerifyAccess(context.Background(), bad, nil); err == nil {
			t.Errorf("%s: expected verification to fail", name)
		}
	}
}

func TestVerifyAccessRejectsForeignKey(t *testing.T) {
	issuer := testTokens(nil)
	token, _, err := issuer.MintAccess(Principal{AccountID: "account-1", SessionID: "session-1"})
	if err != nil {
		t.Fatalf("MintAccess: %v", err)
	}
	other := NewTokens(TokenConfig{
		SigningKey: []byte(strings.Repeat("j", 32)),
		AccessTTL:  15 * time.Minute,
		RefreshTTL: 24 * time.Hour,
	}, nil)
	if _, err := other.VerifyAccess(context.Background(), token, nil); !errors.Is(err, ErrInvalidToken) {
		t.Fatalf("expected ErrInvalidToken under a different key, got %v", err)
	}
}

func TestVerifyAccessExpiry(t *testing.T) {
	now := time.Date(2026, 9, 10, 0, 0, 0, 0, time.UTC)
	clock := now
	tokens := testTokens(func() time.Time { return clock })
	token, _, err := tokens.MintAccess(Principal{AccountID: "account-1", SessionID: "session-1"})
	if err != nil {
		t.Fatalf("MintAccess: %v", err)
	}

	clock = now.Add(14 * time.Minute)
	if _, err := tokens.VerifyAccess(context.Background(), token, nil); err != nil {
		t.Fatalf("token should still be valid before TTL: %v", err)
	}
	clock = now.Add(15 * time.Minute)
	if _, err := tokens.VerifyAccess(context.Background(), token, nil); !errors.Is(err, ErrTokenExpired) {
		t.Fatalf("expected ErrTokenExpired at TTL boundary, got %v", err)
	}
}

func TestVerifyAccessHonoursRevocation(t *testing.T) {
	tokens := testTokens(nil)
	token, _, err := tokens.MintAccess(Principal{AccountID: "account-1", SessionID: "session-1"})
	if err != nil {
		t.Fatalf("MintAccess: %v", err)
	}
	revoked := stubRevocations{revoked: map[string]bool{"session-1": true}}
	if _, err := tokens.VerifyAccess(context.Background(), token, revoked); !errors.Is(err, ErrTokenRevoked) {
		t.Fatalf("expected ErrTokenRevoked, got %v", err)
	}

	// A failing denylist must fail closed rather than admit the caller.
	broken := stubRevocations{err: errors.New("redis down")}
	if _, err := tokens.VerifyAccess(context.Background(), token, broken); !errors.Is(err, ErrTokenRevoked) {
		t.Fatalf("expected fail-closed on checker error, got %v", err)
	}

	if _, err := tokens.VerifyAccess(context.Background(), token, stubRevocations{}); err != nil {
		t.Fatalf("expected live session to verify: %v", err)
	}
}

func TestRefreshTokenDigest(t *testing.T) {
	first, err := NewRefreshToken()
	if err != nil {
		t.Fatalf("NewRefreshToken: %v", err)
	}
	second, err := NewRefreshToken()
	if err != nil {
		t.Fatalf("NewRefreshToken: %v", err)
	}
	if first.Plaintext == second.Plaintext {
		t.Fatal("refresh tokens must be unique")
	}
	if first.Digest != RefreshTokenDigest(first.Plaintext) {
		t.Fatal("digest must be reproducible from the plaintext")
	}
	if first.Digest == second.Digest {
		t.Fatal("distinct tokens must have distinct digests")
	}
	if strings.Contains(first.Plaintext, "=") {
		t.Fatalf("refresh token should be URL-safe and unpadded: %q", first.Plaintext)
	}
}

func TestTokenConfigFromEnv(t *testing.T) {
	validSecret := strings.Repeat("ab", 32)

	t.Run("missing secret", func(t *testing.T) {
		t.Setenv("FG_TOKEN_SECRET", "")
		if _, err := TokenConfigFromEnv(); !errors.Is(err, ErrNoSigningKey) {
			t.Fatalf("expected ErrNoSigningKey, got %v", err)
		}
	})

	t.Run("short secret", func(t *testing.T) {
		t.Setenv("FG_TOKEN_SECRET", strings.Repeat("ab", 16-1))
		if _, err := TokenConfigFromEnv(); err == nil {
			t.Fatal("expected a short secret to be rejected")
		}
	})

	t.Run("non-hex secret", func(t *testing.T) {
		t.Setenv("FG_TOKEN_SECRET", strings.Repeat("zz", 32))
		if _, err := TokenConfigFromEnv(); err == nil {
			t.Fatal("expected a non-hex secret to be rejected")
		}
	})

	t.Run("defaults", func(t *testing.T) {
		t.Setenv("FG_TOKEN_SECRET", validSecret)
		cfg, err := TokenConfigFromEnv()
		if err != nil {
			t.Fatalf("TokenConfigFromEnv: %v", err)
		}
		if cfg.AccessTTL != DefaultAccessTokenTTL || cfg.RefreshTTL != DefaultRefreshTokenTTL {
			t.Fatalf("unexpected default TTLs: %+v", cfg)
		}
		if cfg.KeyID == "" {
			t.Fatal("expected a derived key id")
		}
	})

	t.Run("ttl overrides", func(t *testing.T) {
		t.Setenv("FG_TOKEN_SECRET", validSecret)
		t.Setenv("FG_ACCESS_TOKEN_TTL", "5m")
		t.Setenv("FG_REFRESH_TOKEN_TTL", "720h")
		cfg, err := TokenConfigFromEnv()
		if err != nil {
			t.Fatalf("TokenConfigFromEnv: %v", err)
		}
		if cfg.AccessTTL != 5*time.Minute || cfg.RefreshTTL != 720*time.Hour {
			t.Fatalf("overrides not applied: %+v", cfg)
		}
	})

	t.Run("out of range ttl", func(t *testing.T) {
		for _, bad := range []string{"30s", "2h", "nonsense"} {
			t.Setenv("FG_TOKEN_SECRET", validSecret)
			t.Setenv("FG_ACCESS_TOKEN_TTL", bad)
			if _, err := TokenConfigFromEnv(); err == nil {
				t.Errorf("expected FG_ACCESS_TOKEN_TTL=%q to be rejected", bad)
			}
		}
	})
}

func TestArgon2ParamsFromEnv(t *testing.T) {
	t.Run("defaults", func(t *testing.T) {
		if got, err := Argon2ParamsFromEnv(); err != nil || got != DefaultArgon2Params() {
			t.Fatalf("got %+v err %v, want defaults", got, err)
		}
	})
	t.Run("overrides", func(t *testing.T) {
		t.Setenv("FG_ARGON2_TIME", "4")
		t.Setenv("FG_ARGON2_MEMORY_KIB", "131072")
		t.Setenv("FG_ARGON2_THREADS", "8")
		got, err := Argon2ParamsFromEnv()
		if err != nil {
			t.Fatalf("Argon2ParamsFromEnv: %v", err)
		}
		if got.Time != 4 || got.Memory != 131072 || got.Threads != 8 {
			t.Fatalf("overrides not applied: %+v", got)
		}
	})
	t.Run("rejects weak or malformed", func(t *testing.T) {
		cases := []struct{ key, value string }{
			{"FG_ARGON2_TIME", "0"},
			{"FG_ARGON2_TIME", "99"},
			{"FG_ARGON2_TIME", "x"},
			{"FG_ARGON2_MEMORY_KIB", "1024"},
			{"FG_ARGON2_MEMORY_KIB", "99999999"},
			{"FG_ARGON2_THREADS", "0"},
			{"FG_ARGON2_THREADS", "64"},
		}
		for _, tc := range cases {
			t.Setenv(tc.key, tc.value)
			if _, err := Argon2ParamsFromEnv(); err == nil {
				t.Errorf("expected %s=%q to be rejected", tc.key, tc.value)
			}
			t.Setenv(tc.key, "")
		}
	})
}
