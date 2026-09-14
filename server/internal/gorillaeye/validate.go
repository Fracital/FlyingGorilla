package gorillaeye

import (
	"errors"
	"time"

	"fg-api/internal/sim"
)

// Pacing bounds how fast segments may arrive relative to the play time they
// claim. Persistently fast is a rejection; a single slow segment is not,
// because network stalls are real.
type Pacing struct {
	MinRatio float32
}

func DefaultPacing() Pacing { return Pacing{MinRatio: 0.7} }

// Run is the immutable challenge issued at run start.
type Run struct {
	RunID        string
	AccountID    string
	Mode         string
	Level        int
	Seed         uint64
	TickRate     int
	SegmentTicks int
	MaxTicks     int
	MaxSegments  int
	ExpiresAt    time.Time
}

// Segment is one client submission.
type Segment struct {
	Index       int
	Inputs      []sim.QuantizedInput
	ClientState sim.State
	Final       bool
}

// Verdict is the outcome of validating one segment.
type Verdict struct {
	Accepted    bool
	Reason      string
	ServerState sim.State
	NextSegment int
	Settled     bool
}

// Validator replays segments against the server's own simulation.
type Validator struct {
	Config    sim.Config
	Limits    HeuristicLimits
	Pacing    Pacing
	Tolerance float32
}

var ErrNotOpen = errors.New("gorillaeye: run is not open")

func reject(reason string, state sim.State) Verdict {
	return Verdict{Accepted: false, Reason: reason, ServerState: state, Settled: true}
}

// Validate advances the run by one segment. `state` is the server's state
// after the previous accepted segment, and `runAge` is wall-clock time since
// the challenge was issued.
func (validator Validator) Validate(run Run, level sim.Level, state sim.State, segment Segment, runAge time.Duration, now time.Time) Verdict {
	if now.After(run.ExpiresAt) {
		return reject(ReasonExpired, state)
	}
	if segment.Index >= run.MaxSegments {
		return reject(ReasonBudget, state)
	}
	if len(segment.Inputs) == 0 || len(segment.Inputs) > run.SegmentTicks {
		return reject(ReasonBadInputs, state)
	}
	if !segment.Final && len(segment.Inputs) != run.SegmentTicks {
		return reject(ReasonBadInputs, state)
	}
	if state.Tick+len(segment.Inputs) > run.MaxTicks {
		return reject(ReasonBudget, state)
	}

	fullSegment := len(segment.Inputs) == run.SegmentTicks
	if reason := InspectInputs(segment.Inputs, validator.Limits, fullSegment); reason != "" {
		return reject(reason, state)
	}

	// Too fast means the client could not have played the ticks it claims.
	played := time.Duration(float64(state.Tick+len(segment.Inputs)) / float64(run.TickRate) * float64(time.Second))
	if runAge < time.Duration(float32(played)*validator.Pacing.MinRatio) {
		return reject(ReasonTooFast, state)
	}

	serverState, grace := sim.AdvanceGrace(validator.Config, level, state, segment.Inputs)

	if !serverState.Alive && segment.ClientState.Alive {
		return reject(ReasonDeathDetected, serverState)
	}
	// A block caught mid-tween can kill on the client a tick before the server
	// agrees; honour the client's death rather than failing an honest run.
	if grace && serverState.Alive && !segment.ClientState.Alive {
		serverState.Alive = false
		return Verdict{
			Accepted:    true,
			ServerState: serverState,
			NextSegment: segment.Index + 1,
			Settled:     true,
		}
	}
	if !sim.Matches(serverState, segment.ClientState, validator.Tolerance) {
		return reject(ReasonReplayMismatch, serverState)
	}
	if segment.Final && !serverState.Cleared && serverState.Alive {
		return reject(ReasonReplayMismatch, serverState)
	}

	return Verdict{
		Accepted:    true,
		ServerState: serverState,
		NextSegment: segment.Index + 1,
		Settled:     serverState.Cleared || !serverState.Alive,
	}
}

// Reward is what the server grants from its own replay, never from the client.
type Reward struct {
	Cleared  bool
	Level    int
	Score    int
	Bananas  int
	Diamonds int
}

// Grant derives the reward for a settled run. Pickup counts remain zero until
// collectible prefab RNG and collision are reproduced by the server.
func Grant(run Run, state sim.State) Reward {
	if !state.Cleared {
		return Reward{Score: int(state.Score)}
	}
	return Reward{
		Cleared: true,
		Level:   run.Level,
		Score:   int(state.Score),
	}
}
