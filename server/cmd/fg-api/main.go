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

	"fg-api/internal/api"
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
	store, err := api.Open(env("FG_DB_PATH", "/var/lib/fg-api/state.db"), time.Now)
	if err != nil {
		return errors.New("database initialization failed")
	}
	defer store.Close()
	server := &http.Server{
		Addr:              env("FG_LISTEN", "127.0.0.1:8787"),
		Handler:           api.NewHandler(store, api.HTTPConfig{RequestTimeout: timeout, RatePerMinute: rate, RateCapacity: capacity, TrustedProxy: trusted, Loot: loot}),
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
