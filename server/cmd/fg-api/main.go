package main

import (
	"context"
	"errors"
	"fmt"
	"log"
	"net"
	"net/http"
	"net/netip"
	"os"
	"os/signal"
	"strconv"
	"syscall"
	"time"

	"fg-api/internal/accounts"
	"fg-api/internal/api"
	"fg-api/internal/auth"
	rediscache "fg-api/internal/cache/redis"
	"fg-api/internal/economy"
	"fg-api/internal/gorillaeye"
	"fg-api/internal/inventory"
	lootstore "fg-api/internal/loot"
	"fg-api/internal/passkeys"
	"fg-api/internal/pg"
	"fg-api/internal/runs"
	"fg-api/internal/sim"
	"fg-api/internal/skins"
	"fg-api/internal/slot"
	"fg-api/schema"
)

func env(name, fallback string) string {
	if value := os.Getenv(name); value != "" {
		return value
	}
	return fallback
}
func duration(name, fallback string) (time.Duration, error) {
	value, err := time.ParseDuration(env(name, fallback))
	if err != nil {
		return 0, fmt.Errorf("invalid %s", name)
	}
	return value, nil
}
func integer(name string, fallback, maximum int) (int, error) {
	value, err := strconv.Atoi(env(name, strconv.Itoa(fallback)))
	if err != nil || value < 1 || value > maximum {
		return 0, fmt.Errorf("invalid %s", name)
	}
	return value, nil
}

// Absent config means run validation stays off; unusable config is fatal.
func loadSimConfig() (*sim.Config, error) {
	path := os.Getenv("FG_SIM_CONFIG")
	if path == "" {
		return nil, nil
	}
	file, err := os.Open(path)
	if err != nil {
		return nil, errors.New("cannot open FG_SIM_CONFIG")
	}
	defer file.Close()
	config, err := sim.LoadConfig(file)
	if err != nil {
		return nil, errors.New("invalid FG_SIM_CONFIG")
	}
	return &config, nil
}

func run() error {
	timeout, err := duration("FG_REQUEST_TIMEOUT", "5s")
	if err != nil || timeout <= 0 || timeout > 30*time.Second {
		return errors.New("invalid FG_REQUEST_TIMEOUT")
	}
	rate, err := integer("FG_RATE_PER_MINUTE", 120, 100000)
	if err != nil {
		return err
	}
	capacity, err := integer("FG_RATE_CAPACITY", 4096, 100000)
	if err != nil {
		return err
	}
	var trusted netip.Prefix
	if value := os.Getenv("FG_TRUSTED_PROXY"); value != "" {
		trusted, err = netip.ParsePrefix(value)
		if err != nil {
			return errors.New("invalid FG_TRUSTED_PROXY")
		}
	}
	var loot *api.LootConfig
	if path := os.Getenv("FG_LOOT_CONFIG"); path != "" {
		file, err := os.Open(path)
		if err != nil {
			return errors.New("cannot open FG_LOOT_CONFIG")
		}
		loot, err = api.LoadLootConfig(file)
		closeErr := file.Close()
		if err != nil || closeErr != nil {
			return errors.New("invalid FG_LOOT_CONFIG")
		}
	}
	// Every credential and config check runs before anything is opened or bound.
	tokenConfig, err := auth.TokenConfigFromEnv()
	if err != nil {
		return errors.New("invalid FG_TOKEN_SECRET")
	}
	argon2Params, err := auth.Argon2ParamsFromEnv()
	if err != nil {
		return err
	}
	passkeyConfig, err := passkeys.ConfigFromEnv()
	if err != nil {
		return err
	}
	pgConfig, err := pg.ConfigFromEnv()
	if err != nil {
		return err
	}
	redisConfig, err := rediscache.ConfigFromEnv()
	if err != nil {
		return err
	}
	simConfig, err := loadSimConfig()
	if err != nil {
		return err
	}
	// GorillaEye is not optional: without a sim config the server cannot validate anything.
	if simConfig == nil {
		return errors.New("FG_SIM_CONFIG is required")
	}
	runSecret := []byte(os.Getenv("FG_RUN_SECRET"))
	if len(runSecret) < 32 {
		return errors.New("FG_RUN_SECRET must be at least 32 bytes")
	}

	boot, cancelBoot := context.WithTimeout(context.Background(), 30*time.Second)
	defer cancelBoot()

	pool, err := pg.Connect(boot, pgConfig)
	if err != nil {
		return errors.New("database initialization failed")
	}
	defer pool.Close()
	created, err := pg.EnsureSchema(boot, pool, schema.FS)
	if err != nil {
		log.Print(err)
		return errors.New("database schema initialization failed")
	}
	if created {
		log.Print("fg-api created database schema")
	}

	cache, err := rediscache.Connect(boot, redisConfig)
	if err != nil {
		return errors.New("cache initialization failed")
	}
	defer cache.Close()

	store, err := api.Open(env("FG_DB_PATH", "/var/lib/fg-api/state.db"), time.Now)
	if err != nil {
		return errors.New("database initialization failed")
	}
	defer store.Close()

	runStore := runs.NewStore(pool)
	passkeyService, err := passkeys.New(passkeyConfig, passkeys.NewStore(pool, time.Now))
	if err != nil {
		return err
	}
	authService := &api.AuthService{
		Accounts:    accounts.NewStore(pool),
		Economy:     economy.NewStore(pool),
		Inventory:   inventory.NewStore(pool),
		Loot:        lootstore.NewStore(pool),
		Runs:        runStore,
		Skins:       skins.NewStore(pool),
		Slot:        slot.NewStore(pool),
		Tokens:      auth.NewTokens(tokenConfig, time.Now),
		Revocations: cache,
		Argon2:      argon2Params,
		Passkeys:    passkeyService,
	}
	runService := &api.RunService{
		Runs:   runStore,
		Cache:  cache,
		Auth:   authService,
		Config: *simConfig,
		Validator: gorillaeye.Validator{
			Config: *simConfig,
			Limits: gorillaeye.DefaultHeuristicLimits(),
			Pacing: gorillaeye.DefaultPacing(),
			// Unity and Go both step float32 state, but long runs can accumulate
			// small cross-runtime rounding differences. Two centimetres remains far
			// below one simulation tick of travel or a meaningful lane deviation.
			Tolerance: 0.02,
		},
		Secret: runSecret,
		RunTTL: time.Hour,
	}

	server := &http.Server{
		Addr: env("FG_LISTEN", "127.0.0.1:8787"),
		Handler: api.NewHandler(store, api.HTTPConfig{
			RequestTimeout: timeout, RatePerMinute: rate, RateCapacity: capacity,
			TrustedProxy: trusted, Loot: loot, Auth: authService, Runs: runService,
		}),
		ReadHeaderTimeout: 3 * time.Second, ReadTimeout: 10 * time.Second,
		WriteTimeout: timeout + 5*time.Second, IdleTimeout: 60 * time.Second, MaxHeaderBytes: 8192,
	}
	listener, err := net.Listen("tcp", server.Addr)
	if err != nil {
		return errors.New("HTTP listener initialization failed")
	}
	ctx, stop := signal.NotifyContext(context.Background(), syscall.SIGINT, syscall.SIGTERM)
	defer stop()
	served := make(chan error, 1)
	go func() { served <- server.Serve(listener) }()
	log.Print("fg-api ready")
	select {
	case err := <-served:
		if !errors.Is(err, http.ErrServerClosed) {
			return errors.New("HTTP server failed")
		}
		return nil
	case <-ctx.Done():
		log.Print("fg-api shutting down")
		shutdown, cancel := context.WithTimeout(context.Background(), 15*time.Second)
		defer cancel()
		if err := server.Shutdown(shutdown); err != nil {
			_ = server.Close()
			return errors.New("HTTP graceful shutdown timed out")
		}
		return nil
	}
}
func main() {
	if err := run(); err != nil {
		log.Print(err)
		os.Exit(1)
	}
}
