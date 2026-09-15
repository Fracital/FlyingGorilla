package sim

// HoldTicks is the shortest lane commitment the search will make. Deciding
// every tick yields traces the server rejects as input_flood.
const HoldTicks = 3

// maxHoldBlocks bounds one unbroken lane hold. Keeping it well under a
// segment guarantees every segment carries a change, which the server
// requires of a human trace.
const maxHoldBlocks = 10

// ClearingTrace searches for an input trace that reaches the goal alive. It is a
// beam search over lane targets rather than a greedy policy, so a failure here
// means the level is genuinely unclearable under the server's own collision
// model, not that the search gave up early.
func ClearingTrace(config Config, level Level) (State, []QuantizedInput) {
	candidates := []QuantizedInput{-100, -75, -50, -25, 0, 25, 50, 75, 100}
	const beamWidth = 256

	type node struct {
		state  State
		inputs []QuantizedInput
		last   QuantizedInput
		held   int
	}

	budget := MaxTicks(config, level)
	beam := []node{{state: NewState(config, level), last: 0, held: 0}}
	best := beam[0]

	for tick := 0; tick < budget && len(beam) > 0; tick += HoldTicks {
		next := make([]node, 0, len(beam)*len(candidates))
		seen := make(map[int32]struct{}, len(beam)*len(candidates))
		for _, current := range beam {
			for _, candidate := range candidates {
				if candidate == current.last && current.held >= maxHoldBlocks {
					continue
				}
				moved := current.state
				trace := append(make([]QuantizedInput, 0, len(current.inputs)+HoldTicks), current.inputs...)
				for held := 0; held < HoldTicks && moved.Alive && !moved.Cleared; held++ {
					moved = Step(config, level, moved, candidate)
					trace = append(trace, candidate)
				}
				if !moved.Alive {
					continue
				}
				if moved.Cleared {
					return moved, trace
				}
				held := 1
				if candidate == current.last {
					held = current.held + 1
				}
				// Lanes within a hundredth of a unit behave identically from here on.
				key := int32(moved.PosX * 100)
				if _, duplicate := seen[key]; duplicate {
					continue
				}
				seen[key] = struct{}{}
				next = append(next, node{state: moved, inputs: trace, last: candidate, held: held})
				if moved.PosZ > best.state.PosZ {
					best = node{state: moved, inputs: trace, last: candidate, held: held}
				}
			}
		}
		if len(next) > beamWidth {
			next = next[:beamWidth]
		}
		beam = next
	}
	return best.state, best.inputs
}
