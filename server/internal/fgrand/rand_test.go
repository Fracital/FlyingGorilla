package fgrand

import (
	"encoding/json"
	"os"
	"path/filepath"
	"testing"
)

// parityFixture is consumed by the Unity editor check so both implementations
// assert against the same expected stream. Every number is a decimal string so
// no JSON reader downgrades it to a double.
type parityFixture struct {
	Seed     string   `json:"seed"`
	Uint64   []string `json:"next_uint64"`
	Range    []int    `json:"range_0_7"`
	Float    []string `json:"next_float"`
	SeedFrom struct {
		Secret string `json:"secret_hex"`
		Label  string `json:"label"`
		RunID  string `json:"run_id"`
		Seed   string `json:"seed"`
	} `json:"derived_seed"`
}

func TestParityFixtureMatches(t *testing.T) {
	path := filepath.Join("testdata", "fgrand-parity.json")
	actual := buildFixture()
	stored, err := os.ReadFile(path)
	if err != nil {
		t.Fatalf("missing parity fixture %s: %v; regenerate with -run TestWriteParityFixture -update", path, err)
	}
	var expected parityFixture
	if err := json.Unmarshal(stored, &expected); err != nil {
		t.Fatalf("invalid parity fixture: %v", err)
	}
	if expected.Seed != actual.Seed {
		t.Fatalf("seed drift: fixture %s, generator %s", expected.Seed, actual.Seed)
	}
	compare(t, "next_uint64", expected.Uint64, actual.Uint64)
	compare(t, "next_float", expected.Float, actual.Float)
	if len(expected.Range) != len(actual.Range) {
		t.Fatalf("range length drift: fixture %d, generator %d", len(expected.Range), len(actual.Range))
	}
	for index := range expected.Range {
		if expected.Range[index] != actual.Range[index] {
			t.Fatalf("range drift at %d: fixture %d, generator %d", index, expected.Range[index], actual.Range[index])
		}
	}
	if expected.SeedFrom.Seed != actual.SeedFrom.Seed {
		t.Fatalf("derived seed drift: fixture %s, generator %s", expected.SeedFrom.Seed, actual.SeedFrom.Seed)
	}
}

func compare(t *testing.T, name string, expected, actual []string) {
	t.Helper()
	if len(expected) != len(actual) {
		t.Fatalf("%s length drift: fixture %d, generator %d", name, len(expected), len(actual))
	}
	for index := range expected {
		if expected[index] != actual[index] {
			t.Fatalf("%s drift at %d: fixture %s, generator %s", name, index, expected[index], actual[index])
		}
	}
}

func TestRangeIsBounded(t *testing.T) {
	generator := New(0xFEEDFACECAFEBEEF)
	seen := map[int]bool{}
	for iteration := 0; iteration < 100000; iteration++ {
		value := generator.Range(-3, 4)
		if value < -3 || value >= 4 {
			t.Fatalf("Range escaped bounds: %d", value)
		}
		seen[value] = true
	}
	if len(seen) != 7 {
		t.Fatalf("Range covered %d of 7 values", len(seen))
	}
	if value := generator.Range(5, 5); value != 5 {
		t.Fatalf("empty Range returned %d", value)
	}
	if value := generator.Range(9, 2); value != 9 {
		t.Fatalf("inverted Range returned %d", value)
	}
}

func TestNextFloatIsUnitInterval(t *testing.T) {
	generator := New(7)
	for iteration := 0; iteration < 100000; iteration++ {
		value := generator.NextFloat()
		if value < 0 || value >= 1 {
			t.Fatalf("NextFloat escaped [0,1): %v", value)
		}
	}
}

func TestSeedIsDeterministicAndSecretDependent(t *testing.T) {
	secret := []byte("gorilla-eye-run-secret")
	first := Seed(secret, "run", "abc")
	if first != Seed(secret, "run", "abc") {
		t.Fatal("Seed is not deterministic")
	}
	if first == Seed(secret, "run", "abd") {
		t.Fatal("Seed ignores the run id")
	}
	if first == Seed(secret, "endless", "abc") {
		t.Fatal("Seed ignores the label")
	}
	if first == Seed([]byte("other-secret"), "run", "abc") {
		t.Fatal("Seed ignores the secret")
	}
}
