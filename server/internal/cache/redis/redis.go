// Package rediscache holds in-flight state only: sessions and live run validation.
// Nothing here is durable; losing Redis must never lose an account or its progress.
package rediscache

import (
	"context"
	"errors"
	"fmt"
	"os"
	"strconv"
	"time"

	"github.com/redis/go-redis/v9"
)

type Config struct {
	Addr         string
	Password     string
	DB           int
	PoolSize     int
	DialTimeout  time.Duration
	ReadTimeout  time.Duration
	WriteTimeout time.Duration
}

var ErrNoAddr = errors.New("rediscache: FG_REDIS_ADDR is not set")

func ConfigFromEnv() (Config, error) {
	cfg := Config{
		Addr:         os.Getenv("FG_REDIS_ADDR"),
		Password:     os.Getenv("FG_REDIS_PASSWORD"),
		PoolSize:     32,
		DialTimeout:  5 * time.Second,
		ReadTimeout:  2 * time.Second,
		WriteTimeout: 2 * time.Second,
	}
	if cfg.Addr == "" {
		return Config{}, ErrNoAddr
	}
	if raw := os.Getenv("FG_REDIS_DB"); raw != "" {
		n, err := strconv.Atoi(raw)
		if err != nil || n < 0 || n > 15 {
			return Config{}, fmt.Errorf("rediscache: FG_REDIS_DB must be 0-15, got %q", raw)
		}
		cfg.DB = n
	}
	if raw := os.Getenv("FG_REDIS_POOL_SIZE"); raw != "" {
		n, err := strconv.Atoi(raw)
		if err != nil || n < 1 || n > 1024 {
			return Config{}, fmt.Errorf("rediscache: FG_REDIS_POOL_SIZE must be 1-1024, got %q", raw)
		}
		cfg.PoolSize = n
	}
	return cfg, nil
}

type Cache struct {
	client redis.UniversalClient
}

// Connect dials Redis and proves it answers before the caller binds a listener.
func Connect(ctx context.Context, cfg Config) (*Cache, error) {
	client := redis.NewClient(&redis.Options{
		Addr:         cfg.Addr,
		Password:     cfg.Password,
		DB:           cfg.DB,
		PoolSize:     cfg.PoolSize,
		DialTimeout:  cfg.DialTimeout,
		ReadTimeout:  cfg.ReadTimeout,
		WriteTimeout: cfg.WriteTimeout,
	})
	pingCtx, cancel := context.WithTimeout(ctx, cfg.DialTimeout)
	defer cancel()
	if err := client.Ping(pingCtx).Err(); err != nil {
		_ = client.Close()
		return nil, fmt.Errorf("rediscache: ping: %w", err)
	}
	return &Cache{client: client}, nil
}

// New wraps an existing client, for tests and for callers that own the dialing.
func New(client redis.UniversalClient) *Cache { return &Cache{client: client} }

func (c *Cache) Close() error { return c.client.Close() }

func (c *Cache) Ping(ctx context.Context) error { return c.client.Ping(ctx).Err() }

const keyPrefix = "fg:"

func runStateKey(runID string) string { return keyPrefix + "run:" + runID + ":state" }

func segmentReceiptKey(runID string, index int) string {
	return keyPrefix + "run:" + runID + ":seg:" + strconv.Itoa(index)
}

func revokedSessionKey(sessionID string) string {
	return keyPrefix + "session:" + sessionID + ":revoked"
}

// RevokeSession denylists a session id until its access tokens would have expired anyway.
func (c *Cache) RevokeSession(ctx context.Context, sessionID string, ttl time.Duration) error {
	if sessionID == "" {
		return errors.New("rediscache: empty session id")
	}
	if ttl <= 0 {
		return nil
	}
	if err := c.client.Set(ctx, revokedSessionKey(sessionID), "1", ttl).Err(); err != nil {
		return fmt.Errorf("rediscache: revoke session: %w", err)
	}
	return nil
}

func (c *Cache) SessionRevoked(ctx context.Context, sessionID string) (bool, error) {
	n, err := c.client.Exists(ctx, revokedSessionKey(sessionID)).Result()
	if err != nil {
		return false, fmt.Errorf("rediscache: session lookup: %w", err)
	}
	return n > 0, nil
}
