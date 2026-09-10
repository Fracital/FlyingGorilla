// Package auth owns credentials: password hashing, token minting, and the
// generated GorillaNNNN names given to anonymous accounts.
package auth

import (
	"crypto/rand"
	"crypto/sha256"
	"crypto/subtle"
	"encoding/base64"
	"errors"
	"fmt"
	"math/big"
	"os"
	"strconv"
	"strings"
	"unicode"

	"golang.org/x/crypto/argon2"
)

// Argon2Params are the stored cost parameters; they travel inside the PHC string
// so old hashes keep verifying after the defaults are raised.
type Argon2Params struct {
	Time    uint32
	Memory  uint32
	Threads uint8
	KeyLen  uint32
	SaltLen uint32
}

func DefaultArgon2Params() Argon2Params {
	return Argon2Params{Time: 3, Memory: 64 * 1024, Threads: 4, KeyLen: 32, SaltLen: 16}
}

// Argon2ParamsFromEnv reads FG_ARGON2_* and fails closed on weak or malformed values.
func Argon2ParamsFromEnv() (Argon2Params, error) {
	params := DefaultArgon2Params()
	if raw := os.Getenv("FG_ARGON2_TIME"); raw != "" {
		n, err := strconv.Atoi(raw)
		if err != nil || n < 1 || n > 32 {
			return Argon2Params{}, fmt.Errorf("auth: FG_ARGON2_TIME must be 1-32, got %q", raw)
		}
		params.Time = uint32(n)
	}
	if raw := os.Getenv("FG_ARGON2_MEMORY_KIB"); raw != "" {
		n, err := strconv.Atoi(raw)
		if err != nil || n < 8*1024 || n > 1024*1024 {
			return Argon2Params{}, fmt.Errorf("auth: FG_ARGON2_MEMORY_KIB must be 8192-1048576, got %q", raw)
		}
		params.Memory = uint32(n)
	}
	if raw := os.Getenv("FG_ARGON2_THREADS"); raw != "" {
		n, err := strconv.Atoi(raw)
		if err != nil || n < 1 || n > 16 {
			return Argon2Params{}, fmt.Errorf("auth: FG_ARGON2_THREADS must be 1-16, got %q", raw)
		}
		params.Threads = uint8(n)
	}
	return params, nil
}

const (
	MinPasswordLength = 10
	MaxPasswordLength = 128
	MinUsernameLength = 3
	MaxUsernameLength = 20
)

var (
	ErrPasswordTooShort = errors.New("password must be at least 10 characters")
	ErrPasswordTooLong  = errors.New("password must be at most 128 characters")
	ErrPasswordCommon   = errors.New("password is too common")
	ErrPasswordControl  = errors.New("password must not contain control characters")
	ErrInvalidUsername  = errors.New("username must be 3-20 characters of a-z, 0-9 or _")
	ErrReservedUsername = errors.New("username is reserved")
	ErrInvalidHash      = errors.New("auth: malformed password hash")
	ErrMismatch         = errors.New("auth: password does not match")
)

// Deliberately small: a deny list is a speed bump, not a policy engine.
var commonPasswords = map[string]struct{}{
	"password": {}, "password1": {}, "password12": {}, "password123": {},
	"1234567890": {}, "12345678901": {}, "123456789012": {},
	"qwertyuiop": {}, "letmein123": {}, "iloveyou123": {},
	"adminadmin": {}, "welcome123": {}, "flyinggorilla": {},
	"gorillagorilla": {}, "changeme123": {}, "passw0rd123": {},
}

var reservedUsernames = map[string]struct{}{
	"admin": {}, "administrator": {}, "root": {}, "system": {}, "support": {},
	"moderator": {}, "staff": {}, "official": {}, "pinbit": {}, "flyinggorilla": {},
	"gorillaeye": {}, "api": {}, "null": {}, "undefined": {}, "anonymous": {},
	"me": {}, "self": {},
}

// ValidatePassword enforces length, rejects control characters, and screens the deny list.
func ValidatePassword(password string) error {
	if len(password) > MaxPasswordLength {
		return ErrPasswordTooLong
	}
	if len([]rune(password)) < MinPasswordLength {
		return ErrPasswordTooShort
	}
	for _, r := range password {
		if unicode.IsControl(r) {
			return ErrPasswordControl
		}
	}
	if _, common := commonPasswords[strings.ToLower(password)]; common {
		return ErrPasswordCommon
	}
	return nil
}

// NormalizeUsername lowercases and validates; the citext column enforces uniqueness.
func NormalizeUsername(username string) (string, error) {
	normalized := strings.ToLower(strings.TrimSpace(username))
	if len(normalized) < MinUsernameLength || len(normalized) > MaxUsernameLength {
		return "", ErrInvalidUsername
	}
	for _, r := range normalized {
		if !(r >= 'a' && r <= 'z') && !(r >= '0' && r <= '9') && r != '_' {
			return "", ErrInvalidUsername
		}
	}
	if _, reserved := reservedUsernames[normalized]; reserved {
		return "", ErrReservedUsername
	}
	return normalized, nil
}

// HashPassword returns a PHC-encoded Argon2id hash.
func HashPassword(password string, params Argon2Params) (string, error) {
	if err := ValidatePassword(password); err != nil {
		return "", err
	}
	salt := make([]byte, params.SaltLen)
	if _, err := rand.Read(salt); err != nil {
		return "", fmt.Errorf("auth: read salt: %w", err)
	}
	key := argon2.IDKey([]byte(password), salt, params.Time, params.Memory, params.Threads, params.KeyLen)
	return fmt.Sprintf("$argon2id$v=%d$m=%d,t=%d,p=%d$%s$%s",
		argon2.Version, params.Memory, params.Time, params.Threads,
		base64.RawStdEncoding.EncodeToString(salt),
		base64.RawStdEncoding.EncodeToString(key),
	), nil
}

// VerifyPassword is constant-time over the digest and reports whether the stored
// hash used weaker parameters than the current policy.
func VerifyPassword(password, encoded string, current Argon2Params) (rehash bool, err error) {
	fields := strings.Split(encoded, "$")
	if len(fields) != 6 || fields[0] != "" || fields[1] != "argon2id" {
		return false, ErrInvalidHash
	}
	var version int
	if _, err := fmt.Sscanf(fields[2], "v=%d", &version); err != nil || version != argon2.Version {
		return false, ErrInvalidHash
	}
	var memory, time uint32
	var threads uint8
	if _, err := fmt.Sscanf(fields[3], "m=%d,t=%d,p=%d", &memory, &time, &threads); err != nil {
		return false, ErrInvalidHash
	}
	if memory == 0 || time == 0 || threads == 0 {
		return false, ErrInvalidHash
	}
	salt, err := base64.RawStdEncoding.DecodeString(fields[4])
	if err != nil || len(salt) == 0 {
		return false, ErrInvalidHash
	}
	expected, err := base64.RawStdEncoding.DecodeString(fields[5])
	if err != nil || len(expected) == 0 {
		return false, ErrInvalidHash
	}
	actual := argon2.IDKey([]byte(password), salt, time, memory, threads, uint32(len(expected)))
	if subtle.ConstantTimeCompare(actual, expected) != 1 {
		return false, ErrMismatch
	}
	weaker := memory < current.Memory || time < current.Time || uint32(len(expected)) < current.KeyLen
	return weaker, nil
}

// DummyVerify burns comparable work on an unknown username so login timing does
// not reveal whether the account exists.
func DummyVerify(password string, params Argon2Params) {
	salt := make([]byte, params.SaltLen)
	_ = argon2.IDKey([]byte(password), salt, params.Time, params.Memory, params.Threads, params.KeyLen)
}

const generatedNamePrefix = "Gorilla"

// GenerateDisplayName returns names like "Gorilla4821". These are display names,
// not identities, so collisions are acceptable.
func GenerateDisplayName() (string, error) {
	n, err := rand.Int(rand.Reader, big.NewInt(9000))
	if err != nil {
		return "", fmt.Errorf("auth: generate display name: %w", err)
	}
	return generatedNamePrefix + strconv.FormatInt(n.Int64()+1000, 10), nil
}

// DeviceKeyDigest hashes the client's 64-hex device key; only the digest is stored.
func DeviceKeyDigest(deviceKey string) ([32]byte, error) {
	key := strings.ToLower(strings.TrimSpace(deviceKey))
	if len(key) != 64 {
		return [32]byte{}, errors.New("auth: device key must be 64 hex characters")
	}
	for _, r := range key {
		if !(r >= '0' && r <= '9') && !(r >= 'a' && r <= 'f') {
			return [32]byte{}, errors.New("auth: device key must be 64 hex characters")
		}
	}
	return sha256.Sum256([]byte("fg-api/device/v1:" + key)), nil
}
