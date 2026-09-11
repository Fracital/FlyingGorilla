// Package sim is the server-side mirror of the Unity gameplay simulation.
// Every formula here is transcribed from PlayerController.Update and
// ChunkController; changing one without changing the other desyncs GorillaEye.
package sim

import (
	"crypto/sha256"
	"encoding/binary"
	"errors"
	"math"
)

// Motion kinds mirror the three animated obstacle scripts in the client.
const (
	MotionStatic    = ""
	MotionHammer    = "hammer"
	MotionNobiru    = "nobiru"
	MotionMoveBlock = "moveblock"
)

// Motion describes how a band moves as the player approaches. Every kind is a
// pure function of (partZ - playerZ), so the server reproduces it exactly.
type Motion struct {
	Kind string `json:"kind"`
	// Hammer swings about this local pivot on the Z axis.
	PivotX    float32 `json:"pivot_x"`
	PivotY    float32 `json:"pivot_y"`
	Direction float32 `json:"direction"`
	// MoveBlock tweens to (chunk origin + up*2), so this is the resolved
	// rest-pose-to-target delta rather than the raw up vector.
	MoveDX float32 `json:"move_dx"`
	MoveDY float32 `json:"move_dy"`
}

// Band is a lethal region of an obstacle part, relative to the part's origin.
// X/Y bounds are the rest pose; Motion moves them.
type Band struct {
	ZOffset float32 `json:"z_offset"`
	ZDepth  float32 `json:"z_depth"`
	MinX    float32 `json:"min_x"`
	MaxX    float32 `json:"max_x"`
	MinY    float32 `json:"min_y"`
	MaxY    float32 `json:"max_y"`
	Motion  Motion  `json:"motion"`
}

// Part is one obstacle chunk prefab reduced to what collision needs.
type Part struct {
	ID string `json:"id"`
	// Animated parts move as a function of (partZ - playerZ); their bands are the rest pose.
	Animated bool   `json:"animated"`
	Bands    []Band `json:"bands"`
}

// PlayerBox is one inscribed piece of the player hull, relative to the player
// origin in X/Z and absolute in Y.
type PlayerBox struct {
	MinX float32 `json:"min_x"`
	MaxX float32 `json:"max_x"`
	MinY float32 `json:"min_y"`
	MaxY float32 `json:"max_y"`
	MinZ float32 `json:"min_z"`
	MaxZ float32 `json:"max_z"`
}

// Config is the tuning and asset shape the simulation depends on. It is hashed
// into every run so a client cannot replay against different numbers.
type Config struct {
	TickRate                int     `json:"tick_rate"`
	ObstacleInterval        float32 `json:"obstacle_interval"`
	StartDelayChunkDistance float32 `json:"start_delay_chunk_distance"`
	// Chunks are placed relative to the camera, which does not start at the origin.
	CameraStartZ    float32 `json:"camera_start_z"`
	StartPlayerZ    float32 `json:"start_player_z"`
	PlayerHalfWidth float32 `json:"player_half_width"`
	PlayerMinY      float32 `json:"player_min_y"`
	PlayerMaxY      float32 `json:"player_max_y"`
	// The collider reaches ahead of posZ, so the player is not a point in Z.
	PlayerMinZ float32 `json:"player_min_z"`
	PlayerMaxZ float32 `json:"player_max_z"`
	// Union of inscribed collider boxes. Preferred over the scalar hull above.
	PlayerBoxes     []PlayerBox `json:"player_boxes"`
	BackgroundCount int         `json:"background_count"`
	RiverColorCount int         `json:"river_color_count"`
	LevelModeSpeed  [6]float32  `json:"level_mode_speed"`
	SeedParts       []Part      `json:"seed_parts"`
}

var ErrInvalidConfig = errors.New("sim: invalid config")

func (config Config) Validate() error {
	if config.TickRate <= 0 || config.ObstacleInterval <= 0 || config.PlayerHalfWidth < 0 {
		return ErrInvalidConfig
	}
	if config.PlayerMaxY < config.PlayerMinY {
		return ErrInvalidConfig
	}
	if config.PlayerMaxZ < config.PlayerMinZ {
		return ErrInvalidConfig
	}
	for _, box := range config.PlayerBoxes {
		if box.MaxX < box.MinX || box.MaxY < box.MinY || box.MaxZ < box.MinZ {
			return ErrInvalidConfig
		}
	}
	if config.BackgroundCount < 1 || config.RiverColorCount < 1 || len(config.SeedParts) < 1 {
		return ErrInvalidConfig
	}
	for _, part := range config.SeedParts {
		for _, band := range part.Bands {
			if band.ZDepth <= 0 || band.MaxX < band.MinX || band.MaxY < band.MinY {
				return ErrInvalidConfig
			}
			switch band.Motion.Kind {
			case MotionStatic, MotionHammer, MotionNobiru, MotionMoveBlock:
			default:
				return ErrInvalidConfig
			}
		}
	}
	return nil
}

// Hash identifies the exact numbers a run was issued against.
func (config Config) Hash() []byte {
	hash := sha256.New()
	writeFloat := func(value float32) {
		var buffer [4]byte
		binary.BigEndian.PutUint32(buffer[:], math.Float32bits(value))
		hash.Write(buffer[:])
	}
	writeInt := func(value int) {
		var buffer [8]byte
		binary.BigEndian.PutUint64(buffer[:], uint64(value))
		hash.Write(buffer[:])
	}
	hash.Write([]byte("fg-api/sim-config/v2"))
	writeInt(config.TickRate)
	writeFloat(config.ObstacleInterval)
	writeFloat(config.StartDelayChunkDistance)
	writeFloat(config.CameraStartZ)
	writeFloat(config.StartPlayerZ)
	writeFloat(config.PlayerHalfWidth)
	writeFloat(config.PlayerMinY)
	writeFloat(config.PlayerMaxY)
	writeFloat(config.PlayerMinZ)
	writeFloat(config.PlayerMaxZ)
	writeInt(len(config.PlayerBoxes))
	for _, box := range config.PlayerBoxes {
		writeFloat(box.MinX)
		writeFloat(box.MaxX)
		writeFloat(box.MinY)
		writeFloat(box.MaxY)
		writeFloat(box.MinZ)
		writeFloat(box.MaxZ)
	}
	writeInt(config.BackgroundCount)
	writeInt(config.RiverColorCount)
	for _, speed := range config.LevelModeSpeed {
		writeFloat(speed)
	}
	for _, part := range config.SeedParts {
		hash.Write([]byte(part.ID))
		if part.Animated {
			writeInt(1)
		} else {
			writeInt(0)
		}
		writeInt(len(part.Bands))
		for _, band := range part.Bands {
			writeFloat(band.ZOffset)
			writeFloat(band.ZDepth)
			writeFloat(band.MinX)
			writeFloat(band.MaxX)
			writeFloat(band.MinY)
			writeFloat(band.MaxY)
			hash.Write([]byte(band.Motion.Kind))
			writeFloat(band.Motion.PivotX)
			writeFloat(band.Motion.PivotY)
			writeFloat(band.Motion.Direction)
			writeFloat(band.Motion.MoveDX)
			writeFloat(band.Motion.MoveDY)
		}
	}
	return hash.Sum(nil)
}
