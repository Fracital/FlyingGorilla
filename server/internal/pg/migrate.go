package pg

import (
	"context"
	"crypto/sha256"
	"errors"
	"fmt"
	"io/fs"
	"regexp"
	"sort"
	"strconv"

	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"
)

// Shared constant so every replica contends for the same migration lock.
const migrationLockID int64 = 0x46474D47 // "FGMG"

var migrationNamePattern = regexp.MustCompile(`^([0-9]{4})_([a-z0-9_]+)\.sql$`)

type migration struct {
	version  int
	name     string
	sql      string
	checksum []byte
}

// Migrate applies every pending migration inside one advisory-locked session.
// It is fail-closed: any checksum drift or gap aborts before the listener binds.
func Migrate(ctx context.Context, pool *pgxpool.Pool, files fs.FS) (applied int, err error) {
	pending, err := loadMigrations(files)
	if err != nil {
		return 0, err
	}
	if len(pending) == 0 {
		return 0, errors.New("pg: no migrations found")
	}

	conn, err := pool.Acquire(ctx)
	if err != nil {
		return 0, fmt.Errorf("pg: acquire migration conn: %w", err)
	}
	defer conn.Release()

	if _, err := conn.Exec(ctx, "SELECT pg_advisory_lock($1)", migrationLockID); err != nil {
		return 0, fmt.Errorf("pg: acquire migration lock: %w", err)
	}
	defer func() {
		if _, unlockErr := conn.Exec(context.WithoutCancel(ctx), "SELECT pg_advisory_unlock($1)", migrationLockID); unlockErr != nil && err == nil {
			err = fmt.Errorf("pg: release migration lock: %w", unlockErr)
		}
	}()

	if _, err := conn.Exec(ctx, `CREATE TABLE IF NOT EXISTS schema_migrations (
		version    integer PRIMARY KEY,
		name       text NOT NULL,
		checksum   bytea NOT NULL,
		applied_at timestamptz NOT NULL DEFAULT now()
	)`); err != nil {
		return 0, fmt.Errorf("pg: create schema_migrations: %w", err)
	}

	rows, err := conn.Query(ctx, "SELECT version, name, checksum FROM schema_migrations")
	if err != nil {
		return 0, fmt.Errorf("pg: read schema_migrations: %w", err)
	}
	type record struct {
		name     string
		checksum []byte
	}
	done := map[int]record{}
	for rows.Next() {
		var version int
		var r record
		if err := rows.Scan(&version, &r.name, &r.checksum); err != nil {
			rows.Close()
			return 0, fmt.Errorf("pg: scan schema_migrations: %w", err)
		}
		done[version] = r
	}
	rows.Close()
	if err := rows.Err(); err != nil {
		return 0, fmt.Errorf("pg: read schema_migrations: %w", err)
	}

	for _, m := range pending {
		if prev, ok := done[m.version]; ok {
			if prev.name != m.name {
				return applied, fmt.Errorf("pg: migration %04d renamed from %q to %q", m.version, prev.name, m.name)
			}
			if string(prev.checksum) != string(m.checksum) {
				return applied, fmt.Errorf("pg: migration %04d_%s was modified after being applied", m.version, m.name)
			}
			continue
		}
		if err := applyOne(ctx, conn, m); err != nil {
			return applied, err
		}
		applied++
	}

	if len(done) > len(pending) {
		return applied, fmt.Errorf("pg: database has %d migrations but the binary only ships %d", len(done), len(pending))
	}
	return applied, nil
}

func applyOne(ctx context.Context, conn interface {
	Begin(context.Context) (pgx.Tx, error)
}, m migration) error {
	tx, err := conn.Begin(ctx)
	if err != nil {
		return fmt.Errorf("pg: begin migration %04d: %w", m.version, err)
	}
	defer tx.Rollback(context.WithoutCancel(ctx))

	if _, err := tx.Exec(ctx, m.sql); err != nil {
		return fmt.Errorf("pg: apply migration %04d_%s: %w", m.version, m.name, err)
	}
	if _, err := tx.Exec(ctx,
		"INSERT INTO schema_migrations (version, name, checksum) VALUES ($1, $2, $3)",
		m.version, m.name, m.checksum,
	); err != nil {
		return fmt.Errorf("pg: record migration %04d_%s: %w", m.version, m.name, err)
	}
	if err := tx.Commit(ctx); err != nil {
		return fmt.Errorf("pg: commit migration %04d_%s: %w", m.version, m.name, err)
	}
	return nil
}

func loadMigrations(files fs.FS) ([]migration, error) {
	entries, err := fs.ReadDir(files, ".")
	if err != nil {
		return nil, fmt.Errorf("pg: read migrations: %w", err)
	}
	var out []migration
	seen := map[int]string{}
	for _, entry := range entries {
		if entry.IsDir() {
			continue
		}
		match := migrationNamePattern.FindStringSubmatch(entry.Name())
		if match == nil {
			if len(entry.Name()) > 4 && entry.Name()[len(entry.Name())-4:] == ".sql" {
				return nil, fmt.Errorf("pg: migration %q must be named NNNN_lower_snake.sql", entry.Name())
			}
			continue
		}
		version, err := strconv.Atoi(match[1])
		if err != nil {
			return nil, fmt.Errorf("pg: migration %q has an unparsable version", entry.Name())
		}
		if other, dup := seen[version]; dup {
			return nil, fmt.Errorf("pg: migrations %q and %q share version %04d", other, entry.Name(), version)
		}
		seen[version] = entry.Name()

		body, err := fs.ReadFile(files, entry.Name())
		if err != nil {
			return nil, fmt.Errorf("pg: read migration %q: %w", entry.Name(), err)
		}
		sum := sha256.Sum256(body)
		out = append(out, migration{
			version:  version,
			name:     match[2],
			sql:      string(body),
			checksum: sum[:],
		})
	}
	sort.Slice(out, func(i, j int) bool { return out[i].version < out[j].version })
	for i, m := range out {
		if m.version != i+1 {
			return nil, fmt.Errorf("pg: migration versions must be contiguous from 0001, found %04d at position %d", m.version, i+1)
		}
	}
	return out, nil
}
