package api

import (
	"context"
	"crypto/sha256"
	"encoding/hex"
	"net/http/httptest"
	"os"
	"strconv"
	"strings"
	"testing"
	"time"

	"fg-api/internal/accounts"
	"fg-api/internal/auth"
	rediscache "fg-api/internal/cache/redis"
	"fg-api/internal/economy"
	"fg-api/internal/gorillaeye"
	"fg-api/internal/inventory"
	"fg-api/internal/pg"
	"fg-api/internal/runs"
	"fg-api/internal/sim"
	"fg-api/internal/skins"
	"fg-api/internal/slot"
	"fg-api/internal/wsclient"
	"fg-api/schema"
	"github.com/coder/websocket"
)

func TestWebSocketFullDemoE2E(t *testing.T) {
	dsn := os.Getenv("FG_TEST_POSTGRES_DSN")
	redisAddr := os.Getenv("FG_TEST_REDIS_ADDR")
	if dsn == "" || redisAddr == "" {
		t.Skip("FG_TEST_POSTGRES_DSN and FG_TEST_REDIS_ADDR are required")
	}
	ctx, cancel := context.WithTimeout(context.Background(), 30*time.Second)
	defer cancel()
	pool, err := pg.Connect(ctx, pg.Config{DSN: dsn, MaxConns: 8, MinConns: 1, ConnectTimeout: 5 * time.Second})
	if err != nil {
		t.Fatal(err)
	}
	defer pool.Close()
	if _, err := pg.EnsureSchema(ctx, pool, schema.FS); err != nil {
		t.Fatal(err)
	}
	cache, err := rediscache.Connect(ctx, rediscache.Config{Addr: redisAddr, DB: 15, PoolSize: 8, DialTimeout: 2 * time.Second, ReadTimeout: 2 * time.Second, WriteTimeout: 2 * time.Second})
	if err != nil {
		t.Fatal(err)
	}
	defer cache.Close()

	legacy := newFixture(t)
	runStore := runs.NewStore(pool)
	authService := &AuthService{
		Accounts: accounts.NewStore(pool), Economy: economy.NewStore(pool), Inventory: inventory.NewStore(pool),
		Runs: runStore, Skins: skins.NewStore(pool), Slot: slot.NewStore(pool), Revocations: cache,
		Argon2: auth.Argon2Params{Time: 1, Memory: 8 * 1024, Threads: 1, KeyLen: 32, SaltLen: 16},
		Tokens: auth.NewTokens(auth.TokenConfig{SigningKey: []byte("01234567890123456789012345678901"), KeyID: "e2e", AccessTTL: time.Hour, RefreshTTL: 24 * time.Hour}, time.Now),
	}
	config := sim.Config{TickRate: 60, ObstacleInterval: 14, StartDelayChunkDistance: 42, BackgroundCount: 1, RiverColorCount: 1, LevelModeSpeed: [6]float32{25, 25, 25, 25, 25, 25}, SeedParts: []sim.Part{{ID: "open"}}}
	runService := &RunService{Runs: runStore, Cache: cache, Auth: authService, Config: config,
		Validator: gorillaeye.Validator{Config: config, Limits: gorillaeye.DefaultHeuristicLimits(), Pacing: gorillaeye.Pacing{MinRatio: 0}, Tolerance: 1e-3},
		Secret:    []byte("01234567890123456789012345678901"), RunTTL: time.Hour}
	handler := NewHandler(legacy.store, HTTPConfig{RatePerMinute: 100000, Auth: authService, Runs: runService})
	server := httptest.NewServer(handler)
	defer server.Close()
	socketURL := "ws" + strings.TrimPrefix(server.URL, "http") + "/socket"
	dial := func() *wsclient.Client {
		client, _, err := wsclient.Dial(ctx, socketURL, nil)
		if err != nil {
			t.Fatal(err)
		}
		return client
	}
	client := dial()
	defer client.CloseNow()

	mustCall := func(op string, request, response any) {
		t.Helper()
		if err := client.Call(ctx, op, request, response); err != nil {
			t.Fatalf("%s: %v", op, err)
		}
	}
	mustCall("hello", map[string]any{}, &map[string]any{})
	device := sha256.Sum256([]byte(t.Name() + time.Now().String()))
	var anonymous struct {
		Account struct {
			ID string `json:"id"`
		} `json:"account"`
		Tokens tokenPair `json:"tokens"`
	}
	mustCall("auth.anonymous", map[string]any{"device_key": hex.EncodeToString(device[:])}, &anonymous)
	if anonymous.Account.ID == "" || anonymous.Tokens.AccessToken == "" {
		t.Fatal("anonymous auth returned no identity")
	}
	accountID := anonymous.Account.ID
	defer pool.Exec(context.Background(), "DELETE FROM accounts WHERE id=$1", accountID)
	client.SetToken(anonymous.Tokens.AccessToken)

	mustCall("account.get", map[string]any{}, &map[string]any{})
	mustCall("account.update", map[string]any{"display_name": "Headless Gorilla"}, &map[string]any{})
	mustCall("account.link_device", map[string]any{"device_key": strings.Repeat("ab", 32)}, &map[string]any{})
	username := "e2e_" + strings.ReplaceAll(accountID[:8], "-", "")
	var claimed struct {
		Tokens tokenPair `json:"tokens"`
	}
	mustCall("account.claim", map[string]any{"username": username, "password": "Correct-Horse-9!"}, &claimed)
	client.SetToken(claimed.Tokens.AccessToken)
	other := dial()
	defer other.CloseNow()
	var otherLogin struct {
		Tokens tokenPair `json:"tokens"`
	}
	if err := other.Call(ctx, "auth.login", map[string]any{"username": username, "password": "Correct-Horse-9!"}, &otherLogin); err != nil {
		t.Fatal(err)
	}
	other.SetToken(otherLogin.Tokens.AccessToken)
	if err := other.Call(ctx, "state.get", map[string]any{}, &map[string]any{}); err != nil {
		t.Fatal(err)
	}
	mustCall("account.sessions", map[string]any{}, &map[string]any{})
	mustCall("state.get", map[string]any{}, &map[string]any{})
	mustCall("wallet.get", map[string]any{}, &map[string]any{})
	mustCall("wallet.consume", map[string]any{"currency": "gold", "base": 1, "k_power": 0, "idempotency_key": "e2e-wallet-1"}, &map[string]any{})
	mustCall("wallet.consume", map[string]any{"currency": "gold", "base": 1, "k_power": 0, "idempotency_key": "e2e-wallet-1"}, &map[string]any{})

	item, err := authService.Inventory.Grant(ctx, accountID, "gold_x2", 1)
	if err != nil {
		t.Fatal(err)
	}
	mustCall("inventory.get", map[string]any{}, &map[string]any{})
	mustCall("inventory.consume", map[string]any{"instance_id": item.InstanceID, "idempotency_key": "e2e-item-1"}, &map[string]any{})
	mustCall("skins.get", map[string]any{}, &map[string]any{})
	mustCall("skins.claim", map[string]any{"kind": "gorilla", "item_id": 1, "source": "rewarded_ad", "value": 0}, &map[string]any{})
	mustCall("skins.select", map[string]any{"kind": "gorilla", "item_id": 1}, &map[string]any{})
	mustCall("gatcha.draw", map[string]any{"count": 1, "idempotency_key": "e2e-gatcha-1"}, &map[string]any{})
	mustCall("slot.spin", map[string]any{"grade": 0, "idempotency_key": "e2e-slot-1"}, &map[string]any{})
	if _, err := pool.Exec(ctx, `UPDATE progress SET player_rank = 2 WHERE account_id = $1`, accountID); err != nil {
		t.Fatal(err)
	}
	mustCall("stats.endless", map[string]any{"score": 1234, "idempotency_key": "e2e-endless-1"}, &map[string]any{})
	mustCall("stats.endless", map[string]any{"score": 1234, "idempotency_key": "e2e-endless-1"}, &map[string]any{})
	mustCall("stats.slot", map[string]any{"level": 7, "idempotency_key": "e2e-slot-progress-1"}, &map[string]any{})
	mustCall("leaderboard.get", map[string]any{"mode": "level", "limit": 20, "offset": 0}, &map[string]any{})
	mustCall("leaderboard.self", map[string]any{"mode": "level"}, &map[string]any{})
	mustCall("leaderboard.get", map[string]any{"mode": "endless", "limit": 20, "offset": 0}, &map[string]any{})
	mustCall("leaderboard.get", map[string]any{"mode": "endless", "class": 2, "limit": 20, "offset": 0}, &map[string]any{})
	mustCall("leaderboard.self", map[string]any{"mode": "endless"}, &map[string]any{})
	mustCall("leaderboard.get", map[string]any{"mode": "slot", "limit": 20, "offset": 0}, &map[string]any{})
	mustCall("leaderboard.self", map[string]any{"mode": "slot"}, &map[string]any{})

	var started struct {
		RunID        string `json:"run_id"`
		Seed         string `json:"seed"`
		SegmentTicks int    `json:"segment_ticks"`
	}
	// A lost Redis state used to leave the durable open row blocking every
	// device until expiry. Protect the issuance race, then reap it once stale.
	mustCall("run.start", map[string]any{"mode": "level", "level": 1}, &started)
	if err := cache.DeleteRunState(ctx, started.RunID); err != nil {
		t.Fatal(err)
	}
	var freshLostState struct {
		ActiveRun bool `json:"active_run"`
	}
	if err := other.Call(ctx, "state.get", map[string]any{}, &freshLostState); err != nil {
		t.Fatal(err)
	}
	if !freshLostState.ActiveRun {
		t.Fatal("fresh run was reaped during the database/cache creation grace window")
	}
	if _, err := pool.Exec(ctx, `UPDATE runs SET issued_at = now() - interval '10 seconds' WHERE id = $1`, started.RunID); err != nil {
		t.Fatal(err)
	}
	var agedState struct {
		ActiveRun bool `json:"active_run"`
	}
	if err := other.Call(ctx, "state.get", map[string]any{}, &agedState); err != nil {
		t.Fatal(err)
	}
	if !agedState.ActiveRun {
		t.Fatal("live socket lost its in-memory play lock when Redis state disappeared")
	}

	// Reaching the death screen must release other devices even while the owner
	// socket remains connected.
	mustCall("run.start", map[string]any{"mode": "level", "level": 1}, &started)
	var presence struct {
		Active bool `json:"active"`
		Owner  bool `json:"owner"`
	}
	if err := other.ReadEvent(ctx, "run.presence", &presence); err != nil {
		t.Fatal(err)
	}
	if !presence.Active || presence.Owner {
		t.Fatalf("other device did not lock for death test: %+v", presence)
	}
	deathSeed, err := strconv.ParseUint(started.Seed, 10, 64)
	if err != nil {
		t.Fatal(err)
	}
	deathLevel, err := sim.GenerateLevel(config, deathSeed, 1)
	if err != nil {
		t.Fatal(err)
	}
	deathState := sim.NewState(config, deathLevel)
	deathState.Alive = false
	mustCall("run.segment", map[string]any{
		"run_id": started.RunID, "index": 0, "inputs": "", "client_state": deathState, "final": true,
	}, &map[string]any{})
	if err := other.ReadEvent(ctx, "run.presence", &presence); err != nil {
		t.Fatal(err)
	}
	if presence.Active {
		t.Fatalf("death screen did not release other device: %+v", presence)
	}

	mustCall("run.start", map[string]any{"mode": "level", "level": 1}, &started)
	if err := other.ReadEvent(ctx, "run.presence", &presence); err != nil {
		t.Fatal(err)
	}
	if !presence.Active || presence.Owner {
		t.Fatalf("other device did not lock: %+v", presence)
	}
	var runningState struct {
		ActiveRun bool `json:"active_run"`
	}
	mustCall("state.get", map[string]any{}, &runningState)
	if runningState.ActiveRun {
		t.Fatal("the run owner must remain usable on result screens")
	}
	_ = client.Close(websocket.StatusNormalClosure, "disconnect release test")
	if err := other.ReadEvent(ctx, "run.presence", &presence); err != nil {
		t.Fatal(err)
	}
	if presence.Active {
		t.Fatalf("disconnect did not release run: %+v", presence)
	}
	client = dial()
	defer client.CloseNow()
	client.SetToken(claimed.Tokens.AccessToken)
	mustCall("state.get", map[string]any{}, &map[string]any{})
	mustCall("run.start", map[string]any{"mode": "level", "level": 1}, &started)
	if err := other.ReadEvent(ctx, "run.presence", &presence); err != nil {
		t.Fatal(err)
	}
	if !presence.Active || presence.Owner {
		t.Fatalf("other device did not relock: %+v", presence)
	}
	seed, err := strconv.ParseUint(started.Seed, 10, 64)
	if err != nil {
		t.Fatal(err)
	}
	level, err := sim.GenerateLevel(config, seed, 1)
	if err != nil {
		t.Fatal(err)
	}
	state := sim.NewState(config, level)
	for index := 0; !state.Cleared; index++ {
		inputs := make([]sim.QuantizedInput, started.SegmentTicks)
		for i := range inputs {
			if i < len(inputs)/3 {
				inputs[i] = 100
			} else if i < 2*len(inputs)/3 {
				inputs[i] = 80
			} else {
				inputs[i] = 100
			}
		}
		next := state
		used := 0
		for used < len(inputs) && !next.Cleared {
			next = sim.Step(config, level, next, inputs[used])
			used++
		}
		inputs = inputs[:used]
		encodedInputs, err := gorillaeye.EncodeInputsAdaptive(inputs)
		if err != nil {
			t.Fatal(err)
		}
		body := map[string]any{"run_id": started.RunID, "index": index, "inputs": encodedInputs, "client_state": next, "final": next.Cleared}
		mustCall("run.segment", body, &map[string]any{})
		if index == 0 {
			mustCall("run.segment", body, &map[string]any{})
		}
		state = next
	}
	if !state.Cleared {
		t.Fatal("headless simulation did not clear")
	}
	var settledState struct {
		ActiveRun bool `json:"active_run"`
	}
	mustCall("state.get", map[string]any{}, &settledState)
	if settledState.ActiveRun {
		t.Fatal("state still reported the settled run")
	}
	if err := other.ReadEvent(ctx, "run.presence", &presence); err != nil {
		t.Fatal(err)
	}
	if presence.Active {
		t.Fatalf("settlement did not release other device: %+v", presence)
	}
	var self struct {
		Entry *Entry `json:"entry"`
	}
	mustCall("leaderboard.self", map[string]any{"mode": "level"}, &self)
	if self.Entry == nil || self.Entry.PlayerID != accountID || self.Entry.Position < 1 || self.Entry.Score != 1 {
		t.Fatalf("settled clear missing from self leaderboard: %+v", self.Entry)
	}

	var login struct {
		Tokens tokenPair `json:"tokens"`
	}
	mustCall("auth.login", map[string]any{"username": username, "password": "Correct-Horse-9!"}, &login)
	client.SetToken(login.Tokens.AccessToken)
	mustCall("auth.logout", map[string]any{}, &map[string]any{})
}
