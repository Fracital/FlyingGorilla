// Package gorillaeye validates gameplay in flight: the client posts fixed-size
// input segments as it plays, and each one is replayed server side before the
// next is accepted.
package gorillaeye

import (
	"encoding/base64"
	"errors"
	"fmt"
	"strings"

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

const adaptiveInputsPrefix = "~"

// DecodeInputs expands the client's RLE+base64 trace. Each pair is a count
// byte (1..255) followed by the signed lane value, so a 300-tick segment of
// held input costs four bytes instead of three hundred.
func DecodeInputs(encoded string, segmentTicks int) ([]sim.QuantizedInput, error) {
	if segmentTicks <= 0 {
		return nil, ErrInputsTooLong
	}
	if strings.HasPrefix(encoded, adaptiveInputsPrefix) {
		raw, err := base64.RawStdEncoding.DecodeString(strings.TrimPrefix(encoded, adaptiveInputsPrefix))
		if err != nil {
			return nil, fmt.Errorf("gorillaeye: decode binary inputs: %w", err)
		}
		return DecodeBinaryInputs(raw, segmentTicks)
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
	raw := make([]byte, rlePayloadSize(inputs))
	encodeRLEPayload(raw, inputs)
	return base64.RawStdEncoding.EncodeToString(raw)
}

// EncodeInputsAdaptive preserves compact legacy RLE for long holds and uses
// the bounded binary representation only when it produces a shorter string.
func EncodeInputsAdaptive(inputs []sim.QuantizedInput) (string, error) {
	if len(inputs) == 0 {
		return "", ErrBinaryInputsEmpty
	}
	legacyLength := base64.RawStdEncoding.EncodedLen(rlePayloadSize(inputs))
	_, binaryLength := selectBinaryInputCodec(inputs)
	adaptiveLength := len(adaptiveInputsPrefix) + base64.RawStdEncoding.EncodedLen(binaryLength)
	if adaptiveLength < legacyLength {
		binaryInputs, err := EncodeBinaryInputs(inputs)
		if err != nil {
			return "", err
		}
		return adaptiveInputsPrefix + base64.RawStdEncoding.EncodeToString(binaryInputs), nil
	}
	return EncodeInputs(inputs), nil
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
	return HeuristicLimits{MinDistinctValues: 2, MaxChangeRate: 0.5, MinHoldTicks: 1}
}

// InspectInputs reports why a trace looks synthetic, or "" when it passes.
// Holding one value for a whole segment is ordinary play, so only change rate
// is judged; the replay already proves the run is survivable.
func InspectInputs(inputs []sim.QuantizedInput, limits HeuristicLimits, fullSegment bool) string {
	if len(inputs) == 0 {
		return ReasonBadInputs
	}

	distinct := make(map[sim.QuantizedInput]struct{}, limits.MinDistinctValues)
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
	if changes > 0 && limits.MinHoldTicks > 1 && shortestHold < limits.MinHoldTicks {
		return ReasonInputFlood
	}
	return ""
}
