package fgrand

import (
	"encoding/hex"
	"encoding/json"
	"flag"
	"os"
	"path/filepath"
	"strconv"
	"testing"
)

var update = flag.Bool("update", false, "rewrite the cross-language parity fixture")

const (
	paritySeed    = uint64(0x0123456789ABCDEF)
	parityDraws   = 32
	paritySecret  = "6767656e6572616c2d70726e672d7061726974792d736563726574000000ffff"
	parityLabel   = "run"
	parityRunID   = "parity-run-0001"
	parityRangeHi = 7
)

// Numbers are stored as decimal strings so no JSON reader loses uint64 or
// float32 precision when the Unity side reads the same fixture.
func buildFixture() parityFixture {
	var fixture parityFixture
	fixture.Seed = strconv.FormatUint(paritySeed, 10)

	generator := New(paritySeed)
	for draw := 0; draw < parityDraws; draw++ {
		fixture.Uint64 = append(fixture.Uint64, strconv.FormatUint(generator.NextUint64(), 10))
	}

	generator = New(paritySeed)
	for draw := 0; draw < parityDraws; draw++ {
		fixture.Range = append(fixture.Range, generator.Range(0, parityRangeHi))
	}

	generator = New(paritySeed)
	for draw := 0; draw < parityDraws; draw++ {
		fixture.Float = append(fixture.Float, strconv.FormatFloat(float64(generator.NextFloat()), 'g', -1, 32))
	}

	secret, err := hex.DecodeString(paritySecret)
	if err != nil {
		panic(err)
	}
	fixture.SeedFrom.Secret = paritySecret
	fixture.SeedFrom.Label = parityLabel
	fixture.SeedFrom.RunID = parityRunID
	fixture.SeedFrom.Seed = strconv.FormatUint(Seed(secret, parityLabel, parityRunID), 10)
	return fixture
}

func TestWriteParityFixture(t *testing.T) {
	if !*update {
		t.Skip("pass -update to rewrite the parity fixture")
	}
	encoded, err := json.MarshalIndent(buildFixture(), "", "\t")
	if err != nil {
		t.Fatal(err)
	}
	if err := os.MkdirAll("testdata", 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(filepath.Join("testdata", "fgrand-parity.json"), append(encoded, '\n'), 0o644); err != nil {
		t.Fatal(err)
	}
}
