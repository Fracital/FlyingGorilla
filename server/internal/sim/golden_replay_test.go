package sim

import (
	"encoding/json"
	"os"
	"strconv"
	"strings"
	"testing"
)

// Recorded from Unity's real colliders by Tools > Flying Gorilla > Record
// GorillaEye Golden Replays. This is the only check that the Go band model
// agrees with actual client physics.
type goldenReplay struct {
	Seed    string  `json:"seed"`
	Level   int     `json:"level"`
	Policy  string  `json:"policy"`
	Inputs  string  `json:"inputs"`
	Ticks   int     `json:"ticks"`
	Alive   bool    `json:"alive"`
	Cleared bool    `json:"cleared"`
	PosX    float32 `json:"pos_x"`
	PosZ    float32 `json:"pos_z"`
}

func (replay goldenReplay) name() string {
	return replay.Seed + " L" + strconv.Itoa(replay.Level) + " " + replay.Policy
}

func (replay goldenReplay) inputs() ([]QuantizedInput, error) {
	fields := strings.Split(replay.Inputs, ",")
	inputs := make([]QuantizedInput, 0, len(fields))
	for _, field := range fields {
		value, err := strconv.Atoi(strings.TrimSpace(field))
		if err != nil {
			return nil, err
		}
		inputs = append(inputs, QuantizedInput(value))
	}
	return inputs, nil
}

func loadGoldenReplays(t *testing.T) []goldenReplay {
	t.Helper()
	raw, err := os.ReadFile("testdata/golden-replays.json")
	if err != nil {
		t.Fatalf("read golden replays: %v", err)
	}
	var file struct {
		Replays []goldenReplay `json:"replays"`
	}
	if err := json.Unmarshal(raw, &file); err != nil {
		t.Fatalf("decode golden replays: %v", err)
	}
	if len(file.Replays) == 0 {
		t.Fatal("golden replay corpus is empty")
	}
	return file.Replays
}

func replayGolden(config Config, replay goldenReplay) (State, error) {
	seed, err := strconv.ParseUint(replay.Seed, 10, 64)
	if err != nil {
		return State{}, err
	}
	level, err := GenerateLevel(config, seed, replay.Level)
	if err != nil {
		return State{}, err
	}
	inputs, err := replay.inputs()
	if err != nil {
		return State{}, err
	}
	state := NewState(config, level)
	for _, input := range inputs {
		state = Step(config, level, state, input)
		if !state.Alive || state.Cleared {
			break
		}
	}
	return state, nil
}

// The server hull is inscribed inside the real colliders, so its lethal volume
// is a subset of Unity's. It may miss a death, but killing a run Unity let live
// would reject an honest player, which is the failure this guards against.
func TestGoldenReplaysNeverKillEarlyThanUnity(t *testing.T) {
	config := loadShippedConfig(t)
	for _, replay := range loadGoldenReplays(t) {
		state, err := replayGolden(config, replay)
		if err != nil {
			t.Fatalf("%s: %v", replay.name(), err)
		}
		if state.Alive {
			continue
		}
		if replay.Cleared {
			t.Errorf("%s: server killed at tick %d a run Unity cleared", replay.name(), state.Tick)
			continue
		}
		// One tick of slack absorbs float ordering at the contact boundary.
		if state.Tick < replay.Ticks-1 {
			t.Errorf("%s: server killed at tick %d, Unity survived until %d",
				replay.name(), state.Tick, replay.Ticks)
		}
	}
}

// A hull that never kills would pass the permissiveness test while detecting
// nothing, so require the corpus to still catch most real deaths.
func TestGoldenReplaysStillDetectDeaths(t *testing.T) {
	config := loadShippedConfig(t)
	replays := loadGoldenReplays(t)
	died, detected := 0, 0
	for _, replay := range replays {
		if replay.Cleared {
			continue
		}
		died++
		state, err := replayGolden(config, replay)
		if err != nil {
			t.Fatalf("%s: %v", replay.name(), err)
		}
		if !state.Alive {
			detected++
		}
	}
	if died == 0 {
		t.Fatal("corpus contains no deaths to detect")
	}
	if detected*2 < died {
		t.Errorf("server detected %d of %d deaths; hull is too permissive to be useful", detected, died)
	}
	t.Logf("server detected %d of %d recorded deaths", detected, died)
}

// Cleared runs must replay identically: the goal is geometric, not a collision,
// so a permissive hull is no excuse for disagreeing about reaching it.
func TestGoldenReplaysMatchUnityTiming(t *testing.T) {
	config := loadShippedConfig(t)
	const maxTickDrift = 2
	for _, replay := range loadGoldenReplays(t) {
		if !replay.Cleared {
			continue
		}
		state, err := replayGolden(config, replay)
		if err != nil {
			t.Fatalf("%s: %v", replay.name(), err)
		}
		if !state.Cleared {
			t.Errorf("%s: server did not clear a run Unity cleared", replay.name())
			continue
		}
		drift := state.Tick - replay.Ticks
		if drift < 0 {
			drift = -drift
		}
		if drift > maxTickDrift {
			t.Errorf("%s: server cleared at tick %d, unity at %d (drift %d)",
				replay.name(), state.Tick, replay.Ticks, drift)
		}
	}
}
