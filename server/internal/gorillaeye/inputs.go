// Package gorillaeye validates gameplay in flight: the client posts fixed-size
// input segments as it plays, and each one is replayed server side before the
// next is accepted.
package gorillaeye

import (
	"encoding/base64"
	"errors"
	"fmt"

	"fg-api/internal/sim"
)

// Reason codes are part of the client contract; do not reword them.
const (
	ReasonReplayMismatch = "replay_mismatch"
	ReasonDeathDetected  = "death_detected"
	ReasonInputFlood     = "input_flood"
	ReasonTooFast        = "too_fast"
	ReasonExpired        = "expired"
	ReasonRewardMismatch = "reward_mismatch"
	ReasonOutOfOrder     = "segment_out_of_order"
	ReasonConflict       = "segment_conflict"
	ReasonBudget         = "run_budget_exceeded"
	ReasonStateLost      = "run_state_lost"
	ReasonConfigChanged  = "run_config_changed"
	ReasonBadInputs      = "invalid_inputs"
)

var ErrInputsTooLong = errors.New("gorillaeye: input run exceeds the segment length")

// DecodeInputs expands the client's RLE+base64 trace. Each pair is a count
// byte (1..255) followed by the signed lane value, so a 300-tick segment of
// held input costs four bytes instead of three hundred.
func DecodeInputs(encoded string, segmentTicks int) ([]sim.QuantizedInput, error) {
	if segmentTicks <= 0 {
		return nil, ErrInputsTooLong
	}
	raw, err := base64.RawStdEncoding.DecodeString(encoded)
	if err != nil {
		return nil, fmt.Errorf("gorillaeye: decode inputs: %w", err)
	}
	if len(raw)%2 != 0 {
		return nil, errors.New("gorillaeye: input trace must be count/value pairs")
	}
	inputs := make([]sim.QuantizedInput, 0, segmentTicks)
	for index := 0; index < len(raw); index += 2 {
		count := int(raw[index])
		if count == 0 {
			return nil, errors.New("gorillaeye: input run length must be positive")
		}
		value := int8(raw[index+1])
		if value < -100 || value > 100 {
			return nil, errors.New("gorillaeye: input value out of range")
		}
		if len(inputs)+count > segmentTicks {
			return nil, ErrInputsTooLong
		}
		for repeat := 0; repeat < count; repeat++ {
			inputs = append(inputs, sim.QuantizedInput(value))
		}
	}
	if len(inputs) == 0 {
		return nil, errors.New("gorillaeye: empty input trace")
	}
	return inputs, nil
}

// EncodeInputs is the inverse of DecodeInputs, used by tests and tooling.
func EncodeInputs(inputs []sim.QuantizedInput) string {
	var raw []byte
	for index := 0; index < len(inputs); {
		value := inputs[index]
		count := 1
		for index+count < len(inputs) && inputs[index+count] == value && count < 255 {
			count++
		}
		raw = append(raw, byte(count), byte(value))
		index += count
	}
	return base64.RawStdEncoding.EncodeToString(raw)
}

// HeuristicLimits bound what a human input trace can look like. They are
// deliberately loose: the replay proves the run is survivable, these only
// catch traces no hand produced.
type HeuristicLimits struct {
	MinDistinctValues int     // a whole segment on one exact value is suspicious
	MaxChangeRate     float32 // fraction of ticks that may change value
	MinHoldTicks      int     // shortest run length a human sustains
}

func DefaultHeuristicLimits() HeuristicLimits {
	return HeuristicLimits{MinDistinctValues: 2, MaxChangeRate: 0.5, MinHoldTicks: 2}
}

// InspectInputs reports why a trace looks synthetic, or "" when it passes.
// A short final segment is exempt from the distinct-value floor: legitimately
// finishing a level can take only a handful of held ticks.
func InspectInputs(inputs []sim.QuantizedInput, limits HeuristicLimits, fullSegment bool) string {
	if len(inputs) == 0 {
		return ReasonBadInputs
	}

	distinct := map[sim.QuantizedInput]struct{}{}
	changes := 0
	shortestHold := len(inputs)
	currentHold := 1
	for index, input := range inputs {
		distinct[input] = struct{}{}
		if index == 0 {
			continue
		}
		if input != inputs[index-1] {
			changes++
			if currentHold < shortestHold {
				shortestHold = currentHold
			}
			currentHold = 1
			continue
		}
		currentHold++
	}

	if fullSegment && len(distinct) < limits.MinDistinctValues {
		return ReasonInputFlood
	}
	if float32(changes)/float32(len(inputs)) > limits.MaxChangeRate {
		return ReasonInputFlood
	}
	// Only judge hold length once the trace actually contains a change.
	if changes > 0 && shortestHold < limits.MinHoldTicks {
		return ReasonInputFlood
	}
	return ""
}
