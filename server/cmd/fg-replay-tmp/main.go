// Temporary diagnostic tool for the level-86 death_detected investigation.
// Replays one FGREPLAY payload against sim-v1.json and reports the outcome.
// Delete after use (see repo memory handoff-level86-death-detected).
package main

import (
	"encoding/json"
	"fmt"
	"os"
	"strconv"

	"fg-api/internal/gorillaeye"
	"fg-api/internal/sim"
)

type replayPayload struct {
	RunID     string  `json:"run_id"`
	Seed      string  `json:"seed"`
	Level     int     `json:"level"`
	Segment   int     `json:"segment"`
	Ticks     int     `json:"ticks"`
	Inputs    string  `json:"inputs"`
	ClientPos struct {
		Tick  int     `json:"tick"`
		PosX  float32 `json:"pos_x"`
		PosZ  float32 `json:"pos_z"`
		Alive bool    `json:"alive"`
	} `json:"client"`
}

func main() {
	if len(os.Args) != 3 {
		fmt.Fprintln(os.Stderr, "usage: fg-replay-tmp <sim-config.json> <fgreplay-payload.json>")
		os.Exit(2)
	}

	rawConfig, err := os.Open(os.Args[1])
	if err != nil {
		fmt.Fprintln(os.Stderr, "open config:", err)
		os.Exit(1)
	}
	defer rawConfig.Close()
	config, err := sim.LoadConfig(rawConfig)
	if err != nil {
		fmt.Fprintln(os.Stderr, "load config:", err)
		os.Exit(1)
	}

	rawPayload, err := os.ReadFile(os.Args[2])
	if err != nil {
		fmt.Fprintln(os.Stderr, "read payload:", err)
		os.Exit(1)
	}
	var payload replayPayload
	if err := json.Unmarshal(rawPayload, &payload); err != nil {
		fmt.Fprintln(os.Stderr, "decode payload:", err)
		os.Exit(1)
	}

	seed, err := strconv.ParseUint(payload.Seed, 10, 64)
	if err != nil {
		fmt.Fprintln(os.Stderr, "parse seed:", err)
		os.Exit(1)
	}
	level, err := sim.GenerateLevel(config, seed, payload.Level)
	if err != nil {
		fmt.Fprintln(os.Stderr, "generate level:", err)
		os.Exit(1)
	}
	ticks := payload.Ticks
	if ticks == 0 {
		ticks = 1 << 20
	}
	inputs, err := gorillaeye.DecodeInputs(payload.Inputs, ticks)
	if err != nil {
		fmt.Fprintln(os.Stderr, "decode inputs:", err)
		os.Exit(1)
	}

	fmt.Printf("run=%s seed=%s level=%d goalZ=%.3f inputs=%d\n",
		payload.RunID, payload.Seed, payload.Level, level.GoalZ, len(inputs))

	state := sim.NewState(config, level)
	for _, input := range inputs {
		next, grace := sim.StepGrace(config, level, state, input)
		state = next
		if grace {
			fmt.Printf("  tick %d: mid-tween MoveBlock overlap (grace)\n", state.Tick)
		}
		if !state.Alive || state.Cleared {
			break
		}
	}

	outcome := "alive"
	switch {
	case state.Cleared:
		outcome = "cleared"
	case !state.Alive:
		outcome = "DIED"
	}
	fmt.Printf("server: %s tick=%d posX=%.3f posZ=%.3f\n", outcome, state.Tick, state.PosX, state.PosZ)
	fmt.Printf("client: alive=%v tick=%d posX=%.3f posZ=%.3f\n",
		payload.ClientPos.Alive, payload.ClientPos.Tick, payload.ClientPos.PosX, payload.ClientPos.PosZ)

	if !state.Alive {
		// Report nearby lethal bands around the death point.
		for _, obstacle := range level.Obstacles {
			if obstacle.PartIndex < 0 {
				continue
			}
			part := config.SeedParts[obstacle.PartIndex]
			for _, band := range part.Bands {
				start := obstacle.PosZ + band.ZOffset
				end := start + band.ZDepth
				if end < state.PosZ-2 || start > state.PosZ+2 {
					continue
				}
				fmt.Printf("  band %s x[%.2f,%.2f] y[%.2f,%.2f] z[%.2f,%.2f] motion=%s\n",
					part.ID, band.MinX, band.MaxX, band.MinY, band.MaxY, start, end, band.Motion.Kind)
			}
		}
		os.Exit(1)
	}
}
