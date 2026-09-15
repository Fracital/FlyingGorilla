package sim

import (
	"os"
	"testing"
)

const shippedConfigPath = "../../config/sim-v1.json"

func loadShippedConfig(t *testing.T) Config {
	t.Helper()
	file, err := os.Open(shippedConfigPath)
	if err != nil {
		t.Fatalf("open shipped config: %v", err)
	}
	defer file.Close()
	config, err := LoadConfig(file)
	if err != nil {
		t.Fatalf("load shipped config: %v", err)
	}
	return config
}

// sim-v1.json is generated from Unity assets, so these values are the contract
// between the shipped client and the validator. Regenerate it if this fails.
func TestShippedConfigMatchesUnityAssets(t *testing.T) {
	config := loadShippedConfig(t)

	floats := map[string]struct{ got, want float32 }{
		"camera_start_z":             {config.CameraStartZ, -2.94},
		"start_player_z":             {config.StartPlayerZ, -5.94},
		"obstacle_interval":          {config.ObstacleInterval, 14},
		"start_delay_chunk_distance": {config.StartDelayChunkDistance, 40},
		// Arm capsules are disabled on the player prefab, so the widest lethal
		// part is the thigh, not the bind-pose forearm.
		"player_half_width": {config.PlayerHalfWidth, 0.32315},
		"player_min_z":      {config.PlayerMinZ, 0.64445},
		"player_max_z":      {config.PlayerMaxZ, 1.04789},
	}
	for name, v := range floats {
		if v.got != v.want {
			t.Errorf("%s = %v, want %v", name, v.got, v.want)
		}
	}

	// The hull is the inscribed Pelvis box, so it is deliberately smaller than
	// the full ragdoll; it must still have real depth.
	if config.PlayerMaxZ-config.PlayerMinZ <= 0.3 {
		t.Errorf("player z depth = %v, want the inscribed collider depth", config.PlayerMaxZ-config.PlayerMinZ)
	}

	// The player spawns at y=1, so the capsule never reaches the ground plane.
	if config.PlayerMinY >= config.PlayerMaxY {
		t.Errorf("player y range is inverted: [%v,%v]", config.PlayerMinY, config.PlayerMaxY)
	}
	if config.PlayerMinY <= 0 {
		t.Errorf("player_min_y = %v, want above the floor", config.PlayerMinY)
	}
	if config.TickRate != 60 {
		t.Errorf("tick_rate = %d, want 60", config.TickRate)
	}
	if config.BackgroundCount != 8 {
		t.Errorf("background_count = %d, want 8", config.BackgroundCount)
	}
	if config.RiverColorCount != 9 {
		t.Errorf("river_color_count = %d, want 9", config.RiverColorCount)
	}
	if len(config.SeedParts) != 26 {
		t.Fatalf("seed_parts = %d, want 26", len(config.SeedParts))
	}
}

func TestShippedConfigKeepsAnimatedPartsResolvable(t *testing.T) {
	config := loadShippedConfig(t)

	kinds := map[string]int{}
	animatedParts := 0
	for _, part := range config.SeedParts {
		moving := false
		for _, band := range part.Bands {
			if band.Motion.Kind == "" {
				continue
			}
			moving = true
			kinds[band.Motion.Kind]++
			switch band.Motion.Kind {
			case "hammer", "nobiru":
			case "moveblock":
				// A moveblock with no travel delta would never actually move.
				if band.Motion.MoveDX == 0 && band.Motion.MoveDY == 0 {
					t.Errorf("part %q has a moveblock with no travel", part.ID)
				}
			default:
				t.Errorf("part %q has unknown motion kind %q", part.ID, band.Motion.Kind)
			}
		}
		if moving {
			animatedParts++
		}
	}

	if animatedParts != 11 {
		t.Errorf("animated parts = %d, want 11", animatedParts)
	}
	for _, kind := range []string{"hammer", "nobiru", "moveblock"} {
		if kinds[kind] == 0 {
			t.Errorf("no bands use motion kind %q", kind)
		}
	}
}

// The first chunk is anchored to the camera, not the player or the origin.
func TestShippedConfigAnchorsLevelsToTheCamera(t *testing.T) {
	config := loadShippedConfig(t)

	level, err := GenerateLevel(config, 0x5eed, 1)
	if err != nil {
		t.Fatalf("generate level: %v", err)
	}
	if len(level.Obstacles) == 0 {
		t.Fatal("level has no obstacles")
	}

	wantHead := config.CameraStartZ + config.StartDelayChunkDistance
	if level.Obstacles[0].PosZ != wantHead {
		t.Errorf("first obstacle at %v, want %v", level.Obstacles[0].PosZ, wantHead)
	}
	if got := level.Obstacles[len(level.Obstacles)-1].PosZ; level.GoalZ != got {
		t.Errorf("goal z = %v, want the goal chunk at %v", level.GoalZ, got)
	}
	if level.GoalZ <= config.StartPlayerZ {
		t.Errorf("goal z = %v is not ahead of the player start %v", level.GoalZ, config.StartPlayerZ)
	}
}
