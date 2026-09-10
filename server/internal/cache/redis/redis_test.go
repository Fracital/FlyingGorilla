package rediscache

import (
	"encoding/json"
	"testing"
	"time"
)

func TestConfigFromEnvValidates(t *testing.T) {
	t.Setenv("FG_REDIS_ADDR", "")
	if _, err := ConfigFromEnv(); err == nil {
		t.Fatal("expected an error when the address is unset")
	}

	t.Setenv("FG_REDIS_ADDR", "127.0.0.1:6379")
	cfg, err := ConfigFromEnv()
	if err != nil {
		t.Fatalf("ConfigFromEnv: %v", err)
	}
	if cfg.DB != 0 || cfg.PoolSize != 32 || cfg.DialTimeout != 5*time.Second {
		t.Fatalf("unexpected defaults: %+v", cfg)
	}

	for _, bad := range []struct{ key, value string }{
		{"FG_REDIS_DB", "16"},
		{"FG_REDIS_DB", "-1"},
		{"FG_REDIS_DB", "one"},
		{"FG_REDIS_POOL_SIZE", "0"},
		{"FG_REDIS_POOL_SIZE", "2048"},
	} {
		t.Run(bad.key+"="+bad.value, func(t *testing.T) {
			t.Setenv(bad.key, bad.value)
			if _, err := ConfigFromEnv(); err == nil {
				t.Fatalf("expected an error for %s=%s", bad.key, bad.value)
			}
		})
	}
}

func TestKeysAreNamespacedAndDistinct(t *testing.T) {
	state := runStateKey("run-1")
	if state != "fg:run:run-1:state" {
		t.Fatalf("unexpected run state key: %s", state)
	}
	if segmentReceiptKey("run-1", 0) == segmentReceiptKey("run-1", 1) {
		t.Fatal("segment keys collide across indexes")
	}
	if segmentReceiptKey("run-1", 0) == segmentReceiptKey("run-2", 0) {
		t.Fatal("segment keys collide across runs")
	}
	if revokedSessionKey("s1") == state {
		t.Fatal("session and run keys collide")
	}
}

func TestSegmentBodyHashDetectsChanges(t *testing.T) {
	first := SegmentBodyHash([]byte(`{"index":0,"inputs":"AAA"}`))
	same := SegmentBodyHash([]byte(`{"index":0,"inputs":"AAA"}`))
	other := SegmentBodyHash([]byte(`{"index":0,"inputs":"AAB"}`))
	if first != same {
		t.Fatal("identical bodies hashed differently")
	}
	if first == other {
		t.Fatal("different bodies hashed the same")
	}
	if len(first) != 64 {
		t.Fatalf("expected a 64-char hex digest, got %d chars", len(first))
	}
}

// The advance script decodes state with cjson, so every field must survive a JSON round trip.
func TestRunStateRoundTrips(t *testing.T) {
	state := RunState{
		RunID:        "run-1",
		AccountID:    "acct-1",
		Mode:         "level",
		Level:        12,
		Seed:         16855848394044589698,
		TickRate:     60,
		SegmentTicks: 300,
		MaxTicks:     36000,
		MaxSegments:  120,
		NextSegment:  3,
		Tick:         900,
		PosX:         -1.25,
		Speed:        42.5,
		Score:        118.75,
		Bananas:      7,
		Alive:        true,
	}
	encoded, err := json.Marshal(state)
	if err != nil {
		t.Fatalf("marshal: %v", err)
	}
	var decoded RunState
	if err := json.Unmarshal(encoded, &decoded); err != nil {
		t.Fatalf("unmarshal: %v", err)
	}
	if decoded != state {
		t.Fatalf("round trip changed the state:\n got %+v\nwant %+v", decoded, state)
	}
	if decoded.Seed != state.Seed {
		t.Fatalf("seed lost precision: %d", decoded.Seed)
	}
}
