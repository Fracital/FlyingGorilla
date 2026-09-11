package main

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestLootStartup(t *testing.T) {
	for _, name := range []string{"FG_MIN_RUN_DURATION", "FG_RUN_TTL", "FG_REQUEST_TIMEOUT", "FG_RATE_PER_MINUTE", "FG_RATE_CAPACITY", "FG_TRUSTED_PROXY"} {
		t.Setenv(name, "")
	}
	// Credentials are valid so loot stays the first thing that can fail; Postgres
	// is deliberately unreachable so the valid-loot cases stop at the database.
	t.Setenv("FG_TOKEN_SECRET", strings.Repeat("a1", 32))
	t.Setenv("FG_POSTGRES_DSN", "postgres://fg:fg@127.0.0.1:1/fg")
	t.Setenv("FG_POSTGRES_CONNECT_TIMEOUT", "1s")
	t.Setenv("FG_REDIS_ADDR", "127.0.0.1:1")
	// GorillaEye is mandatory, so every boot needs a usable sim config and secret.
	t.Setenv("FG_SIM_CONFIG", "../../config/sim-v1.json")
	t.Setenv("FG_RUN_SECRET", strings.Repeat("s", 32))
	data, err := os.ReadFile("../../config/loot-replacement-v1.json")
	if err != nil {
		t.Fatal(err)
	}
	for name, content := range map[string]string{
		"malformed":               `{`,
		"unsupported_allowlisted": strings.ReplaceAll(string(data), "gold_x2", "raw_gold"),
		"empty_rewards":           `{"source":"invalid test","revision":"test","allowed_item_ids":["chest_0"],"tables":[{"container_id":"chest_0","key_id":"","rewards":[]}]}`,
		"trailing_document":       string(data) + `{}`,
	} {
		t.Run(name, func(t *testing.T) {
			root := t.TempDir()
			path := filepath.Join(root, "loot.json")
			if err := os.WriteFile(path, []byte(content), 0600); err != nil {
				t.Fatal(err)
			}
			t.Setenv("FG_LOOT_CONFIG", path)
			database := filepath.Join(root, "state.db")
			t.Setenv("FG_DB_PATH", database)
			if err := run(); err == nil || err.Error() != "invalid FG_LOOT_CONFIG" {
				t.Fatal("startup did not reject invalid loot", err)
			}
			if _, err := os.Stat(database); !os.IsNotExist(err) {
				t.Fatal("invalid loot reached database initialization", err)
			}
		})
	}
	t.Run("missing_file", func(t *testing.T) {
		t.Setenv("FG_LOOT_CONFIG", filepath.Join(t.TempDir(), "missing.json"))
		t.Setenv("FG_DB_PATH", t.TempDir())
		if err := run(); err == nil || err.Error() != "cannot open FG_LOOT_CONFIG" {
			t.Fatal(err)
		}
	})
	for name, path := range map[string]string{"shipped_config": "../../config/loot-replacement-v1.json", "optional_unset": ""} {
		t.Run(name, func(t *testing.T) {
			t.Setenv("FG_LOOT_CONFIG", path)
			t.Setenv("FG_DB_PATH", t.TempDir())
			if err := run(); err == nil || err.Error() != "database initialization failed" {
				t.Fatal("valid or absent loot failed before the deliberately invalid database path", err)
			}
		})
	}
}
