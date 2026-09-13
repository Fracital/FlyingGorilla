package sim

import (
	"bytes"
	"testing"

	"fg-api/internal/fgrand"
)

func testConfig() Config {
	return Config{
		TickRate:                60,
		ObstacleInterval:        14,
		StartDelayChunkDistance: 42,
		StartPlayerZ:            0,
		PlayerHalfWidth:         0.5,
		BackgroundCount:         4,
		RiverColorCount:         3,
		LevelModeSpeed:          [6]float32{25, 25, 25, 25, 25, 60},
		SeedParts: []Part{
			{ID: "open"},
			{ID: "left-wall", Bands: []Band{{ZDepth: 2, MinX: -3, MaxX: -0.5}}},
			{ID: "right-wall", Bands: []Band{{ZDepth: 2, MinX: 0.5, MaxX: 3}}},
			{ID: "center", Bands: []Band{{ZDepth: 2, MinX: -0.75, MaxX: 0.75}}},
			{ID: "gap", Bands: []Band{{ZDepth: 2, MinX: -3, MaxX: -1}, {ZDepth: 2, MinX: 1, MaxX: 3}}},
		},
	}
}

func TestValidateRejectsBadConfig(t *testing.T) {
	cases := map[string]func(*Config){
		"no tick rate":   func(c *Config) { c.TickRate = 0 },
		"no interval":    func(c *Config) { c.ObstacleInterval = 0 },
		"no parts":       func(c *Config) { c.SeedParts = nil },
		"no backgrounds": func(c *Config) { c.BackgroundCount = 0 },
		"flat band":      func(c *Config) { c.SeedParts[1].Bands[0].ZDepth = 0 },
		"inverted band":  func(c *Config) { c.SeedParts[1].Bands[0].MaxX = -9 },
	}
	for name, mutate := range cases {
		t.Run(name, func(t *testing.T) {
			config := testConfig()
			mutate(&config)
			if err := config.Validate(); err == nil {
				t.Fatal("expected validation error")
			}
		})
	}
}

func TestConfigHashChangesWithTuning(t *testing.T) {
	base := testConfig().Hash()
	changed := testConfig()
	changed.SeedParts[3].Bands[0].MaxX = 0.8
	if bytes.Equal(base, changed.Hash()) {
		t.Fatal("hash ignored a band change")
	}
	same := testConfig()
	if !bytes.Equal(base, same.Hash()) {
		t.Fatal("hash is not stable")
	}
}

func TestLevelLengthMatchesClientFormula(t *testing.T) {
	cases := map[int]int{1: 7, 5: 12, 10: 18, 20: 30, 50: 30, 100: 30}
	for level, want := range cases {
		if got := LevelLength(level); got != want {
			t.Fatalf("level %d: got %d want %d", level, got, want)
		}
	}
}

func TestUseMaxSeedPartsClampsToLastIndex(t *testing.T) {
	parts := 5
	if got := UseMaxSeedParts(1, parts); got != 4 {
		t.Fatalf("level 1: got %d", got)
	}
	if got := UseMaxSeedParts(400, parts); got != parts-1 {
		t.Fatalf("high level: got %d want %d", got, parts-1)
	}
	for level := 1; level <= 200; level++ {
		got := UseMaxSeedParts(level, parts)
		if got < 0 || got > parts-1 {
			t.Fatalf("level %d out of range: %d", level, got)
		}
	}
}

func TestLevelModeStartSpeedInterpolates(t *testing.T) {
	table := [6]float32{20, 30, 40, 50, 60, 70}
	if got := LevelModeStartSpeed(10, table); got != 30 {
		t.Fatalf("level 10: got %v", got)
	}
	if got := LevelModeStartSpeed(15, table); got != 35 {
		t.Fatalf("level 15: got %v", got)
	}
	if got := LevelModeStartSpeed(999, table); got != 70 {
		t.Fatalf("high level: got %v", got)
	}
}

func TestGenerateLevelConsumesDrawsInClientOrder(t *testing.T) {
	config := testConfig()
	const seed = uint64(0x0123456789abcdef)
	level, err := GenerateLevel(config, seed, 7)
	if err != nil {
		t.Fatalf("generate: %v", err)
	}

	expected := fgrand.New(seed)
	if got := expected.Range(0, config.BackgroundCount); got != level.BackgroundNum {
		t.Fatalf("background drawn out of order: got %d want %d", level.BackgroundNum, got)
	}
	if got := expected.Range(0, config.RiverColorCount); got != level.RiverColor {
		t.Fatalf("river drawn out of order: got %d want %d", level.RiverColor, got)
	}
	useMax := UseMaxSeedParts(7, len(config.SeedParts))
	for index := 0; index < level.Length; index++ {
		if got := expected.Range(0, useMax+1); got != level.Obstacles[index].PartIndex {
			t.Fatalf("obstacle %d: got %d want %d", index, level.Obstacles[index].PartIndex, got)
		}
	}
}

func TestGenerateLevelLayout(t *testing.T) {
	config := testConfig()
	level, err := GenerateLevel(config, 99, 12)
	if err != nil {
		t.Fatalf("generate: %v", err)
	}
	if len(level.Obstacles) != level.Length+1 {
		t.Fatalf("got %d obstacles for length %d", len(level.Obstacles), level.Length)
	}
	last := level.Obstacles[len(level.Obstacles)-1]
	if !last.IsGoal {
		t.Fatal("final chunk is not the goal")
	}
	for index := 1; index < len(level.Obstacles); index++ {
		gap := level.Obstacles[index].PosZ - level.Obstacles[index-1].PosZ
		if gap != config.ObstacleInterval {
			t.Fatalf("obstacle %d spacing %v", index, gap)
		}
	}
	if level.Obstacles[0].PosZ != config.StartPlayerZ+config.StartDelayChunkDistance {
		t.Fatalf("first chunk at %v", level.Obstacles[0].PosZ)
	}
}

func TestGenerateLevelIsDeterministic(t *testing.T) {
	config := testConfig()
	first, err := GenerateLevel(config, 4242, 20)
	if err != nil {
		t.Fatalf("generate: %v", err)
	}
	second, _ := GenerateLevel(config, 4242, 20)
	other, _ := GenerateLevel(config, 4243, 20)
	if first.BackgroundNum != second.BackgroundNum || first.RiverColor != second.RiverColor {
		t.Fatal("same seed produced different decor")
	}
	for index := range first.Obstacles {
		if first.Obstacles[index] != second.Obstacles[index] {
			t.Fatalf("same seed diverged at obstacle %d", index)
		}
	}
	sameLayout := true
	for index := range first.Obstacles {
		if first.Obstacles[index] != other.Obstacles[index] {
			sameLayout = false
			break
		}
	}
	if sameLayout {
		t.Fatal("different seeds produced an identical layout")
	}
}

func TestGenerateLevelRejectsBadLevel(t *testing.T) {
	if _, err := GenerateLevel(testConfig(), 1, 0); err == nil {
		t.Fatal("expected an error for level 0")
	}
}

// clearLevel is a hand-built level with one lethal band the player must dodge.
func clearLevel(config Config) Level {
	return Level{
		Level:      1,
		Length:     2,
		StartSpeed: 25,
		GoalZ:      config.ObstacleInterval*2 + config.StartDelayChunkDistance,
		Obstacles: []Obstacle{
			{PartIndex: 1, PosZ: config.StartDelayChunkDistance},
			{PartIndex: 0, PosZ: config.StartDelayChunkDistance + config.ObstacleInterval},
			{IsGoal: true, PartIndex: -1, PosZ: config.StartDelayChunkDistance + config.ObstacleInterval*2},
		},
	}
}

func inputRun(value QuantizedInput, count int) []QuantizedInput {
	inputs := make([]QuantizedInput, count)
	for index := range inputs {
		inputs[index] = value
	}
	return inputs
}

func TestStepAdvancesAndScores(t *testing.T) {
	config := testConfig()
	level := clearLevel(config)
	state := Step(config, level, NewState(config, level), 0)
	if state.Tick != 1 {
		t.Fatalf("tick %d", state.Tick)
	}
	wantZ := level.StartSpeed / 60
	if !near(state.PosZ, wantZ, 1e-5) {
		t.Fatalf("posZ %v want %v", state.PosZ, wantZ)
	}
	if !near(state.Score, level.StartSpeed*0.1/60, 1e-6) {
		t.Fatalf("score %v", state.Score)
	}
}

func TestStepTracksLaneTargetWithoutOvershoot(t *testing.T) {
	config := testConfig()
	level := clearLevel(config)
	state := Advance(config, level, NewState(config, level), inputRun(100, 60))
	if !near(state.PosX, 2, 1e-5) {
		t.Fatalf("posX %v want 2", state.PosX)
	}
	state = Advance(config, level, state, inputRun(-100, 60))
	if !near(state.PosX, -2, 1e-5) {
		t.Fatalf("posX %v want -2", state.PosX)
	}
}

func TestRunIntoWallKills(t *testing.T) {
	config := testConfig()
	level := clearLevel(config)
	state := Advance(config, level, NewState(config, level), inputRun(-100, 600))
	if state.Alive {
		t.Fatal("player survived the left wall")
	}
	if state.Cleared {
		t.Fatal("dead player was marked cleared")
	}
}

func TestDodgingWallClearsLevel(t *testing.T) {
	config := testConfig()
	level := clearLevel(config)
	state := Advance(config, level, NewState(config, level), inputRun(100, 600))
	if !state.Alive {
		t.Fatal("player died in the open lane")
	}
	if !state.Cleared {
		t.Fatalf("level not cleared, posZ %v goal %v", state.PosZ, level.GoalZ)
	}
}

func TestSweptCollisionCatchesTunneling(t *testing.T) {
	config := testConfig()
	config.TickRate = 2 // a tick now covers far more than the band depth
	level := clearLevel(config)
	state := Advance(config, level, NewState(config, level), inputRun(-100, 20))
	if state.Alive {
		t.Fatal("player tunneled through the wall")
	}
}

func TestStepIsInertAfterTerminalState(t *testing.T) {
	config := testConfig()
	level := clearLevel(config)
	dead := State{Tick: 10, Alive: false}
	if Step(config, level, dead, 100) != dead {
		t.Fatal("dead state advanced")
	}
	cleared := State{Tick: 10, Alive: true, Cleared: true}
	if Step(config, level, cleared, 100) != cleared {
		t.Fatal("cleared state advanced")
	}
}

func TestMaxTicksBoundsAnHonestRun(t *testing.T) {
	config := testConfig()
	level, err := GenerateLevel(config, 7, 15)
	if err != nil {
		t.Fatalf("generate: %v", err)
	}
	budget := MaxTicks(config, level)
	state := NewState(config, level)
	ticks := 0
	for state.Alive && !state.Cleared && ticks < budget*2 {
		// Ride the lane the layout leaves open at the far right.
		state = Step(config, level, state, 100)
		ticks++
	}
	if ticks > budget {
		t.Fatalf("honest run of %d ticks exceeded budget %d", ticks, budget)
	}
}

func TestMatchesToleratesRoundingOnly(t *testing.T) {
	server := State{Tick: 300, PosX: 1.5, PosZ: 120.25, Speed: 25, Score: 12.5, Alive: true}
	client := server
	client.PosZ += 1e-4
	if !Matches(server, client, 1e-3) {
		t.Fatal("rejected a rounding-level difference")
	}
	client.PosZ = server.PosZ + 0.5
	if Matches(server, client, 1e-3) {
		t.Fatal("accepted a gameplay-level difference")
	}
	client = server
	client.Bananas = 5
	client.Diamonds = 2
	if !Matches(server, client, 1e-3) {
		t.Fatal("rejected counters the server cannot model")
	}
	client = server
	client.Cleared = true
	if Matches(server, client, 1e-3) {
		t.Fatal("accepted an invented clear")
	}
}
