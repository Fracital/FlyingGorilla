package passkeys

import (
	"context"
	"crypto/rand"
	"encoding/base64"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/url"
	"os"
	"strings"
	"time"
	"unicode/utf8"

	"github.com/go-webauthn/webauthn/protocol"
	"github.com/go-webauthn/webauthn/webauthn"
	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"
)

var (
	ErrDisabled        = errors.New("passkeys: disabled")
	ErrNoCredentials   = errors.New("passkeys: no credentials")
	ErrInvalidCeremony = errors.New("passkeys: invalid or expired ceremony")
	ErrInvalidName     = errors.New("passkeys: name must be 1-32 characters")
	ErrNotFound        = errors.New("passkeys: credential not found")
)

const ceremonyTTL = 5 * time.Minute

type Config struct {
	Enabled     bool
	RPID        string
	Origins     []string
	DisplayName string
}

func ConfigFromEnv() (Config, error) {
	raw := strings.TrimSpace(os.Getenv("FG_PASSKEYS_ENABLED"))
	if raw == "" || raw == "false" {
		return Config{}, nil
	}
	if raw != "true" {
		return Config{}, errors.New("FG_PASSKEYS_ENABLED must be true or false")
	}
	config := Config{
		Enabled:     true,
		RPID:        strings.TrimSpace(os.Getenv("FG_PASSKEY_RP_ID")),
		DisplayName: strings.TrimSpace(os.Getenv("FG_PASSKEY_RP_DISPLAY_NAME")),
	}
	if config.RPID == "" || config.DisplayName == "" {
		return Config{}, errors.New("FG_PASSKEY_RP_ID and FG_PASSKEY_RP_DISPLAY_NAME are required")
	}
	for _, rawOrigin := range strings.Split(os.Getenv("FG_PASSKEY_RP_ORIGINS"), ",") {
		origin := strings.TrimSpace(rawOrigin)
		parsed, err := url.Parse(origin)
		if err != nil || parsed.Scheme == "" || parsed.Host == "" || parsed.Path != "" || parsed.RawQuery != "" || parsed.Fragment != "" {
			return Config{}, errors.New("FG_PASSKEY_RP_ORIGINS must contain comma-separated origins")
		}
		config.Origins = append(config.Origins, origin)
	}
	if len(config.Origins) == 0 {
		return Config{}, errors.New("FG_PASSKEY_RP_ORIGINS is required")
	}
	return config, nil
}

type Store struct {
	pool *pgxpool.Pool
	now  func() time.Time
}

func NewStore(pool *pgxpool.Pool, now func() time.Time) *Store {
	return &Store{pool: pool, now: now}
}

type User struct {
	ID          string
	Username    string
	DisplayName string
	credentials []webauthn.Credential
}

func (user User) WebAuthnID() []byte                         { return []byte(user.ID) }
func (user User) WebAuthnName() string                       { return user.Username }
func (user User) WebAuthnDisplayName() string                { return user.DisplayName }
func (user User) WebAuthnCredentials() []webauthn.Credential { return user.credentials }
func (user User) HasCredentials() bool                       { return len(user.credentials) != 0 }

type CredentialView struct {
	ID         string     `json:"id"`
	Name       string     `json:"name"`
	CreatedAt  time.Time  `json:"created_at"`
	LastUsedAt *time.Time `json:"last_used_at,omitempty"`
}

func normalizeName(name string) (string, error) {
	name = strings.TrimSpace(name)
	if utf8.RuneCountInString(name) < 1 || utf8.RuneCountInString(name) > 32 {
		return "", ErrInvalidName
	}
	return name, nil
}

func decodeCredentialID(id string) ([]byte, error) {
	decoded, err := base64.RawURLEncoding.DecodeString(id)
	if err != nil || len(decoded) == 0 {
		return nil, ErrNotFound
	}
	return decoded, nil
}

func (store *Store) ListCredentials(ctx context.Context, accountID, rpID string) ([]CredentialView, error) {
	rows, err := store.pool.Query(ctx, `SELECT credential_id, name, created_at, last_used_at
		FROM passkey_credentials WHERE account_id = $1 AND rp_id = $2 ORDER BY created_at, credential_id`, accountID, rpID)
	if err != nil {
		return nil, fmt.Errorf("passkeys: list credentials: %w", err)
	}
	defer rows.Close()
	credentials := make([]CredentialView, 0)
	for rows.Next() {
		var credentialID []byte
		var credential CredentialView
		if err := rows.Scan(&credentialID, &credential.Name, &credential.CreatedAt, &credential.LastUsedAt); err != nil {
			return nil, fmt.Errorf("passkeys: scan credential metadata: %w", err)
		}
		credential.ID = base64.RawURLEncoding.EncodeToString(credentialID)
		credentials = append(credentials, credential)
	}
	if err := rows.Err(); err != nil {
		return nil, fmt.Errorf("passkeys: iterate credential metadata: %w", err)
	}
	return credentials, nil
}

func (store *Store) RenameCredential(ctx context.Context, accountID, rpID, id, name string) error {
	credentialID, err := decodeCredentialID(id)
	if err != nil {
		return err
	}
	name, err = normalizeName(name)
	if err != nil {
		return err
	}
	tag, err := store.pool.Exec(ctx, `UPDATE passkey_credentials SET name = $4
		WHERE account_id = $1 AND rp_id = $2 AND credential_id = $3`, accountID, rpID, credentialID, name)
	if err != nil {
		return fmt.Errorf("passkeys: rename credential: %w", err)
	}
	if tag.RowsAffected() != 1 {
		return ErrNotFound
	}
	return nil
}

func (store *Store) DeleteCredential(ctx context.Context, accountID, rpID, id string) error {
	credentialID, err := decodeCredentialID(id)
	if err != nil {
		return err
	}
	tag, err := store.pool.Exec(ctx, `DELETE FROM passkey_credentials
		WHERE account_id = $1 AND rp_id = $2 AND credential_id = $3`, accountID, rpID, credentialID)
	if err != nil {
		return fmt.Errorf("passkeys: delete credential: %w", err)
	}
	if tag.RowsAffected() != 1 {
		return ErrNotFound
	}
	return nil
}

func (store *Store) User(ctx context.Context, accountID, username, displayName, rpID string) (User, error) {
	rows, err := store.pool.Query(ctx, `SELECT credential FROM passkey_credentials WHERE account_id = $1 AND rp_id = $2 ORDER BY created_at`, accountID, rpID)
	if err != nil {
		return User{}, fmt.Errorf("passkeys: query credentials: %w", err)
	}
	defer rows.Close()
	user := User{ID: accountID, Username: username, DisplayName: displayName}
	for rows.Next() {
		var body []byte
		if err := rows.Scan(&body); err != nil {
			return User{}, fmt.Errorf("passkeys: scan credential: %w", err)
		}
		var credential webauthn.Credential
		if err := json.Unmarshal(body, &credential); err != nil {
			return User{}, fmt.Errorf("passkeys: decode credential: %w", err)
		}
		user.credentials = append(user.credentials, credential)
	}
	if err := rows.Err(); err != nil {
		return User{}, fmt.Errorf("passkeys: iterate credentials: %w", err)
	}
	return user, nil
}

func (store *Store) SaveCredential(ctx context.Context, accountID, rpID string, credential webauthn.Credential) error {
	body, err := json.Marshal(credential)
	if err != nil {
		return fmt.Errorf("passkeys: encode credential: %w", err)
	}
	tag, err := store.pool.Exec(ctx, `INSERT INTO passkey_credentials (account_id, rp_id, credential_id, name, credential)
		VALUES ($1, $2, $3, (SELECT 'Passkey ' || (count(*) + 1)::text FROM passkey_credentials WHERE account_id = $1 AND rp_id = $2), $4)
		ON CONFLICT (rp_id, credential_id) DO UPDATE
		SET credential = EXCLUDED.credential, updated_at = now(), last_used_at = now()
		WHERE passkey_credentials.account_id = EXCLUDED.account_id`, accountID, rpID, credential.ID, body)
	if err != nil {
		return fmt.Errorf("passkeys: save credential: %w", err)
	}
	if tag.RowsAffected() != 1 {
		return errors.New("passkeys: credential belongs to another account")
	}
	return nil
}

func (store *Store) SaveNamedCredential(ctx context.Context, accountID, rpID, name string, credential webauthn.Credential) error {
	name, err := normalizeName(name)
	if err != nil {
		return err
	}
	body, err := json.Marshal(credential)
	if err != nil {
		return fmt.Errorf("passkeys: encode credential: %w", err)
	}
	tag, err := store.pool.Exec(ctx, `INSERT INTO passkey_credentials (account_id, rp_id, credential_id, name, credential)
		VALUES ($1, $2, $3, $4, $5)
		ON CONFLICT (rp_id, credential_id) DO UPDATE
		SET credential = EXCLUDED.credential, updated_at = now(), last_used_at = now()
		WHERE passkey_credentials.account_id = EXCLUDED.account_id`, accountID, rpID, credential.ID, name, body)
	if err != nil {
		return fmt.Errorf("passkeys: save named credential: %w", err)
	}
	if tag.RowsAffected() != 1 {
		return errors.New("passkeys: credential belongs to another account")
	}
	return nil
}

func (store *Store) createCeremony(ctx context.Context, accountID, rpID, kind string, session webauthn.SessionData) (string, error) {
	body, err := json.Marshal(session)
	if err != nil {
		return "", fmt.Errorf("passkeys: encode ceremony: %w", err)
	}
	bytes := make([]byte, 24)
	if _, err := rand.Read(bytes); err != nil {
		return "", err
	}
	id := hex.EncodeToString(bytes)
	_, err = store.pool.Exec(ctx, `INSERT INTO passkey_ceremonies (id, account_id, rp_id, kind, session, expires_at) VALUES ($1, $2, $3, $4, $5, $6)`, id, accountID, rpID, kind, body, store.now().Add(ceremonyTTL))
	if err != nil {
		return "", fmt.Errorf("passkeys: create ceremony: %w", err)
	}
	return id, nil
}

func (store *Store) createDiscoverableCeremony(ctx context.Context, rpID string, session webauthn.SessionData) (string, error) {
	body, err := json.Marshal(session)
	if err != nil {
		return "", fmt.Errorf("passkeys: encode ceremony: %w", err)
	}
	bytes := make([]byte, 24)
	if _, err := rand.Read(bytes); err != nil {
		return "", err
	}
	id := hex.EncodeToString(bytes)
	_, err = store.pool.Exec(ctx, `INSERT INTO passkey_ceremonies (id, account_id, rp_id, kind, session, expires_at) VALUES ($1, NULL, $2, 'discoverable_assertion', $3, $4)`, id, rpID, body, store.now().Add(ceremonyTTL))
	if err != nil {
		return "", fmt.Errorf("passkeys: create discoverable ceremony: %w", err)
	}
	return id, nil
}

func (store *Store) consumeCeremony(ctx context.Context, id, rpID, kind string) (string, webauthn.SessionData, error) {
	var accountID *string
	var body []byte
	err := store.pool.QueryRow(ctx, `DELETE FROM passkey_ceremonies WHERE id = $1 AND rp_id = $2 AND kind = $3 AND expires_at > $4 RETURNING account_id::text, session`, id, rpID, kind, store.now()).Scan(&accountID, &body)
	if errors.Is(err, pgx.ErrNoRows) {
		return "", webauthn.SessionData{}, ErrInvalidCeremony
	}
	if err != nil {
		return "", webauthn.SessionData{}, fmt.Errorf("passkeys: consume ceremony: %w", err)
	}
	var session webauthn.SessionData
	if err := json.Unmarshal(body, &session); err != nil {
		return "", webauthn.SessionData{}, fmt.Errorf("passkeys: decode ceremony: %w", err)
	}
	if accountID == nil {
		return "", session, nil
	}
	return *accountID, session, nil
}

type Service struct {
	Config   Config
	Store    *Store
	WebAuthn *webauthn.WebAuthn
}

func New(config Config, store *Store) (*Service, error) {
	if !config.Enabled {
		return nil, nil
	}
	web, err := webauthn.New(&webauthn.Config{RPDisplayName: config.DisplayName, RPID: config.RPID, RPOrigins: config.Origins})
	if err != nil {
		return nil, fmt.Errorf("passkeys: invalid configuration: %w", err)
	}
	return &Service{Config: config, Store: store, WebAuthn: web}, nil
}

func (service *Service) BeginEnrollment(ctx context.Context, user User) (string, *protocol.CredentialCreation, error) {
	options, session, err := service.WebAuthn.BeginRegistration(user,
		webauthn.WithResidentKeyRequirement(protocol.ResidentKeyRequirementRequired))
	if err != nil {
		return "", nil, err
	}
	id, err := service.Store.createCeremony(ctx, user.ID, service.Config.RPID, "enrollment", *session)
	return id, options, err
}

func (service *Service) FinishEnrollment(ctx context.Context, user User, ceremonyID, name string, response io.Reader) error {
	name, err := normalizeName(name)
	if err != nil {
		return err
	}
	accountID, session, err := service.Store.consumeCeremony(ctx, ceremonyID, service.Config.RPID, "enrollment")
	if err != nil || accountID != user.ID {
		return ErrInvalidCeremony
	}
	parsed, err := protocol.ParseCredentialCreationResponseBody(response)
	if err != nil {
		return err
	}
	credential, err := service.WebAuthn.CreateCredential(user, session, parsed)
	if err != nil {
		return err
	}
	return service.Store.SaveNamedCredential(ctx, user.ID, service.Config.RPID, name, *credential)
}

func (service *Service) BeginAssertion(ctx context.Context, user User) (string, *protocol.CredentialAssertion, error) {
	if len(user.credentials) == 0 {
		return "", nil, ErrNoCredentials
	}
	options, session, err := service.WebAuthn.BeginLogin(user)
	if err != nil {
		return "", nil, err
	}
	id, err := service.Store.createCeremony(ctx, user.ID, service.Config.RPID, "assertion", *session)
	return id, options, err
}

func (service *Service) BeginDiscoverableAssertion(ctx context.Context) (string, *protocol.CredentialAssertion, error) {
	options, session, err := service.WebAuthn.BeginDiscoverableLogin()
	if err != nil {
		return "", nil, err
	}
	id, err := service.Store.createDiscoverableCeremony(ctx, service.Config.RPID, *session)
	return id, options, err
}

func (service *Service) FinishDiscoverableAssertion(ctx context.Context, ceremonyID string, response io.Reader, loadUser func(context.Context, string) (User, error)) (User, error) {
	accountID, session, err := service.Store.consumeCeremony(ctx, ceremonyID, service.Config.RPID, "discoverable_assertion")
	if err != nil || accountID != "" {
		return User{}, ErrInvalidCeremony
	}
	parsed, err := protocol.ParseCredentialRequestResponseBody(response)
	if err != nil {
		return User{}, err
	}
	var authenticated User
	credential, err := service.WebAuthn.ValidateDiscoverableLogin(func(rawID, userHandle []byte) (webauthn.User, error) {
		user, loadErr := loadUser(ctx, string(userHandle))
		if loadErr != nil {
			return nil, loadErr
		}
		authenticated = user
		return user, nil
	}, session, parsed)
	if err != nil || authenticated.ID == "" {
		return User{}, err
	}
	if err := service.Store.SaveCredential(ctx, authenticated.ID, service.Config.RPID, *credential); err != nil {
		return User{}, err
	}
	return authenticated, nil
}

func (service *Service) FinishAssertion(ctx context.Context, ceremonyID string, response io.Reader, loadUser func(context.Context, string) (User, error)) (User, error) {
	accountID, session, err := service.Store.consumeCeremony(ctx, ceremonyID, service.Config.RPID, "assertion")
	if err != nil {
		return User{}, err
	}
	user, err := loadUser(ctx, accountID)
	if err != nil {
		return User{}, err
	}
	parsed, err := protocol.ParseCredentialRequestResponseBody(response)
	if err != nil {
		return User{}, err
	}
	credential, err := service.WebAuthn.ValidateLogin(user, session, parsed)
	if err != nil {
		return User{}, err
	}
	if err := service.Store.SaveCredential(ctx, user.ID, service.Config.RPID, *credential); err != nil {
		return User{}, err
	}
	return user, nil
}
