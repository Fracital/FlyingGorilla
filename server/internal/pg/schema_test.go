package pg

import (
	"strings"
	"testing"
	"testing/fstest"

	"fg-api/schema"
)

func TestEmbeddedSchemaIsCanonical(t *testing.T) {
	scripts, checksum, err := loadSchema(schema.FS)
	if err != nil {
		t.Fatalf("loadSchema: %v", err)
	}
	if len(scripts) != 5 {
		t.Fatalf("expected 5 schema modules, got %d", len(scripts))
	}
	if len(checksum) != 32 {
		t.Fatalf("schema checksum is %d bytes", len(checksum))
	}
	joined := strings.ToLower(schemaSQL(scripts))
	for _, forbidden := range []string{"alter table", "drop column", "schema_migrations", "banana_value", "gold numeric", "diamond numeric"} {
		if strings.Contains(joined, forbidden) {
			t.Fatalf("canonical schema contains %q", forbidden)
		}
	}
}

func TestLoadSchemaOrdersAndHashesModules(t *testing.T) {
	files := fstest.MapFS{
		"02_second.sql": {Data: []byte("SELECT 2;")},
		"01_first.sql":  {Data: []byte("SELECT 1;")},
		"README.txt":    {Data: []byte("ignored")},
	}
	scripts, checksum, err := loadSchema(files)
	if err != nil {
		t.Fatalf("loadSchema: %v", err)
	}
	if len(scripts) != 2 || scripts[0].name != "01_first.sql" || scripts[1].name != "02_second.sql" {
		t.Fatalf("unexpected schema order: %+v", scripts)
	}
	changed := fstest.MapFS{
		"01_first.sql":  {Data: []byte("SELECT 1; -- edited")},
		"02_second.sql": {Data: []byte("SELECT 2;")},
	}
	_, editedChecksum, err := loadSchema(changed)
	if err != nil {
		t.Fatalf("loadSchema changed: %v", err)
	}
	if string(editedChecksum) == string(checksum) {
		t.Fatal("editing the schema did not change its fingerprint")
	}
}

func TestLoadSchemaRejectsBadModules(t *testing.T) {
	cases := map[string]fstest.MapFS{
		"no sql":   {"README.txt": {Data: []byte("none")}},
		"bad name": {"core.sql": {Data: []byte("SELECT 1;")}},
		"empty":    {"01_core.sql": {Data: []byte(" \n")}},
	}
	for name, files := range cases {
		t.Run(name, func(t *testing.T) {
			if _, _, err := loadSchema(files); err == nil {
				t.Fatal("expected an error")
			}
		})
	}
}

func schemaSQL(scripts []schemaScript) string {
	var out strings.Builder
	for _, script := range scripts {
		out.WriteString(script.sql)
		out.WriteByte('\n')
	}
	return out.String()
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
