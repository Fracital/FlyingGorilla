// Package loot is the Postgres-backed store for chest loot tables. Draws read
// the active revision, so a new table can be installed without a restart.
package loot

import (
	"context"
	"errors"
	"fmt"

	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"
)

var (
	// ErrNoActiveRevision means chests stay owned but unopenable: opening is
	// fail-closed rather than falling back to an invented table.
	ErrNoActiveRevision = errors.New("loot: no active revision")
	ErrUnknownContainer = errors.New("loot: no table for this container")
)

// Reward is one weighted outcome in a container's table.
type Reward struct {
	ItemID   string
	Quantity int
	Weight   int64
}

// Table is a container's full outcome set plus the key it requires, if any.
type Table struct {
	ContainerID string
	KeyID       string
	Rewards     []Reward
	TotalWeight int64
}

// SelectReward maps a draw in [0, TotalWeight) onto a reward.
func (table Table) SelectReward(position int64) (Reward, error) {
	if position < 0 || position >= table.TotalWeight {
		return Reward{}, errors.New("loot: draw out of range")
	}
	for _, reward := range table.Rewards {
		if position < reward.Weight {
			return reward, nil
		}
		position -= reward.Weight
	}
	return Reward{}, errors.New("loot: invalid distribution")
}

// Config is an immutable snapshot of one revision.
type Config struct {
	Source   string
	Revision string
	Tables   map[string]Table
}

// Table returns the container's table, or ErrUnknownContainer.
func (config *Config) Table(containerID string) (Table, error) {
	table, exists := config.Tables[containerID]
	if !exists {
		return Table{}, ErrUnknownContainer
	}
	return table, nil
}

type Store struct {
	pool *pgxpool.Pool
}

func NewStore(pool *pgxpool.Pool) *Store { return &Store{pool: pool} }

// Active loads the revision currently serving draws.
func (s *Store) Active(ctx context.Context) (*Config, error) {
	var revision, source string
	err := s.pool.QueryRow(ctx,
		`SELECT r.revision, r.source FROM loot_active a JOIN loot_revisions r ON r.revision = a.revision`).
		Scan(&revision, &source)
	if errors.Is(err, pgx.ErrNoRows) {
		return nil, ErrNoActiveRevision
	}
	if err != nil {
		return nil, fmt.Errorf("loot: read active revision: %w", err)
	}
	return s.byRevision(ctx, revision, source)
}

func (s *Store) byRevision(ctx context.Context, revision, source string) (*Config, error) {
	rows, err := s.pool.Query(ctx,
		`SELECT t.container_id, t.key_id, w.item_id, w.quantity, w.weight
		FROM loot_tables t
		JOIN loot_rewards w ON w.revision = t.revision AND w.container_id = t.container_id
		WHERE t.revision = $1
		ORDER BY t.container_id, w.item_id`, revision)
	if err != nil {
		return nil, fmt.Errorf("loot: read tables: %w", err)
	}
	defer rows.Close()

	config := &Config{Source: source, Revision: revision, Tables: make(map[string]Table)}
	for rows.Next() {
		var containerID, keyID string
		var reward Reward
		if err := rows.Scan(&containerID, &keyID, &reward.ItemID, &reward.Quantity, &reward.Weight); err != nil {
			return nil, fmt.Errorf("loot: scan reward: %w", err)
		}
		table := config.Tables[containerID]
		table.ContainerID, table.KeyID = containerID, keyID
		table.Rewards = append(table.Rewards, reward)
		table.TotalWeight += reward.Weight
		config.Tables[containerID] = table
	}
	if err := rows.Err(); err != nil {
		return nil, fmt.Errorf("loot: read tables: %w", err)
	}
	if len(config.Tables) == 0 {
		return nil, ErrNoActiveRevision
	}
	// The schema enforces per-row shape; this catches a revision whose rows are
	// individually legal but collectively unusable.
	for _, table := range config.Tables {
		if table.TotalWeight < 1 || table.KeyID == table.ContainerID {
			return nil, fmt.Errorf("loot: revision %q has an invalid table for %q", revision, table.ContainerID)
		}
	}
	return config, nil
}

// Install writes a revision and its tables, then points the active pointer at
// it. Installing is all-or-nothing so a partial table can never serve a draw.
func (s *Store) Install(ctx context.Context, config *Config, activate bool) error {
	if config == nil || len(config.Tables) == 0 {
		return errors.New("loot: refusing to install an empty revision")
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return fmt.Errorf("loot: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()

	if _, err := tx.Exec(ctx,
		`INSERT INTO loot_revisions (revision, source) VALUES ($1, $2)
		ON CONFLICT (revision) DO UPDATE SET source = EXCLUDED.source`,
		config.Revision, config.Source); err != nil {
		return fmt.Errorf("loot: upsert revision: %w", err)
	}
	// Replacing the rows keeps a reinstall of the same revision idempotent.
	if _, err := tx.Exec(ctx, `DELETE FROM loot_tables WHERE revision = $1`, config.Revision); err != nil {
		return fmt.Errorf("loot: clear tables: %w", err)
	}
	for _, table := range config.Tables {
		if _, err := tx.Exec(ctx,
			`INSERT INTO loot_tables (revision, container_id, key_id) VALUES ($1, $2, $3)`,
			config.Revision, table.ContainerID, table.KeyID); err != nil {
			return fmt.Errorf("loot: insert table %q: %w", table.ContainerID, err)
		}
		for _, reward := range table.Rewards {
			if _, err := tx.Exec(ctx,
				`INSERT INTO loot_rewards (revision, container_id, item_id, quantity, weight)
				VALUES ($1, $2, $3, $4, $5)`,
				config.Revision, table.ContainerID, reward.ItemID, reward.Quantity, reward.Weight); err != nil {
				return fmt.Errorf("loot: insert reward %q: %w", reward.ItemID, err)
			}
		}
	}
	if activate {
		if _, err := tx.Exec(ctx,
			`INSERT INTO loot_active (pin, revision) VALUES (true, $1)
			ON CONFLICT (pin) DO UPDATE SET revision = EXCLUDED.revision, activated_at = now()`,
			config.Revision); err != nil {
			return fmt.Errorf("loot: activate revision: %w", err)
		}
	}
	if err := tx.Commit(ctx); err != nil {
		return fmt.Errorf("loot: commit: %w", err)
	}
	return nil
}
