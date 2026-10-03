package api

import (
	"bytes"
	"context"
	"crypto/rand"
	"encoding/hex"
	"encoding/json"
	"errors"
	"log"
	"net/http"
	"strconv"
	"strings"
	"time"

	rediscache "fg-api/internal/cache/redis"
	"fg-api/internal/fgrand"
	"fg-api/internal/gorillaeye"
	"fg-api/internal/runs"
	"fg-api/internal/sim"
)

// segmentBodyLimit is larger than the global cap because a segment carries an
// input trace; it is still far above what 300 run-length-encoded ticks need.
const segmentBodyLimit = 8192

// RunService serves the GorillaEye run lifecycle: the server issues the seed,
// replays every segment the client posts, and settles rewards from its own
// simulation.
type RunService struct {
	Runs      *runs.Store
	Cache     *rediscache.Cache
	Auth      *AuthService
	Config    sim.Config
	Validator gorillaeye.Validator
	Secret    []byte
	RunTTL    time.Duration
}

func (service *RunService) handles(path string) bool {
	return path == "/v2/runs/start" || strings.HasPrefix(path, "/v2/runs/")
}

func (service *RunService) ttl() time.Duration {
	if service.RunTTL > 0 {
		return service.RunTTL
	}
	return time.Hour
}

// seed is stable per account and level, so abandoning and restarting cannot be
// used to farm easier layouts. It never has to be stored or trusted back.
func (service *RunService) seed(accountID string, level int) uint64 {
	return fgrand.Seed(service.Secret, "level", accountID+":"+strconv.Itoa(level))
}

// newRunID is a random UUIDv4; the runs table keys on uuid.
func newRunID() (string, error) {
	var raw [16]byte
	if _, err := rand.Read(raw[:]); err != nil {
		return "", fault(503, "unavailable", "Could not start a run; retry")
	}
	raw[6] = (raw[6] & 0x0f) | 0x40
	raw[8] = (raw[8] & 0x3f) | 0x80
	hex := hex.EncodeToString(raw[:])
	return hex[0:8] + "-" + hex[8:12] + "-" + hex[12:16] + "-" + hex[16:20] + "-" + hex[20:], nil
}

func runStateToSim(state rediscache.RunState) sim.State {
	return sim.State{
		Tick:              state.Tick,
		PosX:              float32(state.PosX),
		PosZ:              float32(state.PosZ),
		Speed:             float32(state.Speed),
		Score:             float32(state.Score),
		Bananas:           state.Bananas,
		Diamonds:          state.Diamonds,
		Immunities:        state.Immunities,
		ImmunityUntilTick: state.ImmunityUntilTick,
		Alive:             state.Alive,
		Cleared:           state.Cleared,
	}
}

func applySimState(state rediscache.RunState, next sim.State) rediscache.RunState {
	state.Tick = next.Tick
	state.PosX = float64(next.PosX)
	state.PosZ = float64(next.PosZ)
	state.Speed = float64(next.Speed)
	state.Score = float64(next.Score)
	state.Bananas = next.Bananas
	state.Diamonds = next.Diamonds
	state.Immunities = next.Immunities
	state.ImmunityUntilTick = next.ImmunityUntilTick
	state.Alive = next.Alive
	state.Cleared = next.Cleared
	return state
}

// applySegment folds a validated segment into the cached run state, advancing
// the simulation and accumulating the tier coefficient for settlement.
func applySegment(state rediscache.RunState, verdict gorillaeye.Verdict) rediscache.RunState {
	next := applySimState(state, verdict.ServerState)
	next.NextSegment = verdict.NextSegment
	next.BananaCoefSum += float64(verdict.BananaCoefGain)
	return next
}

func runFault(err error) error {
	switch {
	case errors.Is(err, runs.ErrNotFound):
		return fault(404, "run_not_found", "Run not found")
	case errors.Is(err, runs.ErrRunOpen):
		return fault(409, "run_already_open", "Finish or abandon your current run first")
	case errors.Is(err, runs.ErrNotOpen):
		return fault(409, "run_settled", "This run is already settled")
	case errors.Is(err, rediscache.ErrRunStateLost):
		return fault(409, gorillaeye.ReasonStateLost, "This run's in-flight state expired; start a new run")
	case errors.Is(err, rediscache.ErrSegmentConflict):
		return fault(409, gorillaeye.ReasonConflict, "This segment index was already submitted with different inputs")
	case errors.Is(err, rediscache.ErrStateConflict):
		return fault(409, gorillaeye.ReasonOutOfOrder, "Another submission advanced this run; resend from the server's next segment")
	}
	return err
}

func (service *RunService) serve(writer http.ResponseWriter, request *http.Request) {
	path := request.URL.Path
	if request.Method != http.MethodPost {
		methodError(writer, "POST")
		return
	}
	principal, err := service.Auth.principal(request)
	if err != nil {
		writeError(writer, err)
		return
	}

	if path == "/v2/runs/start" {
		service.start(writer, request, principal.AccountID)
		return
	}
	runID, remainder, found := strings.Cut(strings.TrimPrefix(path, "/v2/runs/"), "/")
	if !found || remainder != "segments" || runID == "" {
		writeError(writer, fault(404, "not_found", "Unknown endpoint"))
		return
	}
	service.segment(writer, request, principal.AccountID, runID)
}

func (service *RunService) start(writer http.ResponseWriter, request *http.Request, accountID string) {
	ctx := request.Context()
	var body struct {
		Mode  string `json:"mode"`
		Level int    `json:"level"`
	}
	if err := decode(writer, request, &body, "mode", "level"); err != nil {
		writeError(writer, err)
		return
	}
	if body.Mode != "level" {
		writeError(writer, fault(400, "unsupported_mode", "Only level mode is validated right now"))
		return
	}
	if body.Level < 1 || body.Level > 1000000 {
		writeError(writer, fault(400, "invalid_level", "level must be between 1 and 1000000"))
		return
	}
	progress, err := service.Auth.Accounts.Progress(ctx, accountID)
	if err != nil {
		writeError(writer, storeFault(err))
		return
	}
	if body.Level != progress.ClearedLevel+1 {
		writeError(writer, fault(409, "invalid_progression", "Only the next uncleared level can start a ranked run"))
		return
	}
	// Concurrent play is gated by live socket presence, so any leftover row here
	// belongs to a run nobody is playing; retire it instead of blocking.
	if open, openErr := service.Runs.OpenForAccount(ctx, accountID, body.Mode); openErr == nil {
		if err := service.Runs.Settle(ctx, open.ID, "abandoned", "", runs.Reward{}); err != nil {
			writeError(writer, runFault(err))
			return
		}
		if err := service.Cache.DeleteRunState(ctx, open.ID); err != nil {
			writeError(writer, err)
			return
		}
	} else if !errors.Is(openErr, runs.ErrNotFound) {
		writeError(writer, openErr)
		return
	}

	runID, err := newRunID()
	if err != nil {
		writeError(writer, err)
		return
	}
	seed := service.seed(accountID, body.Level)
	level, err := sim.GenerateLevel(service.Config, seed, body.Level)
	if err != nil {
		writeError(writer, fault(500, "level_unavailable", "Level configuration is not usable"))
		return
	}

	segmentTicks := service.Config.TickRate * 5
	maxTicks := sim.MaxTicks(service.Config, level)
	maxSegments := maxTicks/segmentTicks + 1
	expiresAt := time.Now().Add(service.ttl())

	record, err := service.Runs.Issue(ctx, runs.Run{
		ID:           runID,
		AccountID:    accountID,
		Mode:         body.Mode,
		Level:        body.Level,
		TickRate:     service.Config.TickRate,
		SegmentTicks: segmentTicks,
		MaxTicks:     maxTicks,
		MaxSegments:  maxSegments,
		ExpiresAt:    expiresAt,
	}, service.Config.Hash())
	if err != nil {
		writeError(writer, runFault(err))
		return
	}

	start := sim.NewState(service.Config, level)
	state := applySimState(rediscache.RunState{
		RunID:        record.ID,
		AccountID:    accountID,
		Mode:         record.Mode,
		Level:        record.Level,
		Seed:         seed,
		TickRate:     record.TickRate,
		SegmentTicks: record.SegmentTicks,
		MaxTicks:     record.MaxTicks,
		MaxSegments:  record.MaxSegments,
		IssuedAtUnix: record.IssuedAt.Unix(),
	}, start)
	state.LastSegmentAtUnix = record.IssuedAt.Unix()
	if err := service.Cache.CreateRunState(ctx, state, time.Until(expiresAt)); err != nil {
		_ = service.Runs.Settle(ctx, record.ID, "abandoned", "", runs.Reward{})
		writeError(writer, runFault(err))
		return
	}

	log.Printf("FGDEBUG run.start account=%s run=%s level=%d seed=%d segment_ticks=%d max_ticks=%d max_segments=%d",
		accountID, record.ID, record.Level, seed, record.SegmentTicks, record.MaxTicks, record.MaxSegments)

	writeJSON(writer, 200, map[string]any{
		"run_id": record.ID,
		// Decimal string: a uint64 seed must not round-trip through a double.
		"seed":          strconv.FormatUint(seed, 10),
		"mode":          record.Mode,
		"level":         record.Level,
		"tick_rate":     record.TickRate,
		"segment_ticks": record.SegmentTicks,
		"max_ticks":     record.MaxTicks,
		"max_segments":  record.MaxSegments,
		"issued_at":     record.IssuedAt.UTC().Format(time.RFC3339),
		"expires_at":    record.ExpiresAt.UTC().Format(time.RFC3339),
	})
}

func (service *RunService) segment(writer http.ResponseWriter, request *http.Request, accountID, runID string) {
	ctx := request.Context()
	var body struct {
		Index       int       `json:"index"`
		Inputs      string    `json:"inputs"`
		ClientState sim.State `json:"client_state"`
		Final       bool      `json:"final"`
		// BananaPicks carries each collected banana's Z so the server can value
		// its tier. Older clients omit it and pay the base coefficient.
		BananaPicks []float32 `json:"banana_picks"`
	}
	if err := decodeLimited(writer, request, segmentBodyLimit, &body, "index", "inputs", "client_state", "final?", "banana_picks?"); err != nil {
		writeError(writer, err)
		return
	}

	record, err := service.Runs.ByID(ctx, runID)
	if err != nil {
		writeError(writer, runFault(err))
		return
	}
	// Report someone else's run as missing rather than confirming it exists.
	if record.AccountID != accountID {
		writeError(writer, runFault(runs.ErrNotFound))
		return
	}
	if !record.Open() {
		writeError(writer, runFault(runs.ErrNotOpen))
		return
	}
	if !bytes.Equal(record.LevelConfigHash, service.Config.Hash()) {
		_ = service.Runs.Settle(context.WithoutCancel(ctx), runID, "rejected", gorillaeye.ReasonConfigChanged, runs.Reward{})
		_ = service.Cache.DeleteRunState(context.WithoutCancel(ctx), runID)
		writeError(writer, fault(409, gorillaeye.ReasonConfigChanged, "The gameplay configuration changed; start a new run"))
		return
	}

	bodyHash := rediscache.SegmentBodyHash(canonicalSegment(body.Index, body.Inputs, body.Final, body.ClientState, body.BananaPicks))
	if existing, found, err := service.Cache.LoadSegmentReceipt(ctx, runID, body.Index); err != nil {
		writeError(writer, err)
		return
	} else if found {
		if existing.BodyHash != bodyHash {
			writeError(writer, runFault(rediscache.ErrSegmentConflict))
			return
		}
		writer.WriteHeader(200)
		_, _ = writer.Write(existing.Response)
		return
	}

	state, err := service.Cache.LoadRunState(ctx, runID)
	if err != nil {
		if errors.Is(err, rediscache.ErrRunStateLost) {
			_ = service.Runs.Settle(context.WithoutCancel(ctx), runID, "abandoned", "", runs.Reward{})
		}
		writeError(writer, runFault(err))
		return
	}
	if body.Index != state.NextSegment {
		writeError(writer, fault(409, gorillaeye.ReasonOutOfOrder,
			"Send segments in order; the server is waiting for the next one"))
		return
	}

	var inputs []sim.QuantizedInput
	if body.Final && body.Inputs == "" {
		inputs = []sim.QuantizedInput{}
	} else {
		inputs, err = gorillaeye.DecodeInputs(body.Inputs, state.SegmentTicks)
		if err != nil {
			writeError(writer, fault(400, gorillaeye.ReasonBadInputs, "Input trace is malformed or too long"))
			return
		}
	}

	level, err := sim.GenerateLevel(service.Config, state.Seed, state.Level)
	if err != nil {
		writeError(writer, fault(500, "level_unavailable", "Level configuration is not usable"))
		return
	}

	now := time.Now()
	runAge := now.Sub(record.IssuedAt)
	validator := service.Validator
	validator.Config = service.Config

	verdict := validator.Validate(gorillaeye.Run{
		RunID:        state.RunID,
		AccountID:    state.AccountID,
		Mode:         state.Mode,
		Level:        state.Level,
		Seed:         state.Seed,
		TickRate:     state.TickRate,
		SegmentTicks: state.SegmentTicks,
		MaxTicks:     state.MaxTicks,
		MaxSegments:  state.MaxSegments,
		ExpiresAt:    record.ExpiresAt,
	}, level, runStateToSim(state), gorillaeye.Segment{
		Index:       body.Index,
		Inputs:      inputs,
		ClientState: body.ClientState,
		Final:       body.Final,
		BananaPicks: body.BananaPicks,
	}, runAge, now)

	log.Printf("FGDEBUG run.segment account=%s run=%s level=%d index=%d final=%v ticks=%d accepted=%v reason=%q settled=%v "+
		"client(tick=%d posZ=%.3f alive=%v cleared=%v bananas=%d) server(tick=%d posZ=%.3f alive=%v cleared=%v) goalZ=%.3f age=%s",
		accountID, runID, state.Level, body.Index, body.Final, len(inputs),
		verdict.Accepted, verdict.Reason, verdict.Settled,
		body.ClientState.Tick, body.ClientState.PosZ, body.ClientState.Alive, body.ClientState.Cleared, body.ClientState.Bananas,
		verdict.ServerState.Tick, verdict.ServerState.PosZ, verdict.ServerState.Alive, verdict.ServerState.Cleared,
		level.GoalZ, runAge)
	if !verdict.Accepted {
		diagnostic, _ := json.Marshal(map[string]any{
			"run_id":        runID,
			"level":         state.Level,
			"seed":          strconv.FormatUint(state.Seed, 10),
			"segment_index": body.Index,
			"final":         body.Final,
			"inputs":        body.Inputs,
			"prior_state":   runStateToSim(state),
			"client_state":  body.ClientState,
			"server_state":  verdict.ServerState,
			"goal_z":        level.GoalZ,
			"tolerance":     validator.Tolerance,
			"reason":        verdict.Reason,
			"config_hash":   hex.EncodeToString(record.LevelConfigHash),
		})
		log.Printf("FGREPLAY %s", diagnostic)

		// Diagnostic only: re-replay holding MoveBlock bands unmoved, to tell a real
		// collision apart from a block the client never saw slide.
		staticLevel := level
		staticLevel.StaticMoveBlocks = true
		staticVerdict := validator.Validate(gorillaeye.Run{
			RunID:        state.RunID,
			AccountID:    state.AccountID,
			Mode:         state.Mode,
			Level:        state.Level,
			Seed:         state.Seed,
			TickRate:     state.TickRate,
			SegmentTicks: state.SegmentTicks,
			MaxTicks:     state.MaxTicks,
			MaxSegments:  state.MaxSegments,
			ExpiresAt:    record.ExpiresAt,
		}, staticLevel, runStateToSim(state), gorillaeye.Segment{
			Index:       body.Index,
			Inputs:      inputs,
			ClientState: body.ClientState,
			Final:       body.Final,
		}, runAge, now)
		log.Printf("FGCOUNTERFACTUAL run=%s index=%d live(accepted=%v reason=%q tick=%d) "+
			"staticMoveBlocks(accepted=%v reason=%q tick=%d) clientTick=%d inputs=%d tickGap=%d",
			runID, body.Index, verdict.Accepted, verdict.Reason, verdict.ServerState.Tick,
			staticVerdict.Accepted, staticVerdict.Reason, staticVerdict.ServerState.Tick,
			body.ClientState.Tick, len(inputs),
			body.ClientState.Tick-(state.Tick+len(inputs)))
	}

	response := map[string]any{
		"accepted":     verdict.Accepted,
		"server_state": verdict.ServerState,
		"next_index":   verdict.NextSegment,
	}
	if verdict.Reason != "" {
		response["reason"] = verdict.Reason
	}

	switch {
	case !verdict.Accepted:
		_ = service.Runs.Settle(context.WithoutCancel(ctx), runID, "rejected", verdict.Reason, runs.Reward{})
		_ = service.Cache.DeleteRunState(context.WithoutCancel(ctx), runID)
		response["settled"] = true

	case verdict.Settled:
		reward := gorillaeye.Grant(gorillaeye.Run{Level: state.Level}, verdict.ServerState)
		settleState := "validated"
		if !verdict.ServerState.Cleared {
			settleState = "abandoned"
		}
		coefSum := state.BananaCoefSum + float64(verdict.BananaCoefGain)
		if err := service.Runs.Settle(ctx, runID, settleState, "", runs.Reward{
			Cleared:       reward.Cleared,
			Level:         reward.Level,
			Score:         reward.Score,
			Bananas:       reward.Bananas,
			Diamonds:      reward.Diamonds,
			BananaCoefSum: coefSum,
		}); err != nil {
			writeError(writer, runFault(err))
			return
		}
		_ = service.Cache.DeleteRunState(context.WithoutCancel(ctx), runID)
		response["settled"] = true
		response["reward"] = map[string]any{
			"cleared":  reward.Cleared,
			"level":    reward.Level,
			"score":    reward.Score,
			"bananas":  reward.Bananas,
			"diamonds": reward.Diamonds,
		}
		// The client applies this committed snapshot directly; a separate refresh can
		// race a later action and reapply pre-settlement values.
		if progress, progressErr := service.Auth.Accounts.Progress(ctx, accountID); progressErr == nil {
			response["player"] = Player{
				ID:               accountID,
				ClearedLevel:     progress.ClearedLevel,
				PlayerRank:       progress.PlayerRank,
				EndlessBest:      progress.EndlessBest,
				SlotMachineLevel: progress.SlotMachineLevel,
				ChestProgress:    progress.ChestProgress,
			}
		}
		if service.Auth.Economy != nil {
			if wallet, walletErr := service.Auth.Economy.Wallet(ctx, accountID); walletErr == nil {
				response["wallet"] = wallet
			}
		}

	default:
		next := applySegment(state, verdict)
		next.LastSegmentAtUnix = now.Unix()
		if err := service.Cache.AdvanceRunState(ctx, state.NextSegment, next, time.Until(record.ExpiresAt)); err != nil {
			writeError(writer, runFault(err))
			return
		}
		if err := service.Runs.RecordSegment(ctx, runID, verdict.NextSegment); err != nil {
			writeError(writer, runFault(err))
			return
		}
		response["settled"] = false
	}

	encoded, err := json.Marshal(response)
	if err != nil {
		writeError(writer, err)
		return
	}
	// Store the reply so a retried post replays it instead of re-validating.
	_, _, _ = service.Cache.StoreSegmentReceipt(context.WithoutCancel(ctx), runID, body.Index,
		rediscache.SegmentReceipt{BodyHash: bodyHash, Response: encoded}, service.ttl())

	writer.WriteHeader(200)
	_, _ = writer.Write(encoded)
}

// canonicalSegment is the identity of a submission, so a retry hashes the same
// way regardless of JSON key order or whitespace.
func canonicalSegment(index int, inputs string, final bool, clientState sim.State, bananaPicks []float32) []byte {
	encoded, _ := json.Marshal([]any{index, inputs, final, clientState, bananaPicks})
	return encoded
}
