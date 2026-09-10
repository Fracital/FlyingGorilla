package pg

import (
	"strings"
	"testing"
	"testing/fstest"

	migrations "fg-api/migrations"
)

func TestEmbeddedMigrationsAreWellFormed(t *testing.T) {
	loaded, err := loadMigrations(migrations.FS)
	if err != nil {
		t.Fatalf("loadMigrations: %v", err)
	}
	if len(loaded) == 0 {
		t.Fatal("no migrations were embedded")
	}
	for i, m := range loaded {
		if m.version != i+1 {
			t.Fatalf("migration %d has version %d", i, m.version)
		}
		if strings.TrimSpace(m.sql) == "" {
			t.Fatalf("migration %04d_%s is empty", m.version, m.name)
		}
		if len(m.checksum) != 32 {
			t.Fatalf("migration %04d_%s checksum is %d bytes", m.version, m.name, len(m.checksum))
		}
	}
}

func TestLoadMigrationsOrdersAndHashes(t *testing.T) {
	files := fstest.MapFS{
		"0002_second.sql": {Data: []byte("SELECT 2;")},
		"0001_first.sql":  {Data: []byte("SELECT 1;")},
		"README.txt":      {Data: []byte("ignored")},
	}
	loaded, err := loadMigrations(files)
	if err != nil {
		t.Fatalf("loadMigrations: %v", err)
	}
	if len(loaded) != 2 {
		t.Fatalf("expected 2 migrations, got %d", len(loaded))
	}
	if loaded[0].name != "first" || loaded[1].name != "second" {
		t.Fatalf("unexpected order: %s, %s", loaded[0].name, loaded[1].name)
	}

	changed := fstest.MapFS{
		"0001_first.sql":  {Data: []byte("SELECT 1; -- edited")},
		"0002_second.sql": {Data: []byte("SELECT 2;")},
	}
	edited, err := loadMigrations(changed)
	if err != nil {
		t.Fatalf("loadMigrations: %v", err)
	}
	if string(edited[0].checksum) == string(loaded[0].checksum) {
		t.Fatal("editing a migration did not change its checksum")
	}
}

func TestLoadMigrationsRejectsBadSets(t *testing.T) {
	cases := map[string]fstest.MapFS{
		"gap": {
			"0001_first.sql": {Data: []byte("SELECT 1;")},
			"0003_third.sql": {Data: []byte("SELECT 3;")},
		},
		"does not start at one": {
			"0002_second.sql": {Data: []byte("SELECT 2;")},
		},
		"bad name": {
			"first.sql": {Data: []byte("SELECT 1;")},
		},
		"uppercase name": {
			"0001_First.sql": {Data: []byte("SELECT 1;")},
		},
	}
	for name, files := range cases {
		t.Run(name, func(t *testing.T) {
			if _, err := loadMigrations(files); err == nil {
				t.Fatal("expected an error")
			}
		})
	}
}

func TestConfigFromEnvValidates(t *testing.T) {
	t.Setenv("FG_POSTGRES_DSN", "")
	if _, err := ConfigFromEnv(); err == nil {
		t.Fatal("expected an error when the DSN is unset")
	}

	t.Setenv("FG_POSTGRES_DSN", "postgres://localhost/fg")
	cfg, err := ConfigFromEnv()
	if err != nil {
		t.Fatalf("ConfigFromEnv: %v", err)
	}
	if cfg.MaxConns != 16 || cfg.MinConns != 2 {
		t.Fatalf("unexpected pool defaults: %+v", cfg)
	}

	t.Setenv("FG_POSTGRES_MAX_CONNS", "0")
	if _, err := ConfigFromEnv(); err == nil {
		t.Fatal("expected an error for a zero pool size")
	}

	t.Setenv("FG_POSTGRES_MAX_CONNS", "1")
	cfg, err = ConfigFromEnv()
	if err != nil {
		t.Fatalf("ConfigFromEnv: %v", err)
	}
	if cfg.MinConns > cfg.MaxConns {
		t.Fatalf("MinConns %d exceeds MaxConns %d", cfg.MinConns, cfg.MaxConns)
	}

	t.Setenv("FG_POSTGRES_MAX_CONNS", "8")
	t.Setenv("FG_POSTGRES_CONNECT_TIMEOUT", "5m")
	if _, err := ConfigFromEnv(); err == nil {
		t.Fatal("expected an error for an out-of-range connect timeout")
	}
}
