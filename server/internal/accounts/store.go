// Package accounts is the Postgres-backed store for accounts, device
// credentials, and refresh-token sessions.
package accounts

import (
	"context"
	"crypto/rand"
	"encoding/hex"
	"errors"
	"fmt"
	"time"

	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgconn"
	"github.com/jackc/pgx/v5/pgxpool"
)

var (
	ErrNotFound        = errors.New("accounts: account not found")
	ErrUsernameTaken   = errors.New("accounts: username already taken")
	ErrAlreadyClaimed  = errors.New("accounts: account already has credentials")
	ErrNotClaimed      = errors.New("accounts: account has no password")
	ErrDisabled        = errors.New("accounts: account is disabled")
	ErrSessionNotFound = errors.New("accounts: session not found")
	ErrSessionReplayed = errors.New("accounts: refresh token reused")
	ErrDeviceLinked    = errors.New("accounts: device already linked to another account")
	ErrInvalidBoard    = errors.New("accounts: invalid leaderboard")

	ErrIdempotencyConflict = errors.New("accounts: idempotency key reused with a different value")
)

// Account mirrors a row of the accounts table.
type Account struct {
	ID           string
	Username     string
	PasswordHash string
	DisplayName  string
	IsAnonymous  bool
	CreatedAt    time.Time
	UpdatedAt    time.Time
	Disabled     bool
}

// Session mirrors a row of the sessions table; the refresh token itself is never stored.
type Session struct {
	ID        string
	AccountID string
	FamilyID  string
	IssuedAt  time.Time
	ExpiresAt time.Time
	Revoked   bool
	UserAgent string
}

// Progress mirrors the progress row that drives the menu level.
type Progress struct {
	ClearedLevel     int
	EndlessBest      int
	SlotMachineLevel int
	PlayerRank       int
	ChestProgress    int
}

// LeaderboardEntry is a ranked account score.
type LeaderboardEntry struct {
	AccountID   string
	DisplayName string
	Score       int
	Position    int
}

type Store struct {
	pool *pgxpool.Pool
}

func NewStore(pool *pgxpool.Pool) *Store { return &Store{pool: pool} }

const accountColumns = `id::text, coalesce(username::text, ''), coalesce(password_hash, ''), display_name, is_anonymous, created_at, updated_at, (disabled_at IS NOT NULL)`

func scanAccount(row pgx.Row) (Account, error) {
	var account Account
	err := row.Scan(&account.ID, &account.Username, &account.PasswordHash, &account.DisplayName,
		&account.IsAnonymous, &account.CreatedAt, &account.UpdatedAt, &account.Disabled)
	if errors.Is(err, pgx.ErrNoRows) {
		return Account{}, ErrNotFound
	}
	if err != nil {
		return Account{}, fmt.Errorf("accounts: scan account: %w", err)
	}
	return account, nil
}

func isUniqueViolation(err error, constraint string) bool {
	var pgErr *pgconn.PgError
	if !errors.As(err, &pgErr) || pgErr.Code != "23505" {
		return false
	}
	return constraint == "" || pgErr.ConstraintName == constraint
}

// EnsureAnonymous returns the account already bound to this device digest, or
// creates one. It is idempotent so a retried first-launch call cannot fork an account.
func (s *Store) EnsureAnonymous(ctx context.Context, deviceDigest [32]byte, displayName string) (Account, bool, error) {
	if existing, err := s.ByDevice(ctx, deviceDigest); err == nil {
		return existing, false, nil
	} else if !errors.Is(err, ErrNotFound) {
		return Account{}, false, err
	}

	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return Account{}, false, fmt.Errorf("accounts: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()

	account, err := scanAccount(tx.QueryRow(ctx,
		`INSERT INTO accounts (display_name) VALUES ($1) RETURNING `+accountColumns, displayName))
	if err != nil {
		return Account{}, false, err
	}
	if _, err := tx.Exec(ctx, `INSERT INTO progress (account_id, gold_base) VALUES ($1, 101)`, account.ID); err != nil {
		return Account{}, false, fmt.Errorf("accounts: seed progress: %w", err)
	}
	if _, err := tx.Exec(ctx, `INSERT INTO skin_ownership (account_id, kind, item_id, level)
		VALUES ($1, 'gorilla', 0, 1), ($1, 'wing', 0, 1)
		ON CONFLICT (account_id, kind, item_id) DO NOTHING`, account.ID); err != nil {
		return Account{}, false, fmt.Errorf("accounts: seed default skin: %w", err)
	}
	if _, err := tx.Exec(ctx, `INSERT INTO account_grants (account_id, grant_key)
		VALUES ($1, 'title_start')`, account.ID); err != nil {
		return Account{}, false, fmt.Errorf("accounts: seed title grant: %w", err)
	}
	_, err = tx.Exec(ctx,
		`INSERT INTO device_credentials (account_id, credential_hash) VALUES ($1, $2)`,
		account.ID, deviceDigest[:])
	if isUniqueViolation(err, "") {
		// Another request registered this device first; adopt that account instead.
		_ = tx.Rollback(context.WithoutCancel(ctx))
		existing, lookupErr := s.ByDevice(ctx, deviceDigest)
		if lookupErr != nil {
			return Account{}, false, lookupErr
		}
		return existing, false, nil
	}
	if err != nil {
		return Account{}, false, fmt.Errorf("accounts: link device: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return Account{}, false, fmt.Errorf("accounts: commit: %w", err)
	}
	return account, true, nil
}

func (s *Store) ByID(ctx context.Context, accountID string) (Account, error) {
	return scanAccount(s.pool.QueryRow(ctx, `SELECT `+accountColumns+` FROM accounts WHERE id = $1`, accountID))
}

func (s *Store) Progress(ctx context.Context, accountID string) (Progress, error) {
	return progressWithin(ctx, s.pool, accountID)
}

// Leaderboard returns one of the original multiplayer boards, or one account's
// rank when accountID is non-empty. Level progress is GorillaEye-validated;
// endless and slot use their dedicated progress columns.
func (s *Store) Leaderboard(ctx context.Context, mode string, class *int, limit, offset int, accountID string) ([]LeaderboardEntry, error) {
	scoreColumn := "p.cleared_level"
	switch mode {
	case "", "level":
		if class != nil {
			return nil, ErrInvalidBoard
		}
	case "endless":
		scoreColumn = "p.endless_best"
		if class != nil && (*class < 0 || *class > 100) {
			return nil, ErrInvalidBoard
		}
	case "slot":
		scoreColumn = "p.slot_machine_level"
		if class != nil {
			return nil, ErrInvalidBoard
		}
	default:
		return nil, ErrInvalidBoard
	}

	query := fmt.Sprintf(`WITH ranked AS (
		SELECT a.id::text AS account_id, a.display_name, %s AS score,
			row_number() OVER (ORDER BY %s DESC, a.id) AS position
		FROM accounts a
		JOIN progress p ON p.account_id = a.id
		WHERE a.disabled_at IS NULL AND %s > 0
			AND ($1::int IS NULL OR p.player_rank = $1)
	)
	SELECT account_id, display_name, score, position FROM ranked
	WHERE ($2::uuid IS NULL OR account_id = $2::text)
	ORDER BY position LIMIT $3 OFFSET $4`, scoreColumn, scoreColumn, scoreColumn)
	rows, err := s.pool.Query(ctx, query, class, nullableAccountID(accountID), limit, offset)
	if err != nil {
		return nil, fmt.Errorf("accounts: query leaderboard: %w", err)
	}
	defer rows.Close()

	entries := make([]LeaderboardEntry, 0)
	for rows.Next() {
		var entry LeaderboardEntry
		if err := rows.Scan(&entry.AccountID, &entry.DisplayName, &entry.Score, &entry.Position); err != nil {
			return nil, fmt.Errorf("accounts: scan leaderboard: %w", err)
		}
		entries = append(entries, entry)
	}
	if err := rows.Err(); err != nil {
		return nil, fmt.Errorf("accounts: iterate leaderboard: %w", err)
	}
	return entries, nil
}

func nullableAccountID(accountID string) any {
	if accountID == "" {
		return nil
	}
	return accountID
}

// rowQuerier lets progress be read from either the pool or an open transaction.
type rowQuerier interface {
	QueryRow(ctx context.Context, sql string, args ...any) pgx.Row
}

func progressWithin(ctx context.Context, q rowQuerier, accountID string) (Progress, error) {
	var progress Progress
	err := q.QueryRow(ctx,
		`SELECT cleared_level, endless_best, slot_machine_level, player_rank, chest_progress
		FROM progress WHERE account_id = $1`, accountID).
		Scan(&progress.ClearedLevel, &progress.EndlessBest, &progress.SlotMachineLevel,
			&progress.PlayerRank, &progress.ChestProgress)
	if errors.Is(err, pgx.ErrNoRows) {
		return Progress{}, ErrNotFound
	}
	if err != nil {
		return Progress{}, fmt.Errorf("accounts: scan progress: %w", err)
	}
	return progress, nil
}

// A chest is earned every fifth accepted submission, matching the legacy
// bbolt payout rate.
const chestCompletionThreshold = 5

const grantedChestItemID = "chest_0"

type EarnedChest struct {
	ItemID        string
	InstanceID    string
	RemainingUses int
}

type Submission struct {
	Progress    Progress
	EarnedChest *EarnedChest
}

func newInstanceID() (string, error) {
	var raw [16]byte
	if _, err := rand.Read(raw[:]); err != nil {
		return "", fmt.Errorf("accounts: instance id: %w", err)
	}
	return hex.EncodeToString(raw[:]), nil
}

// creditChest advances chest progress for one newly accepted submission and
// grants a chest on the fifth. The modulo keeps the stored counter inside the
// column's 0..4 check constraint without a separate reset.
func creditChest(ctx context.Context, tx pgx.Tx, accountID string) (*EarnedChest, int, error) {
	var counter int
	if err := tx.QueryRow(ctx,
		`UPDATE progress SET chest_progress = (chest_progress + 1) % $2, updated_at = now()
		WHERE account_id = $1
		RETURNING chest_progress`,
		accountID, chestCompletionThreshold).Scan(&counter); err != nil {
		return nil, 0, fmt.Errorf("accounts: credit chest: %w", err)
	}
	if counter != 0 {
		return nil, counter, nil
	}

	chest := EarnedChest{ItemID: grantedChestItemID}
	err := tx.QueryRow(ctx,
		`SELECT instance_id, remaining_uses FROM inventory_items
		WHERE account_id = $1 AND item_id = $2 ORDER BY instance_id LIMIT 1 FOR UPDATE`,
		accountID, grantedChestItemID).Scan(&chest.InstanceID, &chest.RemainingUses)
	switch {
	case errors.Is(err, pgx.ErrNoRows):
		instance, idErr := newInstanceID()
		if idErr != nil {
			return nil, 0, idErr
		}
		if _, err := tx.Exec(ctx,
			`INSERT INTO inventory_items (account_id, instance_id, item_id, remaining_uses)
			VALUES ($1, $2, $3, 1)`, accountID, instance, grantedChestItemID); err != nil {
			return nil, 0, fmt.Errorf("accounts: grant chest: %w", err)
		}
		chest.InstanceID, chest.RemainingUses = instance, 1
	case err != nil:
		return nil, 0, fmt.Errorf("accounts: find chest stack: %w", err)
	default:
		if err := tx.QueryRow(ctx,
			`UPDATE inventory_items SET remaining_uses = remaining_uses + 1
			WHERE account_id = $1 AND instance_id = $2
			RETURNING remaining_uses`,
			accountID, chest.InstanceID).Scan(&chest.RemainingUses); err != nil {
			return nil, 0, fmt.Errorf("accounts: stack chest: %w", err)
		}
	}
	return &chest, 0, nil
}

// SubmitLevel records a cleared level. Progress only ever moves forward, so a
// replayed or out-of-order submission cannot lower it, and only a submission
// that actually advances the record earns chest credit.
func (s *Store) SubmitLevel(ctx context.Context, accountID string, level int) (Submission, error) {
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return Submission{}, fmt.Errorf("accounts: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()

	var current int
	err = tx.QueryRow(ctx,
		`SELECT cleared_level FROM progress WHERE account_id = $1 FOR UPDATE`,
		accountID).Scan(&current)
	if errors.Is(err, pgx.ErrNoRows) {
		return Submission{}, ErrNotFound
	}
	if err != nil {
		return Submission{}, fmt.Errorf("accounts: lock progress: %w", err)
	}

	var submission Submission
	if level > current {
		if _, err := tx.Exec(ctx,
			`UPDATE progress SET cleared_level = $2, updated_at = now() WHERE account_id = $1`,
			accountID, level); err != nil {
			return Submission{}, fmt.Errorf("accounts: submit level: %w", err)
		}
		chest, _, err := creditChest(ctx, tx, accountID)
		if err != nil {
			return Submission{}, err
		}
		submission.EarnedChest = chest
	}

	submission.Progress, err = progressWithin(ctx, tx, accountID)
	if err != nil {
		return Submission{}, err
	}
	if err := tx.Commit(ctx); err != nil {
		return Submission{}, fmt.Errorf("accounts: commit: %w", err)
	}
	return submission, nil
}

// SubmitEndless records an endless score under an idempotency key. Replaying the
// same key is a no-op; reusing it for a different score is a conflict.
func (s *Store) SubmitEndless(ctx context.Context, accountID string, score int, keyHash [32]byte) (Submission, error) {
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return Submission{}, fmt.Errorf("accounts: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()

	var recordedScore int
	err = tx.QueryRow(ctx,
		`SELECT (response->>'score')::int FROM idempotency_receipts
		WHERE account_id = $1 AND scope = 'stats/endless' AND key_hash = $2`,
		accountID, keyHash[:]).Scan(&recordedScore)
	if err == nil {
		if recordedScore != score {
			return Submission{}, ErrIdempotencyConflict
		}
		progress, err := s.Progress(ctx, accountID)
		if err != nil {
			return Submission{}, err
		}
		return Submission{Progress: progress}, nil
	}
	if !errors.Is(err, pgx.ErrNoRows) {
		return Submission{}, fmt.Errorf("accounts: endless receipt: %w", err)
	}

	var current int
	err = tx.QueryRow(ctx,
		`SELECT endless_best FROM progress WHERE account_id = $1 FOR UPDATE`,
		accountID).Scan(&current)
	if errors.Is(err, pgx.ErrNoRows) {
		return Submission{}, ErrNotFound
	}
	if err != nil {
		return Submission{}, fmt.Errorf("accounts: lock progress: %w", err)
	}

	var submission Submission
	if score > current {
		if _, err := tx.Exec(ctx,
			`UPDATE progress SET endless_best = $2, updated_at = now() WHERE account_id = $1`,
			accountID, score); err != nil {
			return Submission{}, fmt.Errorf("accounts: submit endless: %w", err)
		}
		chest, _, err := creditChest(ctx, tx, accountID)
		if err != nil {
			return Submission{}, err
		}
		submission.EarnedChest = chest
	}

	if _, err := tx.Exec(ctx,
		`INSERT INTO idempotency_receipts (account_id, scope, key_hash, response)
		VALUES ($1, 'stats/endless', $2, jsonb_build_object('score', $3::int))`,
		accountID, keyHash[:], score); err != nil {
		return Submission{}, fmt.Errorf("accounts: endless receipt insert: %w", err)
	}

	submission.Progress, err = progressWithin(ctx, tx, accountID)
	if err != nil {
		return Submission{}, err
	}
	if err := tx.Commit(ctx); err != nil {
		return Submission{}, fmt.Errorf("accounts: commit: %w", err)
	}
	return submission, nil
}

// SubmitSlot records a slot machine level; it only ever moves forward.
func (s *Store) SubmitSlot(ctx context.Context, accountID string, level int) (Progress, error) {
	var progress Progress
	err := s.pool.QueryRow(ctx,
		`UPDATE progress SET slot_machine_level = GREATEST(slot_machine_level, $2), updated_at = now()
		WHERE account_id = $1
		RETURNING cleared_level, endless_best, slot_machine_level, player_rank, chest_progress`,
		accountID, level).
		Scan(&progress.ClearedLevel, &progress.EndlessBest, &progress.SlotMachineLevel,
			&progress.PlayerRank, &progress.ChestProgress)
	if errors.Is(err, pgx.ErrNoRows) {
		return Progress{}, ErrNotFound
	}
	if err != nil {
		return Progress{}, fmt.Errorf("accounts: submit slot: %w", err)
	}
	return progress, nil
}

func (s *Store) ByUsername(ctx context.Context, username string) (Account, error) {
	return scanAccount(s.pool.QueryRow(ctx, `SELECT `+accountColumns+` FROM accounts WHERE username = $1`, username))
}

func (s *Store) ByDevice(ctx context.Context, deviceDigest [32]byte) (Account, error) {
	return scanAccount(s.pool.QueryRow(ctx, `SELECT a.id::text, coalesce(a.username::text, ''), coalesce(a.password_hash, ''),
		a.display_name, a.is_anonymous, a.created_at, a.updated_at, (a.disabled_at IS NOT NULL)
		FROM accounts a JOIN device_credentials d ON d.account_id = a.id
		WHERE d.credential_hash = $1`, deviceDigest[:]))
}

// TouchDevice records that a device credential was used, for support and audit.
func (s *Store) TouchDevice(ctx context.Context, deviceDigest [32]byte) error {
	_, err := s.pool.Exec(ctx,
		`UPDATE device_credentials SET last_seen_at = now() WHERE credential_hash = $1`, deviceDigest[:])
	if err != nil {
		return fmt.Errorf("accounts: touch device: %w", err)
	}
	return nil
}

// Claim upgrades an anonymous account in place, so progress survives the upgrade.
func (s *Store) Claim(ctx context.Context, accountID, username, passwordHash string) (Account, error) {
	account, err := scanAccount(s.pool.QueryRow(ctx,
		`UPDATE accounts SET username = $2, password_hash = $3, is_anonymous = false, updated_at = now()
		 WHERE id = $1 AND is_anonymous AND disabled_at IS NULL
		 RETURNING `+accountColumns, accountID, username, passwordHash))
	if isUniqueViolation(err, "accounts_username_key") {
		return Account{}, ErrUsernameTaken
	}
	if errors.Is(err, ErrNotFound) {
		// Distinguish "no such account" from "already claimed or disabled".
		existing, lookupErr := s.ByID(ctx, accountID)
		if lookupErr != nil {
			return Account{}, lookupErr
		}
		if existing.Disabled {
			return Account{}, ErrDisabled
		}
		return Account{}, ErrAlreadyClaimed
	}
	if err != nil {
		return Account{}, err
	}
	return account, nil
}

// SetPassword rotates the hash on an already-claimed account.
func (s *Store) SetPassword(ctx context.Context, accountID, passwordHash string) error {
	tag, err := s.pool.Exec(ctx,
		`UPDATE accounts SET password_hash = $2, updated_at = now()
		 WHERE id = $1 AND NOT is_anonymous AND disabled_at IS NULL`, accountID, passwordHash)
	if err != nil {
		return fmt.Errorf("accounts: set password: %w", err)
	}
	if tag.RowsAffected() == 0 {
		return ErrNotClaimed
	}
	return nil
}

func (s *Store) SetDisplayName(ctx context.Context, accountID, displayName string) (Account, error) {
	return scanAccount(s.pool.QueryRow(ctx,
		`UPDATE accounts SET display_name = $2, updated_at = now()
		 WHERE id = $1 AND disabled_at IS NULL RETURNING `+accountColumns, accountID, displayName))
}

func (s *Store) SetUsername(ctx context.Context, accountID, username string) (Account, error) {
	account, err := scanAccount(s.pool.QueryRow(ctx,
		`UPDATE accounts SET username = $2, updated_at = now()
		 WHERE id = $1 AND NOT is_anonymous AND disabled_at IS NULL RETURNING `+accountColumns, accountID, username))
	if isUniqueViolation(err, "accounts_username_key") {
		return Account{}, ErrUsernameTaken
	}
	if errors.Is(err, ErrNotFound) {
		return Account{}, ErrNotClaimed
	}
	return account, err
}

// LinkDevice attaches another device to an existing account.
func (s *Store) LinkDevice(ctx context.Context, accountID string, deviceDigest [32]byte) error {
	_, err := s.pool.Exec(ctx,
		`INSERT INTO device_credentials (account_id, credential_hash) VALUES ($1, $2)
		 ON CONFLICT (credential_hash) DO UPDATE SET last_seen_at = now()
		 WHERE device_credentials.account_id = $1`, accountID, deviceDigest[:])
	if err != nil {
		return fmt.Errorf("accounts: link device: %w", err)
	}
	owner, err := s.ByDevice(ctx, deviceDigest)
	if err != nil {
		return err
	}
	if owner.ID != accountID {
		return ErrDeviceLinked
	}
	return nil
}

// Delete removes the account; every dependent row cascades.
func (s *Store) Delete(ctx context.Context, accountID string) error {
	tag, err := s.pool.Exec(ctx, `DELETE FROM accounts WHERE id = $1`, accountID)
	if err != nil {
		return fmt.Errorf("accounts: delete: %w", err)
	}
	if tag.RowsAffected() == 0 {
		return ErrNotFound
	}
	return nil
}

// CreateSession opens a new refresh-token family (a fresh login).
func (s *Store) CreateSession(ctx context.Context, accountID string, refreshDigest [32]byte, ttl time.Duration, userAgent string, ipHash []byte) (Session, error) {
	var session Session
	err := s.pool.QueryRow(ctx,
		`INSERT INTO sessions (account_id, family_id, refresh_token_hash, expires_at, user_agent, ip_hash)
		 VALUES ($1, gen_random_uuid(), $2, now() + $3::interval, $4, $5)
		 RETURNING id::text, account_id::text, family_id::text, issued_at, expires_at, (revoked_at IS NOT NULL), coalesce(user_agent, '')`,
		accountID, refreshDigest[:], ttl.String(), truncateUserAgent(userAgent), ipHash,
	).Scan(&session.ID, &session.AccountID, &session.FamilyID, &session.IssuedAt, &session.ExpiresAt, &session.Revoked, &session.UserAgent)
	if err != nil {
		return Session{}, fmt.Errorf("accounts: create session: %w", err)
	}
	return session, nil
}

// RotateSession consumes a refresh token and issues its successor. Presenting a
// token that was already rotated or revoked kills the whole family and returns
// ErrSessionReplayed, so a stolen token cannot outlive its detection.
func (s *Store) RotateSession(ctx context.Context, oldDigest, newDigest [32]byte, ttl time.Duration, userAgent string, ipHash []byte) (Session, []string, error) {
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return Session{}, nil, fmt.Errorf("accounts: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()

	var (
		sessionID string
		accountID string
		familyID  string
		revoked   bool
		expired   bool
		disabled  bool
	)
	err = tx.QueryRow(ctx,
		`SELECT s.id::text, s.account_id::text, s.family_id::text,
		        (s.revoked_at IS NOT NULL), (s.expires_at <= now()), (a.disabled_at IS NOT NULL)
		 FROM sessions s JOIN accounts a ON a.id = s.account_id
		 WHERE s.refresh_token_hash = $1 FOR UPDATE OF s`, oldDigest[:],
	).Scan(&sessionID, &accountID, &familyID, &revoked, &expired, &disabled)
	if errors.Is(err, pgx.ErrNoRows) {
		return Session{}, nil, ErrSessionNotFound
	}
	if err != nil {
		return Session{}, nil, fmt.Errorf("accounts: load session: %w", err)
	}
	if disabled {
		return Session{}, nil, ErrDisabled
	}
	if revoked {
		killed, revokeErr := revokeFamily(ctx, tx, familyID)
		if revokeErr != nil {
			return Session{}, nil, revokeErr
		}
		if err := tx.Commit(ctx); err != nil {
			return Session{}, nil, fmt.Errorf("accounts: commit: %w", err)
		}
		return Session{}, killed, ErrSessionReplayed
	}
	if expired {
		return Session{}, nil, ErrSessionNotFound
	}

	if _, err := tx.Exec(ctx, `UPDATE sessions SET revoked_at = now() WHERE id = $1`, sessionID); err != nil {
		return Session{}, nil, fmt.Errorf("accounts: retire session: %w", err)
	}

	var next Session
	err = tx.QueryRow(ctx,
		`INSERT INTO sessions (account_id, family_id, refresh_token_hash, expires_at, user_agent, ip_hash)
		 VALUES ($1, $2, $3, now() + $4::interval, $5, $6)
		 RETURNING id::text, account_id::text, family_id::text, issued_at, expires_at, (revoked_at IS NOT NULL), coalesce(user_agent, '')`,
		accountID, familyID, newDigest[:], ttl.String(), truncateUserAgent(userAgent), ipHash,
	).Scan(&next.ID, &next.AccountID, &next.FamilyID, &next.IssuedAt, &next.ExpiresAt, &next.Revoked, &next.UserAgent)
	if err != nil {
		return Session{}, nil, fmt.Errorf("accounts: rotate session: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return Session{}, nil, fmt.Errorf("accounts: commit: %w", err)
	}
	return next, []string{sessionID}, nil
}

type execer interface {
	Query(ctx context.Context, sql string, args ...any) (pgx.Rows, error)
}

func revokeFamily(ctx context.Context, db execer, familyID string) ([]string, error) {
	rows, err := db.Query(ctx,
		`UPDATE sessions SET revoked_at = now() WHERE family_id = $1 AND revoked_at IS NULL RETURNING id::text`, familyID)
	if err != nil {
		return nil, fmt.Errorf("accounts: revoke family: %w", err)
	}
	defer rows.Close()
	var ids []string
	for rows.Next() {
		var id string
		if err := rows.Scan(&id); err != nil {
			return nil, fmt.Errorf("accounts: revoke family: %w", err)
		}
		ids = append(ids, id)
	}
	return ids, rows.Err()
}

// RevokeSession signs out one session and reports whether it was live.
func (s *Store) RevokeSession(ctx context.Context, accountID, sessionID string) error {
	tag, err := s.pool.Exec(ctx,
		`UPDATE sessions SET revoked_at = now() WHERE id = $1 AND account_id = $2 AND revoked_at IS NULL`,
		sessionID, accountID)
	if err != nil {
		return fmt.Errorf("accounts: revoke session: %w", err)
	}
	if tag.RowsAffected() == 0 {
		return ErrSessionNotFound
	}
	return nil
}

// RevokeAllSessions signs out every device and returns the ids to add to the denylist.
func (s *Store) RevokeAllSessions(ctx context.Context, accountID string) ([]string, error) {
	rows, err := s.pool.Query(ctx,
		`UPDATE sessions SET revoked_at = now() WHERE account_id = $1 AND revoked_at IS NULL RETURNING id::text`, accountID)
	if err != nil {
		return nil, fmt.Errorf("accounts: revoke sessions: %w", err)
	}
	defer rows.Close()
	var ids []string
	for rows.Next() {
		var id string
		if err := rows.Scan(&id); err != nil {
			return nil, fmt.Errorf("accounts: revoke sessions: %w", err)
		}
		ids = append(ids, id)
	}
	return ids, rows.Err()
}

// ListSessions returns the account's live sessions, newest first.
func (s *Store) ListSessions(ctx context.Context, accountID string) ([]Session, error) {
	rows, err := s.pool.Query(ctx,
		`SELECT id::text, account_id::text, family_id::text, issued_at, expires_at, false, coalesce(user_agent, '')
		 FROM sessions WHERE account_id = $1 AND revoked_at IS NULL AND expires_at > now()
		 ORDER BY issued_at DESC LIMIT 100`, accountID)
	if err != nil {
		return nil, fmt.Errorf("accounts: list sessions: %w", err)
	}
	defer rows.Close()
	var sessions []Session
	for rows.Next() {
		var session Session
		if err := rows.Scan(&session.ID, &session.AccountID, &session.FamilyID,
			&session.IssuedAt, &session.ExpiresAt, &session.Revoked, &session.UserAgent); err != nil {
			return nil, fmt.Errorf("accounts: list sessions: %w", err)
		}
		sessions = append(sessions, session)
	}
	return sessions, rows.Err()
}

// PurgeExpiredSessions drops rows that can no longer authenticate anyone.
func (s *Store) PurgeExpiredSessions(ctx context.Context, retention time.Duration) (int64, error) {
	tag, err := s.pool.Exec(ctx,
		`DELETE FROM sessions WHERE expires_at < now() - $1::interval
		    OR (revoked_at IS NOT NULL AND revoked_at < now() - $1::interval)`, retention.String())
	if err != nil {
		return 0, fmt.Errorf("accounts: purge sessions: %w", err)
	}
	return tag.RowsAffected(), nil
}

func truncateUserAgent(userAgent string) string {
	const max = 256
	if len(userAgent) > max {
		return userAgent[:max]
	}
	return userAgent
}
