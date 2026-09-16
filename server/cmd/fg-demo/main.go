// fg-demo plays real levels against a live server over fg.v2, proving a normal
// player can progress: it clears consecutive levels and fails on any rejection.
package main

import (
	"context"
	"crypto/rand"
	"encoding/hex"
	"flag"
	"fmt"
	"log"
	"os"
	"strconv"
	"time"

	"fg-api/internal/gorillaeye"
	"fg-api/internal/sim"
	"fg-api/internal/wsclient"
)

type tokenPair struct {
	AccessToken  string `json:"access_token"`
	RefreshToken string `json:"refresh_token"`
	ExpiresIn    int    `json:"expires_in"`
}

type startedRun struct {
	RunID        string `json:"run_id"`
	Seed         string `json:"seed"`
	Level        int    `json:"level"`
	TickRate     int    `json:"tick_rate"`
	SegmentTicks int    `json:"segment_ticks"`
	MaxSegments  int    `json:"max_segments"`
}

type segmentReply struct {
	Accepted    bool      `json:"accepted"`
	Reason      string    `json:"reason"`
	Settled     bool      `json:"settled"`
	NextIndex   int       `json:"next_index"`
	ServerState sim.State `json:"server_state"`
	Reward      struct {
		Cleared bool `json:"cleared"`
		Level   int  `json:"level"`
		Score   int  `json:"score"`
		Bananas int  `json:"bananas"`
	} `json:"reward"`
	Player struct {
		ClearedLevel int `json:"cleared_level"`
	} `json:"player"`
}

func main() {
	socketURL := flag.String("socket", "ws://127.0.0.1:8787/socket", "fg.v2 socket URL")
	configPath := flag.String("config", "config/sim-v1.json", "shipped sim config")
	levels := flag.Int("levels", 10, "consecutive levels to clear")
	pace := flag.Bool("pace", true, "sleep each segment's wall-clock duration")
	flag.Parse()

	if err := run(*socketURL, *configPath, *levels, *pace); err != nil {
		log.Fatalf("FAIL: %v", err)
	}
}

func run(socketURL, configPath string, levels int, pace bool) error {
	file, err := os.Open(configPath)
	if err != nil {
		return err
	}
	defer file.Close()
	config, err := sim.LoadConfig(file)
	if err != nil {
		return err
	}

	ctx, cancel := context.WithTimeout(context.Background(), 30*time.Minute)
	defer cancel()

	client, _, err := wsclient.Dial(ctx, socketURL, nil)
	if err != nil {
		return fmt.Errorf("dial: %w", err)
	}
	defer client.CloseNow()

	if err := client.Call(ctx, "hello", map[string]any{}, &map[string]any{}); err != nil {
		return err
	}
	device := make([]byte, 32)
	if _, err := rand.Read(device); err != nil {
		return err
	}
	var anonymous struct {
		Account struct {
			ID string `json:"id"`
		} `json:"account"`
		Tokens tokenPair `json:"tokens"`
	}
	if err := client.Call(ctx, "auth.anonymous",
		map[string]any{"device_key": hex.EncodeToString(device)}, &anonymous); err != nil {
		return err
	}
	if anonymous.Tokens.AccessToken == "" {
		return fmt.Errorf("anonymous auth returned no token")
	}
	client.SetToken(anonymous.Tokens.AccessToken)
	session := anonymous.Tokens
	renewAt := time.Now().Add(time.Duration(session.ExpiresIn) * time.Second / 2)
	log.Printf("account %s", anonymous.Account.ID)

	for level := 1; level <= levels; level++ {
		if time.Now().After(renewAt) {
			var refreshed struct {
				Tokens tokenPair `json:"tokens"`
			}
			if err := client.Call(ctx, "auth.refresh",
				map[string]any{"refresh_token": session.RefreshToken}, &refreshed); err != nil {
				return fmt.Errorf("refresh before level %d: %w", level, err)
			}
			if refreshed.Tokens.AccessToken == "" {
				return fmt.Errorf("refresh before level %d returned no token", level)
			}
			client.SetToken(refreshed.Tokens.AccessToken)
			session = refreshed.Tokens
			renewAt = time.Now().Add(time.Duration(session.ExpiresIn) * time.Second / 2)
			log.Printf("refreshed access token before level %d", level)
		}
		cleared, err := playLevel(ctx, client, config, level, pace)
		if err != nil {
			return fmt.Errorf("level %d: %w", level, err)
		}
		if cleared != level {
			return fmt.Errorf("level %d: server reports cleared_level %d", level, cleared)
		}
		log.Printf("level %d cleared; cleared_level=%d", level, cleared)
	}
	fmt.Printf("DEMO OK: cleared %d consecutive levels with no failures\n", levels)
	return nil
}

func playLevel(ctx context.Context, client *wsclient.Client, config sim.Config, want int, pace bool) (int, error) {
	var started startedRun
	if err := client.Call(ctx, "run.start",
		map[string]any{"mode": "level", "level": want}, &started); err != nil {
		return 0, err
	}
	if started.Level != want {
		return 0, fmt.Errorf("server issued level %d", started.Level)
	}
	seed, err := strconv.ParseUint(started.Seed, 10, 64)
	if err != nil {
		return 0, err
	}
	level, err := sim.GenerateLevel(config, seed, started.Level)
	if err != nil {
		return 0, err
	}
	final, trace := sim.ClearingTrace(config, level)
	if !final.Cleared {
		return 0, fmt.Errorf("no clearing trace exists: posZ=%.2f goalZ=%.2f", final.PosZ, level.GoalZ)
	}

	state := sim.NewState(config, level)
	segmentDuration := time.Duration(started.SegmentTicks) * time.Second / time.Duration(config.TickRate)
	for index := 0; len(trace) > 0; index++ {
		size := started.SegmentTicks
		if size > len(trace) {
			size = len(trace)
		}
		inputs := trace[:size]
		trace = trace[size:]
		for _, input := range inputs {
			state = sim.Step(config, level, state, input)
		}
		if pace {
			time.Sleep(segmentDuration * time.Duration(len(inputs)) / time.Duration(started.SegmentTicks))
		}
		encodedInputs, err := gorillaeye.EncodeInputsAdaptive(inputs)
		if err != nil {
			return 0, fmt.Errorf("encode segment %d: %w", index, err)
		}
		var reply segmentReply
		if err := client.Call(ctx, "run.segment", map[string]any{
			"run_id": started.RunID, "index": index,
			"inputs":       encodedInputs,
			"client_state": state, "final": len(trace) == 0,
		}, &reply); err != nil {
			return 0, fmt.Errorf("segment %d: %w", index, err)
		}
		if !reply.Accepted {
			return 0, fmt.Errorf("segment %d rejected: %s", index, reply.Reason)
		}
		if len(trace) == 0 {
			if !reply.Settled || !reply.Reward.Cleared {
				return 0, fmt.Errorf("final segment did not settle as cleared: %+v", reply)
			}
			return reply.Player.ClearedLevel, nil
		}
	}
	return 0, fmt.Errorf("trace exhausted without a final segment")
}
