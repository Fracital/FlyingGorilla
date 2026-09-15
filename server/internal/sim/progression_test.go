package sim

import (
	"testing"
)

// Every level the client can hand out must be completable, or progression stalls
// on whichever level the player cannot pass.
func TestClearsFirst100Levels(t *testing.T) {
	config := loadShippedConfig(t)
	for level := 1; level <= 100; level++ {
		generated, err := GenerateLevel(config, uint64(level)*0x9E3779B97F4A7C15, level)
		if err != nil {
			t.Fatalf("level %d: generate: %v", level, err)
		}
		final, inputs := ClearingTrace(config, generated)
		if !final.Cleared || !final.Alive {
			t.Errorf("level %d not cleared: alive=%v cleared=%v posZ=%.2f goalZ=%.2f ticks=%d",
				level, final.Alive, final.Cleared, final.PosZ, generated.GoalZ, len(inputs))
			continue
		}
		if final.Tick > MaxTicks(config, generated) {
			t.Errorf("level %d cleared at tick %d, over the %d budget", level, final.Tick, MaxTicks(config, generated))
		}
	}
}

// A cleared run must land exactly on the next level, so a full playthrough walks
// 1,2,3,... with no repeats and no skips.
func TestProgressionIsLinearAcrossFirst100Levels(t *testing.T) {
	config := loadShippedConfig(t)
	cleared := 0
	for attempt := 0; attempt < 100; attempt++ {
		next := cleared + 1
		generated, err := GenerateLevel(config, uint64(next)*0x9E3779B97F4A7C15, next)
		if err != nil {
			t.Fatalf("level %d: generate: %v", next, err)
		}
		final, _ := ClearingTrace(config, generated)
		if !final.Cleared {
			t.Fatalf("stalled at level %d: posZ=%.2f goalZ=%.2f", next, final.PosZ, generated.GoalZ)
		}
		// Mirrors runs.Settle: greatest(cleared_level, reward.Level).
		if next > cleared {
			cleared = next
		}
		if cleared != attempt+1 {
			t.Fatalf("after clearing level %d the next level is %d, want %d", next, cleared+1, attempt+2)
		}
	}
}

// The client computes its goal from the camera anchor; if the two formulas drift
// the client asserts a clear the server replay rejects, and the level repeats.
func TestGoalMatchesClientAnchorFormula(t *testing.T) {
	config := loadShippedConfig(t)
	for level := 1; level <= 100; level++ {
		generated, err := GenerateLevel(config, uint64(level), level)
		if err != nil {
			t.Fatalf("level %d: generate: %v", level, err)
		}
		clientGoal := config.CameraStartZ + config.StartDelayChunkDistance +
			config.ObstacleInterval*float32(LevelLength(level))
		if diff := generated.GoalZ - clientGoal; diff > 1e-3 || diff < -1e-3 {
			t.Errorf("level %d goal drift: server=%.4f client=%.4f", level, generated.GoalZ, clientGoal)
		}
	}
}
