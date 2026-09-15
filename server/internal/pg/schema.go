package pg

import (
	"bytes"
	"context"
	"crypto/sha256"
	"errors"
	"fmt"
	"io/fs"
	"regexp"
	"sort"
	"strings"

	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"
)

const schemaLockID int64 = 0x46475343 // "FGSC"

var schemaNamePattern = regexp.MustCompile(`^[0-9]{2}_[a-z0-9_]+\.sql$`)

type schemaScript struct {
	name string
	sql  string
}

// EnsureSchema installs the canonical schema into an empty database. Existing
// databases must carry the exact schema fingerprint shipped by this binary;
// schema changes during pre-release development require recreating the database.
func EnsureSchema(ctx context.Context, pool *pgxpool.Pool, files fs.FS) (created bool, err error) {
	scripts, checksum, err := loadSchema(files)
	if err != nil {
		return false, err
	}

	conn, err := pool.Acquire(ctx)
	if err != nil {
		return false, fmt.Errorf("pg: acquire schema connection: %w", err)
	}
	defer conn.Release()

	if _, err := conn.Exec(ctx, "SELECT pg_advisory_lock($1)", schemaLockID); err != nil {
		return false, fmt.Errorf("pg: acquire schema lock: %w", err)
	}
	defer func() {
		if _, unlockErr := conn.Exec(context.WithoutCancel(ctx), "SELECT pg_advisory_unlock($1)", schemaLockID); unlockErr != nil && err == nil {
			err = fmt.Errorf("pg: release schema lock: %w", unlockErr)
		}
	}()

	var hasIdentity bool
	if err := conn.QueryRow(ctx,
		"SELECT to_regclass(current_schema() || '.schema_identity') IS NOT NULL",
	).Scan(&hasIdentity); err != nil {
		return false, fmt.Errorf("pg: inspect schema identity: %w", err)
	}
	if hasIdentity {
		var stored []byte
		if err := conn.QueryRow(ctx, "SELECT checksum FROM schema_identity WHERE singleton").Scan(&stored); err != nil {
			return false, fmt.Errorf("pg: read schema identity: %w", err)
		}
		if bytes.Equal(stored, checksum) {
			return false, nil
		}
		// The canonical files changed. Bring the live database up to date in place
		// with idempotent DDL, then re-stamp the fingerprint.
		migrateTx, err := conn.Begin(ctx)
		if err != nil {
			return false, fmt.Errorf("pg: begin schema migration: %w", err)
		}
		defer migrateTx.Rollback(context.WithoutCancel(ctx))
		if err := applyMigrations(ctx, migrateTx); err != nil {
			return false, err
		}
		if _, err := migrateTx.Exec(ctx,
			"UPDATE schema_identity SET checksum = $1 WHERE singleton", checksum); err != nil {
			return false, fmt.Errorf("pg: re-stamp schema identity: %w", err)
		}
		if err := migrateTx.Commit(ctx); err != nil {
			return false, fmt.Errorf("pg: commit schema migration: %w", err)
		}
		return false, nil
	}

	var tableCount int
	if err := conn.QueryRow(ctx, `
		SELECT count(*)
		FROM pg_class c
		JOIN pg_namespace n ON n.oid = c.relnamespace
		WHERE n.nspname = current_schema() AND c.relkind IN ('r', 'p')
	`).Scan(&tableCount); err != nil {
		return false, fmt.Errorf("pg: inspect existing tables: %w", err)
	}
	if tableCount != 0 {
		return false, errors.New("pg: database is not empty and has no canonical schema identity; recreate the database")
	}

	tx, err := conn.Begin(ctx)
	if err != nil {
		return false, fmt.Errorf("pg: begin schema creation: %w", err)
	}
	defer tx.Rollback(context.WithoutCancel(ctx))
	for _, script := range scripts {
		if _, err := tx.Exec(ctx, script.sql); err != nil {
			return false, fmt.Errorf("pg: apply schema module %s: %w", script.name, err)
		}
	}
	// Data-shaping migrations also run on a fresh database so it matches a migrated one.
	if err := applyMigrations(ctx, tx); err != nil {
		return false, err
	}
	if _, err := tx.Exec(ctx, `
		CREATE TABLE schema_identity (
			singleton boolean PRIMARY KEY DEFAULT true CHECK (singleton),
			checksum bytea NOT NULL CHECK (octet_length(checksum) = 32),
			created_at timestamptz NOT NULL DEFAULT now()
		)
	`); err != nil {
		return false, fmt.Errorf("pg: create schema identity: %w", err)
	}
	if _, err := tx.Exec(ctx, "INSERT INTO schema_identity (checksum) VALUES ($1)", checksum); err != nil {
		return false, fmt.Errorf("pg: record schema identity: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return false, fmt.Errorf("pg: commit schema creation: %w", err)
	}
	return true, nil
}

func loadSchema(files fs.FS) ([]schemaScript, []byte, error) {
	entries, err := fs.ReadDir(files, ".")
	if err != nil {
		return nil, nil, fmt.Errorf("pg: read schema: %w", err)
	}
	sort.Slice(entries, func(i, j int) bool { return entries[i].Name() < entries[j].Name() })
	hash := sha256.New()
	var scripts []schemaScript
	for _, entry := range entries {
		if entry.IsDir() || !strings.HasSuffix(entry.Name(), ".sql") {
			continue
		}
		if !schemaNamePattern.MatchString(entry.Name()) {
			return nil, nil, fmt.Errorf("pg: schema module %q must be named NN_lower_snake.sql", entry.Name())
		}
		body, err := fs.ReadFile(files, entry.Name())
		if err != nil {
			return nil, nil, fmt.Errorf("pg: read schema module %q: %w", entry.Name(), err)
		}
		if strings.TrimSpace(string(body)) == "" {
			return nil, nil, fmt.Errorf("pg: schema module %q is empty", entry.Name())
		}
		hash.Write([]byte(entry.Name()))
		hash.Write([]byte{0})
		hash.Write(body)
		hash.Write([]byte{0})
		scripts = append(scripts, schemaScript{name: entry.Name(), sql: string(body)})
	}
	if len(scripts) == 0 {
		return nil, nil, errors.New("pg: no schema modules found")
	}
	return scripts, hash.Sum(nil), nil
}

var _ interface {
	Begin(context.Context) (pgx.Tx, error)
} = (*pgxpool.Conn)(nil)
