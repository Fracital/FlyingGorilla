package rediscache

import (
	"context"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"time"

	"github.com/redis/go-redis/v9"
)

// RunState is the server's authoritative simulation state for a live run.
// It is advanced one validated segment at a time and never trusted from the client.
type RunState struct {
	RunID             string  `json:"run_id"`
	AccountID         string  `json:"account_id"`
	Mode              string  `json:"mode"`
	Level             int     `json:"level"`
	Seed              uint64  `json:"seed"`
	TickRate          int     `json:"tick_rate"`
	SegmentTicks      int     `json:"segment_ticks"`
	MaxTicks          int     `json:"max_ticks"`
	MaxSegments       int     `json:"max_segments"`
	NextSegment       int     `json:"next_segment"`
	Tick              int     `json:"tick"`
	PosX              float64 `json:"pos_x"`
	PosZ              float64 `json:"pos_z"`
	Speed             float64 `json:"speed"`
	Score             float64 `json:"score"`
	Bananas           int     `json:"bananas"`
	Diamonds          int     `json:"diamonds"`
	// BananaCoefSum accumulates each validated pickup's tier coefficient so the
	// settlement can pay bananas at their per-tier value, not a flat count.
	BananaCoefSum     float64 `json:"banana_coef_sum"`
	Immunities        int     `json:"immunities"`
	ImmunityUntilTick int     `json:"immunity_until_tick"`
	Alive             bool    `json:"alive"`
	Cleared           bool    `json:"cleared"`
	IssuedAtUnix      int64   `json:"issued_at_unix"`
	LastSegmentAtUnix int64   `json:"last_segment_at_unix"`
}

// ErrRunStateLost means the run's in-flight state is gone; the run cannot be settled.
var ErrRunStateLost = errors.New("rediscache: run state lost")

// ErrStateConflict means another request advanced the run first; the caller must reload.
var ErrStateConflict = errors.New("rediscache: run state changed concurrently")

func (c *Cache) CreateRunState(ctx context.Context, state RunState, ttl time.Duration) error {
	if state.RunID == "" {
		return errors.New("rediscache: empty run id")
	}
	payload, err := json.Marshal(state)
	if err != nil {
		return fmt.Errorf("rediscache: encode run state: %w", err)
	}
	ok, err := c.client.SetNX(ctx, runStateKey(state.RunID), payload, ttl).Result()
	if err != nil {
		return fmt.Errorf("rediscache: create run state: %w", err)
	}
	if !ok {
		return ErrStateConflict
	}
	return nil
}

func (c *Cache) LoadRunState(ctx context.Context, runID string) (RunState, error) {
	raw, err := c.client.Get(ctx, runStateKey(runID)).Bytes()
	if errors.Is(err, redis.Nil) {
		return RunState{}, ErrRunStateLost
	}
	if err != nil {
		return RunState{}, fmt.Errorf("rediscache: load run state: %w", err)
	}
	var state RunState
	if err := json.Unmarshal(raw, &state); err != nil {
		return RunState{}, fmt.Errorf("%w: decode run state: %v", ErrRunStateLost, err)
	}
	return state, nil
}

// Advances the run only if next_segment still matches what the caller validated against,
// so two concurrent segment posts cannot both apply.
var advanceRunScript = redis.NewScript(`
local raw = redis.call('GET', KEYS[1])
if not raw then return -1 end
local current = cjson.decode(raw)
if tonumber(current['next_segment']) ~= tonumber(ARGV[1]) then return -2 end
redis.call('SET', KEYS[1], ARGV[2], 'PX', tonumber(ARGV[3]))
return 1
`)

// AdvanceRunState writes the post-segment state, guarded by the expected segment index.
func (c *Cache) AdvanceRunState(ctx context.Context, expectedSegment int, next RunState, ttl time.Duration) error {
	if next.RunID == "" {
		return errors.New("rediscache: empty run id")
	}
	if ttl <= 0 {
		return errors.New("rediscache: run state ttl must be positive")
	}
	payload, err := json.Marshal(next)
	if err != nil {
		return fmt.Errorf("rediscache: encode run state: %w", err)
	}
	result, err := advanceRunScript.Run(ctx, c.client,
		[]string{runStateKey(next.RunID)},
		expectedSegment, payload, ttl.Milliseconds(),
	).Int64()
	if err != nil {
		return fmt.Errorf("rediscache: advance run state: %w", err)
	}
	switch result {
	case -1:
		return ErrRunStateLost
	case -2:
		return ErrStateConflict
	}
	return nil
}

func (c *Cache) DeleteRunState(ctx context.Context, runID string) error {
	if err := c.client.Del(ctx, runStateKey(runID)).Err(); err != nil {
		return fmt.Errorf("rediscache: delete run state: %w", err)
	}
	return nil
}

// SegmentReceipt lets a retried segment replay its original reply instead of re-validating.
type SegmentReceipt struct {
	BodyHash string          `json:"body_hash"`
	Response json.RawMessage `json:"response"`
}

// ErrSegmentConflict means this index was already answered for a different body.
var ErrSegmentConflict = errors.New("rediscache: segment index replayed with a different body")

func SegmentBodyHash(body []byte) string {
	sum := sha256.Sum256(body)
	return hex.EncodeToString(sum[:])
}

// StoreSegmentReceipt records the reply for an index, or returns the existing one.
func (c *Cache) StoreSegmentReceipt(ctx context.Context, runID string, index int, receipt SegmentReceipt, ttl time.Duration) (SegmentReceipt, bool, error) {
	payload, err := json.Marshal(receipt)
	if err != nil {
		return SegmentReceipt{}, false, fmt.Errorf("rediscache: encode segment receipt: %w", err)
	}
	key := segmentReceiptKey(runID, index)
	ok, err := c.client.SetNX(ctx, key, payload, ttl).Result()
	if err != nil {
		return SegmentReceipt{}, false, fmt.Errorf("rediscache: store segment receipt: %w", err)
	}
	if ok {
		return receipt, false, nil
	}
	existing, found, err := c.LoadSegmentReceipt(ctx, runID, index)
	if err != nil {
		return SegmentReceipt{}, false, err
	}
	if !found {
		return SegmentReceipt{}, false, ErrStateConflict
	}
	if existing.BodyHash != receipt.BodyHash {
		return existing, true, ErrSegmentConflict
	}
	return existing, true, nil
}

func (c *Cache) LoadSegmentReceipt(ctx context.Context, runID string, index int) (SegmentReceipt, bool, error) {
	raw, err := c.client.Get(ctx, segmentReceiptKey(runID, index)).Bytes()
	if errors.Is(err, redis.Nil) {
		return SegmentReceipt{}, false, nil
	}
	if err != nil {
		return SegmentReceipt{}, false, fmt.Errorf("rediscache: load segment receipt: %w", err)
	}
	var receipt SegmentReceipt
	if err := json.Unmarshal(raw, &receipt); err != nil {
		return SegmentReceipt{}, false, fmt.Errorf("rediscache: decode segment receipt: %w", err)
	}
	return receipt, true, nil
}
