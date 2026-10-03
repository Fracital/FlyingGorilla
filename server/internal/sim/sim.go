package sim

import "math"

// State is the authoritative simulation state at a tick boundary.
type State struct {
	Tick     int     `json:"tick"`
	PosX     float32 `json:"pos_x"`
	PosZ     float32 `json:"pos_z"`
	Speed    float32 `json:"speed"`
	Score    float32 `json:"score"`
	Bananas  int     `json:"bananas"`
	Diamonds int     `json:"diamonds"`
	Alive    bool    `json:"alive"`
	Cleared  bool    `json:"cleared"`
	// Invincible is the client's active collision-immunity state at this tick.
	// It is reported explicitly because activation can carry across level runs.
	Invincible bool `json:"invincible"`
	// Invincibility windows the server has already honoured this run.
	Immunities int `json:"immunities"`
	// ImmunityUntilTick keeps one client invincibility window alive across
	// GorillaEye segment boundaries. Older cached states decode this as zero.
	ImmunityUntilTick int `json:"immunity_until_tick"`
}

// NewState is the state at tick zero, before any input is applied.
func NewState(config Config, level Level) State {
	return State{
		PosX:  0,
		PosZ:  config.StartPlayerZ,
		Speed: level.StartSpeed,
		Alive: true,
	}
}

// QuantizedInput is the wire form of one tick of input: the lane target scaled
// to -100..100 so the trace is compact and exactly reproducible.
type QuantizedInput int8

func (input QuantizedInput) axis() float32 {
	value := float32(input) / 100
	return clamp(value, -1, 1)
}

// Step advances one fixed tick. It mirrors PlayerController.Update with a
// constant 1/TickRate delta and the explicit lane collision test that replaces
// the client's trigger volumes.
func Step(config Config, level Level, state State, input QuantizedInput) State {
	next, _ := StepGrace(config, level, state, input)
	return next
}

// StepGrace also reports that the player overlapped a block mid-transition,
// where an honest client may legitimately disagree about death.
func StepGrace(config Config, level Level, state State, input QuantizedInput) (State, bool) {
	return stepGrace(config, level, state, input, false)
}

// stepGrace optionally ignores obstacles, modelling the client's invincibility
// window, whose start the server cannot time from inputs alone.
func stepGrace(config Config, level Level, state State, input QuantizedInput, immune bool) (State, bool) {
	if !state.Alive || state.Cleared {
		return state, false
	}

	delta := 1 / float32(config.TickRate)
	target := input.axis() * 2

	rate := clamp(config.ObstacleInterval*state.Speed/14, 25, 50)
	if state.PosX > target {
		state.PosX += rate * delta * -0.7
		if state.PosX < target {
			state.PosX = target
		}
	} else if state.PosX < target {
		state.PosX += rate * delta * 0.7
		if state.PosX > target {
			state.PosX = target
		}
	}

	// Level mode ignores distance: CalcPlayerSpeed clamps the start speed.
	state.Speed = clamp(level.StartSpeed, 0, 50)
	state.Score += delta * state.Speed * 0.1

	previous := state.PosZ
	state.PosZ = previous + config.ObstacleInterval*(state.Speed*delta)/14
	state.Tick++

	hit, grace := collides(config, level, previous, state.PosZ, state.PosX)
	if hit && !immune {
		state.Alive = false
		return state, false
	}
	if state.PosZ >= level.GoalZ {
		state.Cleared = true
	}
	return state, grace
}

type bandBox struct{ minX, maxX, minY, maxY float32 }

// poseAt resolves a band's X/Y extent at an approach distance. The second
// result marks a MoveBlock mid-tween, whose exact phase the server cannot
// reproduce from inputs alone.
func poseAt(band Band, relZ, closingSpeed float32, staticMoveBlocks bool) (bandBox, bool) {
	box := bandBox{band.MinX, band.MaxX, band.MinY, band.MaxY}
	switch band.Motion.Kind {
	case MotionHammer:
		degrees := math.Sin((float64(band.Motion.Direction)/180+float64(relZ)*0.05+0.5)*math.Pi) * 90
		radians := degrees * math.Pi / 180
		cosine := float32(math.Cos(radians))
		sine := float32(math.Sin(radians))
		centerX := (band.MinX + band.MaxX) / 2
		centerY := (band.MinY + band.MaxY) / 2
		offsetX := centerX - band.Motion.PivotX
		offsetY := centerY - band.Motion.PivotY
		movedX := band.Motion.PivotX + offsetX*cosine - offsetY*sine
		movedY := band.Motion.PivotY + offsetX*sine + offsetY*cosine
		// Rotating the band and re-bounding it would inflate the lethal area, so
		// use the rotation-invariant inscribed square of the band instead.
		half := minOf(band.MaxX-band.MinX, band.MaxY-band.MinY) / 2 * 0.70710678
		return bandBox{movedX - half, movedX + half, movedY - half, movedY + half}, false
	case MotionNobiru:
		lift := clamp(15-absOf(relZ), 0, 4)
		box.minY += lift
		box.maxY += lift
		return box, false
	case MotionMoveBlock:
		if staticMoveBlocks || relZ >= 15 {
			return box, false
		}
		moved := bandBox{
			box.minX + band.Motion.MoveDX,
			box.maxX + band.Motion.MoveDX,
			box.minY + band.Motion.MoveDY,
			box.maxY + band.Motion.MoveDY,
		}
		// The 0.2s tween, expressed as the distance the player closes during it.
		travel := closingSpeed * 0.2
		if travel <= 0 || relZ <= 15-travel {
			return moved, false
		}
		return bandBox{
			minOf(box.minX, moved.minX),
			maxOf(box.maxX, moved.maxX),
			minOf(box.minY, moved.minY),
			maxOf(box.maxY, moved.maxY),
		}, true
	}
	return box, false
}

// playerHull returns the inscribed boxes making up the player. Older configs
// carry only the scalar hull, which is treated as a single box.
func playerHull(config Config) []PlayerBox {
	if len(config.PlayerBoxes) > 0 {
		return config.PlayerBoxes
	}
	return []PlayerBox{{
		MinX: -config.PlayerHalfWidth,
		MaxX: config.PlayerHalfWidth,
		MinY: config.PlayerMinY,
		MaxY: config.PlayerMaxY,
		MinZ: config.PlayerMinZ,
		MaxZ: config.PlayerMaxZ,
	}}
}

// overlapsZ matches Unity, which tests colliders once per frame at the player's
// current Z. Sweeping the trailing face would keep the player lethal for a tick
// after it has cleared a band, so fromZ only catches bands skipped outright.
func overlapsZ(fromZ, toZ, minZ, maxZ, bandStart, bandEnd float32) bool {
	if toZ+maxZ >= bandStart && toZ+minZ <= bandEnd {
		return true
	}
	return fromZ+maxZ < bandStart && toZ+minZ > bandEnd
}

// collides tests the swept Z interval so a fast tick cannot tunnel through a
// band. The second result means the only overlap was a mid-tween block.
func collides(config Config, level Level, fromZ, toZ, posX float32) (bool, bool) {
	hull := playerHull(config)
	hullMinZ, hullMaxZ := hull[0].MinZ, hull[0].MaxZ
	for _, part := range hull[1:] {
		hullMinZ = minOf(hullMinZ, part.MinZ)
		hullMaxZ = maxOf(hullMaxZ, part.MaxZ)
	}
	closingSpeed := config.ObstacleInterval * clamp(level.StartSpeed, 0, 50) / 14
	grace := false
	for _, obstacle := range level.Obstacles {
		if obstacle.IsGoal || obstacle.PartIndex < 0 || obstacle.PartIndex >= len(config.SeedParts) {
			continue
		}
		relZ := obstacle.PosZ - toZ
		for _, band := range config.SeedParts[obstacle.PartIndex].Bands {
			bandStart := obstacle.PosZ + band.ZOffset
			bandEnd := bandStart + band.ZDepth
			if !overlapsZ(fromZ, toZ, hullMinZ, hullMaxZ, bandStart, bandEnd) {
				continue
			}
			box, uncertain := poseAt(band, relZ, closingSpeed, level.StaticMoveBlocks)
			for _, part := range hull {
				if !overlapsZ(fromZ, toZ, part.MinZ, part.MaxZ, bandStart, bandEnd) {
					continue
				}
				if posX+part.MaxX < box.minX || posX+part.MinX > box.maxX {
					continue
				}
				if part.MaxY < box.minY || part.MinY > box.maxY {
					continue
				}
				if uncertain {
					grace = true
					continue
				}
				return true, false
			}
		}
	}
	return false, grace
}

func minOf(a, b float32) float32 {
	if a < b {
		return a
	}
	return b
}

func maxOf(a, b float32) float32 {
	if a > b {
		return a
	}
	return b
}

func absOf(value float32) float32 {
	if value < 0 {
		return -value
	}
	return value
}

// Advance replays a run of inputs, stopping early on death or clear.
func Advance(config Config, level Level, state State, inputs []QuantizedInput) State {
	next, _ := AdvanceGrace(config, level, state, inputs)
	return next
}

// AdvanceGrace also reports whether any tick touched a mid-tween block.
func AdvanceGrace(config Config, level Level, state State, inputs []QuantizedInput) (State, bool) {
	grace := false
	for _, input := range inputs {
		next, tickGrace := StepGrace(config, level, state, input)
		state = next
		if tickGrace {
			grace = true
		}
		if !state.Alive || state.Cleared {
			break
		}
	}
	return state, grace
}

// AdvanceImmune replays inputs with obstacles ignored, modelling a client
// invincibility window that smashes blocks instead of dying.
func AdvanceImmune(config Config, level Level, state State, inputs []QuantizedInput) State {
	for _, input := range inputs {
		next, _ := stepGrace(config, level, state, input, true)
		state = next
		if !state.Alive || state.Cleared {
			break
		}
	}
	return state
}

// MaxTicks bounds how long a level may legitimately take, from its goal
// distance at the slowest speed the level can run at.
func MaxTicks(config Config, level Level) int {
	if level.StartSpeed <= 0 {
		return 0
	}
	perTick := config.ObstacleInterval * (level.StartSpeed / float32(config.TickRate)) / 14
	if perTick <= 0 {
		return 0
	}
	distance := level.GoalZ - config.StartPlayerZ
	// A 25% margin absorbs rounding without admitting an implausibly long run.
	return int(math.Ceil(float64(distance/perTick)*1.25)) + config.TickRate
}

// Matches reports whether a client-reported movement state agrees with the
// server's. Collectible prefab RNG is not modeled yet, so pickup counters are
// deliberately excluded and cannot contribute to a server reward. Score is
// excluded too: obstacle smashes and a client-only boost rate make it
// unreproducible, and the server grants rewards from its own replay anyway.
func Matches(server, client State, tolerance float32) bool {
	if server.Tick != client.Tick || server.Alive != client.Alive || server.Cleared != client.Cleared {
		return false
	}
	return near(server.PosX, client.PosX, tolerance) &&
		near(server.PosZ, client.PosZ, tolerance) &&
		near(server.Speed, client.Speed, tolerance)
}

func near(a, b, tolerance float32) bool {
	difference := a - b
	if difference < 0 {
		difference = -difference
	}
	return difference <= tolerance
}
