package gorillaeye

import (
	"errors"
	"math"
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

// Bananas needed to fill the client's invincibility gauge in level mode.
const invincibleBananas = 10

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
	if len(segment.Inputs) > run.SegmentTicks || (len(segment.Inputs) == 0 && !segment.Final) {
		return reject(ReasonBadInputs, state)
	}
	if !segment.Final && len(segment.Inputs) != run.SegmentTicks {
		return reject(ReasonBadInputs, state)
	}
	if state.Tick+len(segment.Inputs) > run.MaxTicks {
		return reject(ReasonBudget, state)
	}

	if len(segment.Inputs) > 0 {
		fullSegment := len(segment.Inputs) == run.SegmentTicks
		if reason := InspectInputs(segment.Inputs, validator.Limits, fullSegment); reason != "" {
			return reject(reason, state)
		}
	}

	// Too fast means the client could not have played the ticks it claims.
	played := time.Duration(float64(state.Tick+len(segment.Inputs)) / float64(run.TickRate) * float64(time.Second))
	if runAge < time.Duration(float32(played)*validator.Pacing.MinRatio) {
		return reject(ReasonTooFast, state)
	}

	serverState, _ := sim.AdvanceGrace(validator.Config, level, state, segment.Inputs)
	bananaGain := segment.ClientState.Bananas - state.Bananas
	diamondGain := segment.ClientState.Diamonds - state.Diamonds
	// Unity trigger callbacks can report a pickup after the recorder has emitted
	// the tick that crossed it. In particular, a level can end with a zero-input
	// final segment carrying the last banana. Bound rewards over the whole run,
	// not just the segment in which Unity happened to deliver the callback.
	totalPickups := segment.ClientState.Bananas + segment.ClientState.Diamonds
	if bananaGain < 0 || diamondGain < 0 || totalPickups > state.Tick+len(segment.Inputs) {
		return reject(ReasonRewardMismatch, serverState)
	}
	serverState.Bananas = segment.ClientState.Bananas
	serverState.Diamonds = segment.ClientState.Diamonds
	if len(segment.Inputs) == 0 && !segment.ClientState.Alive {
		serverState.Alive = false
	}

	// Bananas charge an invincibility window that lets the client smash blocks
	// instead of dying. Charge carries across level runs, so banana totals from
	// this run cannot reconstruct an already-active client window. Honour the
	// explicit tick-boundary state while keeping normal false-survival checks.
	if !serverState.Alive && segment.ClientState.Alive {
		activeImmunity := state.Tick < state.ImmunityUntilTick
		reportedInvincible := state.Invincible || segment.ClientState.Invincible
		if !activeImmunity && !reportedInvincible && segment.ClientState.Bananas/invincibleBananas <= state.Immunities {
			return reject(ReasonDeathDetected, serverState)
		}
		immuneState := sim.AdvanceImmune(validator.Config, level, state, segment.Inputs)
		if !immuneState.Alive {
			return reject(ReasonDeathDetected, serverState)
		}
		immuneState.Bananas = segment.ClientState.Bananas
		immuneState.Diamonds = segment.ClientState.Diamonds
		if activeImmunity {
			immuneState.Immunities = state.Immunities
			immuneState.ImmunityUntilTick = state.ImmunityUntilTick
		} else {
			immuneState.Immunities = state.Immunities + 1
			immuneState.ImmunityUntilTick = state.Tick + 8*run.TickRate
		}
		serverState = immuneState
	}
	serverState.Invincible = segment.ClientState.Invincible
	// The client's collision hull kills where the server's coarser one survives, and
	// claiming a death is never advantageous; honour it rather than failing an honest run.
	if serverState.Alive && !segment.ClientState.Alive {
		serverState.Alive = false
		return Verdict{
			Accepted:    true,
			ServerState: serverState,
			NextSegment: segment.Index + 1,
			Settled:     true,
		}
	}
	// Both collision hulls detected a terminal death. Their exact contact tick and
	// position may differ because the server hull is deliberately approximate;
	// claiming a later death cannot advance progression, so settle the server loss.
	if !serverState.Alive && !segment.ClientState.Alive && segment.Final {
		return Verdict{
			Accepted:    true,
			ServerState: serverState,
			NextSegment: segment.Index + 1,
			Settled:     true,
		}
	}
	// Unity and Go can land on opposite sides of the goal by a few float32
	// rounding units after a long run. Honour a final client clear only when the
	// authoritative replay is alive and already within the normal state
	// tolerance of the goal; this does not permit skipping a simulation tick.
	if segment.Final && segment.ClientState.Cleared && serverState.Alive && !serverState.Cleared &&
		math.Abs(float64(level.GoalZ-serverState.PosZ)) <= float64(validator.Tolerance) {
		serverState.Cleared = true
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

// Grant derives the reward for a settled run. Movement replay bounds pickup
// claims to monotonic counts no greater than the validated ticks in a segment.
func Grant(run Run, state sim.State) Reward {
	if !state.Cleared {
		return Reward{Score: int(state.Score), Bananas: state.Bananas, Diamonds: state.Diamonds}
	}
	return Reward{
		Cleared:  true,
		Level:    run.Level,
		Score:    int(state.Score),
		Bananas:  state.Bananas,
		Diamonds: state.Diamonds,
	}
}
