// Package runs is the Postgres record of issued and settled gameplay runs.
// The in-flight simulation state lives in Redis; this is the durable ledger.
package runs

import (
	"context"
	"errors"
	"fmt"
	"time"

	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgconn"
	"github.com/jackc/pgx/v5/pgxpool"

	"fg-api/internal/economy"
)

var (
	ErrNotFound  = errors.New("runs: run not found")
	ErrRunOpen   = errors.New("runs: account already has an open run in this mode")
	ErrNotOpen   = errors.New("runs: run is already settled")
	ErrForbidden = errors.New("runs: run belongs to another account")
)

// Run mirrors a row of the runs table. The seed is deliberately absent: it is
// re-derived from the server secret and the run id, never stored.
type Run struct {
	ID               string
	AccountID        string
	Mode             string
	Level            int
	State            string
	RejectReason     string
	TickRate         int
	SegmentTicks     int
	MaxTicks         int
	MaxSegments      int
	SegmentsAccepted int
	LevelConfigHash  []byte
	IssuedAt         time.Time
	ExpiresAt        time.Time
}

func (run Run) Open() bool { return run.State == "issued" || run.State == "active" }

type Store struct {
	pool *pgxpool.Pool
}

func NewStore(pool *pgxpool.Pool) *Store { return &Store{pool: pool} }

const runColumns = `id::text, account_id::text, mode, level, state, coalesce(reject_reason, ''),
	tick_rate, segment_ticks, max_ticks, max_segments, segments_accepted, level_config_hash, issued_at, expires_at`

func scanRun(row pgx.Row) (Run, error) {
	var run Run
	err := row.Scan(&run.ID, &run.AccountID, &run.Mode, &run.Level, &run.State, &run.RejectReason,
		&run.TickRate, &run.SegmentTicks, &run.MaxTicks, &run.MaxSegments, &run.SegmentsAccepted,
		&run.LevelConfigHash, &run.IssuedAt, &run.ExpiresAt)
	if errors.Is(err, pgx.ErrNoRows) {
		return Run{}, ErrNotFound
	}
	if err != nil {
		return Run{}, fmt.Errorf("runs: scan run: %w", err)
	}
	return run, nil
}

func isUniqueViolation(err error) bool {
	var pgErr *pgconn.PgError
	return errors.As(err, &pgErr) && pgErr.Code == "23505"
}

// Issue records a new run. The partial unique index keeps one open run per
// account per mode, so a client cannot farm several challenges at once.
func (s *Store) Issue(ctx context.Context, run Run, levelConfigHash []byte) (Run, error) {
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return Run{}, fmt.Errorf("runs: begin issue: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	if _, err := tx.Exec(ctx, `
		UPDATE runs SET state = 'expired', settled_at = now()
		WHERE account_id = $1 AND mode = $2 AND state IN ('issued', 'active') AND expires_at <= now()`,
		run.AccountID, run.Mode); err != nil {
		return Run{}, fmt.Errorf("runs: expire before issue: %w", err)
	}
	issued, err := scanRun(tx.QueryRow(ctx, `
		INSERT INTO runs (id, account_id, mode, level, state, tick_rate, segment_ticks,
			max_ticks, max_segments, level_config_hash, expires_at)
		VALUES ($1, $2, $3, $4, 'issued', $5, $6, $7, $8, $9, $10)
		RETURNING `+runColumns,
		run.ID, run.AccountID, run.Mode, run.Level, run.TickRate, run.SegmentTicks,
		run.MaxTicks, run.MaxSegments, levelConfigHash, run.ExpiresAt))
	if isUniqueViolation(err) {
		return Run{}, ErrRunOpen
	}
	if err != nil {
		return Run{}, err
	}
	if _, err := tx.Exec(ctx, `INSERT INTO audit_log (account_id, event, detail)
		VALUES ($1, 'run_issued', jsonb_build_object('run_id', $2::text, 'mode', $3::text, 'level', $4::integer))`,
		issued.AccountID, issued.ID, issued.Mode, issued.Level); err != nil {
		return Run{}, fmt.Errorf("runs: audit issue: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return Run{}, fmt.Errorf("runs: commit issue: %w", err)
	}
	return issued, nil
}

func (s *Store) ByID(ctx context.Context, runID string) (Run, error) {
	return scanRun(s.pool.QueryRow(ctx, `SELECT `+runColumns+` FROM runs WHERE id = $1`, runID))
}

// OpenForAccount returns the account's live run in a mode, if it has one.
func (s *Store) OpenForAccount(ctx context.Context, accountID, mode string) (Run, error) {
	return scanRun(s.pool.QueryRow(ctx, `SELECT `+runColumns+`
		FROM runs WHERE account_id = $1 AND mode = $2 AND state IN ('issued', 'active') AND expires_at > now()`,
		accountID, mode))
}

// RecordSegment counts one accepted segment and moves the run to active.
func (s *Store) RecordSegment(ctx context.Context, runID string, segmentsAccepted int) error {
	tag, err := s.pool.Exec(ctx, `
		UPDATE runs SET state = 'active', segments_accepted = $2
		WHERE id = $1 AND state IN ('issued', 'active')`, runID, segmentsAccepted)
	if err != nil {
		return fmt.Errorf("runs: record segment: %w", err)
	}
	if tag.RowsAffected() == 0 {
		return ErrNotOpen
	}
	return nil
}

// Reward is what a settled run grants, computed only from the server's replay.
type Reward struct {
	Cleared  bool
	Level    int
	Score    int
	Bananas  int
	Diamonds int
	// BananaCoefSum is the run's summed per-pickup tier coefficient. The payout
	// multiplies this by the account's banana value, matching the client.
	BananaCoefSum float64
}

// Settle closes a run and, when it cleared, applies its reward in the same
// transaction so a crash cannot pay out twice or lose the payout.
func (s *Store) Settle(ctx context.Context, runID, state, reason string, reward Reward) error {
	if state == "issued" || state == "active" {
		return fmt.Errorf("runs: %q is not a settled state", state)
	}
	if state != "rejected" {
		reason = ""
	}

	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return fmt.Errorf("runs: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()

	var accountID string
	err = tx.QueryRow(ctx, `
		UPDATE runs SET state = $2, reject_reason = nullif($3, ''), settled_at = now()
		WHERE id = $1 AND state IN ('issued', 'active')
		RETURNING account_id::text`, runID, state, reason).Scan(&accountID)
	if errors.Is(err, pgx.ErrNoRows) {
		return ErrNotOpen
	}
	if err != nil {
		return fmt.Errorf("runs: settle: %w", err)
	}

	if state == "validated" || state == "abandoned" {
		if reward.Cleared {
			if _, err = tx.Exec(ctx, `UPDATE progress SET cleared_level = greatest(cleared_level, $2), updated_at = now() WHERE account_id = $1`, accountID, reward.Level); err != nil {
				return fmt.Errorf("runs: apply level reward: %w", err)
			}
		}
		// Bananas pay out at the account's banana value so a settled run keeps what
		// the client showed the player, tier coefficients included.
		if reward.BananaCoefSum > 0 {
			if _, err = economy.CreditBananaPickupsWithin(ctx, tx, accountID, reward.BananaCoefSum); err != nil {
				return fmt.Errorf("runs: apply banana reward: %w", err)
			}
		}
		if reward.Diamonds > 0 {
			if _, err = economy.CreditWithin(ctx, tx, accountID, "diamond", economy.Value{Base: float64(reward.Diamonds)}); err != nil {
				return fmt.Errorf("runs: apply diamond reward: %w", err)
			}
		}
	}
	if _, err = tx.Exec(ctx, `INSERT INTO audit_log (account_id, event, detail)
		VALUES ($1, 'run_settled', jsonb_build_object('run_id', $2::text, 'state', $3::text, 'reason', nullif($4::text, '')))`,
		accountID, runID, state, reason); err != nil {
		return fmt.Errorf("runs: audit settlement: %w", err)
	}

	if err := tx.Commit(ctx); err != nil {
		return fmt.Errorf("runs: commit: %w", err)
	}
	return nil
}

// ExpireStale settles runs whose deadline passed without a final segment.
func (s *Store) ExpireStale(ctx context.Context, now time.Time) (int64, error) {
	tag, err := s.pool.Exec(ctx, `
		UPDATE runs SET state = 'expired', settled_at = now()
		WHERE state IN ('issued', 'active') AND expires_at < $1`, now)
	if err != nil {
		return 0, fmt.Errorf("runs: expire stale: %w", err)
	}
	return tag.RowsAffected(), nil
}
