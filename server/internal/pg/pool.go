package pg

import (
	"context"
	"errors"
	"fmt"
	"os"
	"strconv"
	"time"

	"github.com/jackc/pgx/v5/pgxpool"
)

// Config is the Postgres half of the server environment.
type Config struct {
	DSN             string
	MaxConns        int32
	MinConns        int32
	ConnectTimeout  time.Duration
	MaxConnLifetime time.Duration
	MaxConnIdleTime time.Duration
}

var ErrNoDSN = errors.New("pg: FG_POSTGRES_DSN is not set")

// ConfigFromEnv reads FG_POSTGRES_* and fails closed on anything malformed.
func ConfigFromEnv() (Config, error) {
	cfg := Config{
		DSN:             os.Getenv("FG_POSTGRES_DSN"),
		MaxConns:        16,
		MinConns:        2,
		ConnectTimeout:  10 * time.Second,
		MaxConnLifetime: time.Hour,
		MaxConnIdleTime: 15 * time.Minute,
	}
	if cfg.DSN == "" {
		return Config{}, ErrNoDSN
	}
	if raw := os.Getenv("FG_POSTGRES_MAX_CONNS"); raw != "" {
		n, err := strconv.Atoi(raw)
		if err != nil || n < 1 || n > 512 {
			return Config{}, fmt.Errorf("pg: FG_POSTGRES_MAX_CONNS must be 1-512, got %q", raw)
		}
		cfg.MaxConns = int32(n)
	}
	if cfg.MinConns > cfg.MaxConns {
		cfg.MinConns = cfg.MaxConns
	}
	if raw := os.Getenv("FG_POSTGRES_CONNECT_TIMEOUT"); raw != "" {
		d, err := time.ParseDuration(raw)
		if err != nil || d <= 0 || d > time.Minute {
			return Config{}, fmt.Errorf("pg: FG_POSTGRES_CONNECT_TIMEOUT must be a duration in (0, 1m], got %q", raw)
		}
		cfg.ConnectTimeout = d
	}
	return cfg, nil
}

// Connect opens the pool and proves the database is actually reachable.
func Connect(ctx context.Context, cfg Config) (*pgxpool.Pool, error) {
	poolCfg, err := pgxpool.ParseConfig(cfg.DSN)
	if err != nil {
		return nil, fmt.Errorf("pg: parse dsn: %w", err)
	}
	poolCfg.MaxConns = cfg.MaxConns
	poolCfg.MinConns = cfg.MinConns
	poolCfg.MaxConnLifetime = cfg.MaxConnLifetime
	poolCfg.MaxConnIdleTime = cfg.MaxConnIdleTime
	poolCfg.ConnConfig.ConnectTimeout = cfg.ConnectTimeout

	pool, err := pgxpool.NewWithConfig(ctx, poolCfg)
	if err != nil {
		return nil, fmt.Errorf("pg: open pool: %w", err)
	}

	pingCtx, cancel := context.WithTimeout(ctx, cfg.ConnectTimeout)
	defer cancel()
	if err := pool.Ping(pingCtx); err != nil {
		pool.Close()
		return nil, fmt.Errorf("pg: ping: %w", err)
	}
	return pool, nil
}
