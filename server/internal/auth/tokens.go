package auth

import (
	"context"
	"crypto/hmac"
	"crypto/rand"
	"crypto/sha256"
	"crypto/subtle"
	"encoding/base64"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"os"
	"strings"
	"time"
)

const (
	DefaultAccessTokenTTL  = 15 * time.Minute
	DefaultRefreshTokenTTL = 90 * 24 * time.Hour
)

var (
	ErrNoSigningKey = errors.New("auth: FG_TOKEN_SECRET is not set")
	ErrInvalidToken = errors.New("auth: invalid access token")
	ErrTokenExpired = errors.New("auth: access token expired")
	ErrTokenRevoked = errors.New("auth: session revoked")
)

// TokenConfig holds the access-token signing key and both token lifetimes.
type TokenConfig struct {
	SigningKey []byte
	KeyID      string
	AccessTTL  time.Duration
	RefreshTTL time.Duration
}

// TokenConfigFromEnv reads FG_TOKEN_SECRET and the TTL overrides, failing closed.
func TokenConfigFromEnv() (TokenConfig, error) {
	raw := strings.TrimSpace(os.Getenv("FG_TOKEN_SECRET"))
	if raw == "" {
		return TokenConfig{}, ErrNoSigningKey
	}
	key, err := hex.DecodeString(raw)
	if err != nil || len(key) < 32 {
		return TokenConfig{}, errors.New("auth: FG_TOKEN_SECRET must be at least 32 bytes of hex")
	}
	cfg := TokenConfig{SigningKey: key, AccessTTL: DefaultAccessTokenTTL, RefreshTTL: DefaultRefreshTokenTTL}

	sum := sha256.Sum256(key)
	cfg.KeyID = hex.EncodeToString(sum[:4])

	if value := os.Getenv("FG_ACCESS_TOKEN_TTL"); value != "" {
		d, err := time.ParseDuration(value)
		if err != nil || d < time.Minute || d > time.Hour {
			return TokenConfig{}, fmt.Errorf("auth: FG_ACCESS_TOKEN_TTL must be a duration in [1m, 1h], got %q", value)
		}
		cfg.AccessTTL = d
	}
	if value := os.Getenv("FG_REFRESH_TOKEN_TTL"); value != "" {
		d, err := time.ParseDuration(value)
		if err != nil || d < time.Hour || d > 365*24*time.Hour {
			return TokenConfig{}, fmt.Errorf("auth: FG_REFRESH_TOKEN_TTL must be a duration in [1h, 8760h], got %q", value)
		}
		cfg.RefreshTTL = d
	}
	return cfg, nil
}

// Claims is the access-token payload. It carries only what the auth gate needs.
type Claims struct {
	AccountID   string `json:"sub"`
	SessionID   string `json:"sid"`
	IsAnonymous bool   `json:"anon"`
	IssuedAt    int64  `json:"iat"`
	ExpiresAt   int64  `json:"exp"`
	KeyID       string `json:"kid"`
}

// Principal is the resolved caller identity handed to request handlers.
type Principal struct {
	AccountID   string
	SessionID   string
	IsAnonymous bool
}

// RevocationChecker lets token verification consult the session denylist.
type RevocationChecker interface {
	SessionRevoked(ctx context.Context, sessionID string) (bool, error)
}

// Tokens mints and verifies access tokens and mints opaque refresh tokens.
type Tokens struct {
	config TokenConfig
	now    func() time.Time
}

func NewTokens(config TokenConfig, now func() time.Time) *Tokens {
	if now == nil {
		now = time.Now
	}
	return &Tokens{config: config, now: now}
}

func (t *Tokens) AccessTTL() time.Duration  { return t.config.AccessTTL }
func (t *Tokens) RefreshTTL() time.Duration { return t.config.RefreshTTL }

func (t *Tokens) sign(payload []byte) []byte {
	mac := hmac.New(sha256.New, t.config.SigningKey)
	mac.Write([]byte("fg-api/access/v1:"))
	mac.Write(payload)
	return mac.Sum(nil)
}

// MintAccess returns a signed access token of the form base64(claims).base64(mac).
func (t *Tokens) MintAccess(principal Principal) (string, Claims, error) {
	if principal.AccountID == "" || principal.SessionID == "" {
		return "", Claims{}, errors.New("auth: access token needs an account and session")
	}
	issued := t.now().UTC()
	claims := Claims{
		AccountID:   principal.AccountID,
		SessionID:   principal.SessionID,
		IsAnonymous: principal.IsAnonymous,
		IssuedAt:    issued.Unix(),
		ExpiresAt:   issued.Add(t.config.AccessTTL).Unix(),
		KeyID:       t.config.KeyID,
	}
	payload, err := json.Marshal(claims)
	if err != nil {
		return "", Claims{}, fmt.Errorf("auth: encode claims: %w", err)
	}
	token := base64.RawURLEncoding.EncodeToString(payload) + "." + base64.RawURLEncoding.EncodeToString(t.sign(payload))
	return token, claims, nil
}

// VerifyAccess checks the signature and expiry, then the revocation denylist.
// A checker error is treated as revoked so a cold cache cannot honour a signed-out token.
func (t *Tokens) VerifyAccess(ctx context.Context, token string, revoked RevocationChecker) (Principal, error) {
	parts := strings.Split(token, ".")
	if len(parts) != 2 {
		return Principal{}, ErrInvalidToken
	}
	payload, err := base64.RawURLEncoding.DecodeString(parts[0])
	if err != nil {
		return Principal{}, ErrInvalidToken
	}
	provided, err := base64.RawURLEncoding.DecodeString(parts[1])
	if err != nil {
		return Principal{}, ErrInvalidToken
	}
	if subtle.ConstantTimeCompare(provided, t.sign(payload)) != 1 {
		return Principal{}, ErrInvalidToken
	}
	var claims Claims
	if err := json.Unmarshal(payload, &claims); err != nil {
		return Principal{}, ErrInvalidToken
	}
	if claims.AccountID == "" || claims.SessionID == "" {
		return Principal{}, ErrInvalidToken
	}
	if t.now().UTC().Unix() >= claims.ExpiresAt {
		return Principal{}, ErrTokenExpired
	}
	if revoked != nil {
		gone, err := revoked.SessionRevoked(ctx, claims.SessionID)
		if err != nil || gone {
			return Principal{}, ErrTokenRevoked
		}
	}
	return Principal{AccountID: claims.AccountID, SessionID: claims.SessionID, IsAnonymous: claims.IsAnonymous}, nil
}

// RefreshToken is opaque to the client; only its digest is stored.
type RefreshToken struct {
	Plaintext string
	Digest    [32]byte
}

func NewRefreshToken() (RefreshToken, error) {
	value := make([]byte, 32)
	if _, err := rand.Read(value); err != nil {
		return RefreshToken{}, fmt.Errorf("auth: generate refresh token: %w", err)
	}
	plaintext := base64.RawURLEncoding.EncodeToString(value)
	return RefreshToken{Plaintext: plaintext, Digest: RefreshTokenDigest(plaintext)}, nil
}

func RefreshTokenDigest(plaintext string) [32]byte {
	return sha256.Sum256([]byte("fg-api/refresh/v1:" + plaintext))
}
