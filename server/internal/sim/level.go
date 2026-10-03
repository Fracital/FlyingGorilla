package sim

import "fg-api/internal/fgrand"

// Obstacle is one placed chunk in a generated level.
type Obstacle struct {
	PartIndex int     `json:"part_index"`
	PosZ      float32 `json:"pos_z"`
	IsGoal    bool    `json:"is_goal"`
}

// Level is the fully resolved layout for one seeded run.
type Level struct {
	Seed          uint64     `json:"seed"`
	Level         int        `json:"level"`
	Length        int        `json:"length"`
	UseMaxParts   int        `json:"use_max_parts"`
	StartSpeed    float32    `json:"start_speed"`
	GoalZ         float32    `json:"goal_z"`
	BackgroundNum int        `json:"background_num"`
	RiverColor    int        `json:"river_color"`
	Obstacles     []Obstacle `json:"obstacles"`
	// Diagnostic only: hold MoveBlock bands at their unmoved pose. Never set on
	// the validation path.
	StaticMoveBlocks bool `json:"-"`
}

func clamp(value, low, high float32) float32 {
	if value < low {
		return low
	}
	if value > high {
		return high
	}
	return value
}

func clampInt(value, low, high int) int {
	if value < low {
		return low
	}
	if value > high {
		return high
	}
	return value
}

func clamp01(value float32) float32 { return clamp(value, 0, 1) }

func floorToInt(value float32) int {
	truncated := int(value)
	if float32(truncated) > value {
		truncated--
	}
	return truncated
}

func lerp(a, b, t float32) float32 { return a + (b-a)*clamp01(t) }

// LevelLength mirrors ChunkController.InitializeChunks.
func LevelLength(level int) int {
	return floorToInt(clamp01(float32(level)*0.05)*24 + 6)
}

// UseMaxSeedParts mirrors ChunkController.Initialize, including its clamp to
// the last valid index.
func UseMaxSeedParts(level, partsLength int) int {
	ratio := clamp01(float32(level) / 36)
	return clampInt(floorToInt(ratio*(float32(partsLength+1)-4)+4), 0, partsLength-1)
}

// LevelModeStartSpeed mirrors PlayerController.SetPlayerInitialSpeed.
func LevelModeStartSpeed(level int, table [6]float32) float32 {
	last := len(table) - 1
	first := table[clampInt(level/10, 0, last)]
	next := table[clampInt(level/10+1, 0, last)]
	return lerp(first, next, clamp01(float32(level%10)*0.1))
}

// GenerateLevel resolves the layout for a level from its server-issued seed.
// The draw order must stay background, river, then obstacles: the client
// consumes the same stream in that order.
func GenerateLevel(config Config, seed uint64, level int) (Level, error) {
	if err := config.Validate(); err != nil {
		return Level{}, err
	}
	if level < 1 {
		return Level{}, ErrInvalidConfig
	}

	random := fgrand.New(seed)
	background := random.Range(0, config.BackgroundCount)
	river := random.Range(0, config.RiverColorCount)

	length := LevelLength(level)
	useMax := UseMaxSeedParts(level, len(config.SeedParts))
	speed := clamp(LevelModeStartSpeed(level, config.LevelModeSpeed), 0, 50)

	// Level mode holds a constant speed, so the head advances by a fixed step.
	step := config.ObstacleInterval * clamp(speed/50, 1, 10)
	// ChunkController anchors the first chunk to the camera, not the player.
	head := config.CameraStartZ + config.StartDelayChunkDistance

	obstacles := make([]Obstacle, 0, length+1)
	for progress := 0; progress <= length; progress++ {
		obstacle := Obstacle{PosZ: head}
		if progress < length {
			pick := random.Range(0, useMax+1)
			obstacle.PartIndex = clampInt(pick, 0, len(config.SeedParts)-1)
		} else {
			obstacle.IsGoal = true
			obstacle.PartIndex = -1
		}
		obstacles = append(obstacles, obstacle)
		head += step
	}

	return Level{
		Seed:        seed,
		Level:       level,
		Length:      length,
		UseMaxParts: useMax,
		StartSpeed:  speed,
		// Clearing means reaching the goal chunk itself.
		GoalZ:         obstacles[len(obstacles)-1].PosZ,
		BackgroundNum: background,
		RiverColor:    river,
		Obstacles:     obstacles,
	}, nil
}
