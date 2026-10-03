// Package slot implements server-authoritative slot-machine spins.
package slot

import (
	"context"
	"crypto/rand"
	"crypto/sha256"
	"encoding/json"
	"errors"
	"fmt"
	"math"
	"math/big"

	"fg-api/internal/economy"
	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"
)

var (
	ErrNotFound            = errors.New("slot: account not found")
	ErrInvalidRequest      = errors.New("slot: invalid request")
	ErrIdempotencyConflict = errors.New("slot: idempotency key reused with a different spin")
)

type symbol struct {
	Weight     int
	PayoutType string
	Win2       float64
	Win3       float64
}

// Shipped Remote Config defaults from Assets/TextAsset/SlotPayout.json.
var symbols = []symbol{
	{Weight: 1, PayoutType: "jackpot", Win3: 1},
	{Weight: 2, PayoutType: "diamond", Win2: 0.2, Win3: 1},
	{Weight: 1, PayoutType: "gold", Win2: 2, Win3: 10},
	{Weight: 2, PayoutType: "banana", Win2: 0.1, Win3: 3},
	{Weight: 1, PayoutType: "diamond", Win3: 5},
}

const totalWeight = 7

type SpinRequest struct {
	Grade          int    `json:"grade"`
	IdempotencyKey string `json:"idempotency_key"`
}

type SpinReply struct {
	Reels            []int          `json:"reels"`
	WinCount         int            `json:"win_count"`
	PayoutType       string         `json:"payout_type,omitempty"`
	Payout           *economy.Value `json:"payout,omitempty"`
	JackpotRemaining int            `json:"jackpot_remaining"`
	Wallet           economy.Wallet `json:"wallet"`
}

// ChestRequest claims one casino chest. Rarity is the tier the client spawned;
// the payout itself is drawn server side.
type ChestRequest struct {
	Rarity         int    `json:"rarity"`
	IdempotencyKey string `json:"idempotency_key"`
}

type ChestReply struct {
	Rarity     int            `json:"rarity"`
	PayoutType string         `json:"payout_type,omitempty"`
	Payout     *economy.Value `json:"payout,omitempty"`
	Jackpot    bool           `json:"jackpot"`
	Wallet     economy.Wallet `json:"wallet"`
}

type Store struct{ pool *pgxpool.Pool }

func NewStore(pool *pgxpool.Pool) *Store { return &Store{pool: pool} }

func validKey(value string) bool { return len(value) >= 8 && len(value) <= 128 }

func normalize(value float64) economy.Value {
	power := int64(0)
	for value >= 1000 {
		value /= 1000
		power++
	}
	return economy.Value{Base: value, KPower: power}
}

func cost(grade int) economy.Value {
	return normalize(5 * math.Pow(10, float64(grade)))
}

func multiplier(grade int) economy.Value {
	return normalize(5 * math.Pow(10, float64(grade)) * math.Pow(0.95, float64(grade)))
}

func scale(value economy.Value, factor float64) economy.Value {
	return normalize(value.Base * factor * math.Pow(1000, float64(value.KPower)))
}

func weighted() (int, error) {
	roll, err := rand.Int(rand.Reader, big.NewInt(totalWeight))
	if err != nil {
		return 0, fmt.Errorf("slot: random symbol: %w", err)
	}
	value := int(roll.Int64())
	for index, symbol := range symbols {
		value -= symbol.Weight
		if value < 0 {
			return index, nil
		}
	}
	return len(symbols) - 1, nil
}

func forcedJackpot() ([]int, error) {
	// v3.10 rerolls symbol 0 while jackpot mode is active.
	for {
		index, err := weighted()
		if err != nil {
			return nil, err
		}
		if index != 0 {
			return []int{index, index, index}, nil
		}
	}
}

func randomReels() ([]int, error) {
	reels := make([]int, 3)
	for index := range reels {
		value, err := weighted()
		if err != nil {
			return nil, err
		}
		reels[index] = value
	}
	return reels, nil
}

func outcome(reels []int) (winCount, symbolIndex int) {
	if reels[0] == reels[1] && reels[1] == reels[2] {
		return 3, reels[1]
	}
	if (reels[0] == reels[1] || reels[1] == reels[2]) && reels[0] != reels[2] {
		return 2, reels[1]
	}
	return 0, -1
}

func rollInt(bound int64) (int64, error) {
	value, err := rand.Int(rand.Reader, big.NewInt(bound))
	if err != nil {
		return 0, fmt.Errorf("slot: random draw: %w", err)
	}
	return value.Int64(), nil
}

// ClaimChest credits one casino chest reward, drawing the payout server side so
// a replayed or edited client cannot choose its own amount. The reward scales
// off the stored banana value, mirroring SlotChest.RewardAdCompleted.
func (s *Store) ClaimChest(ctx context.Context, accountID string, request ChestRequest, wallet *economy.Store) (ChestReply, error) {
	if request.Rarity < 0 || request.Rarity > 2 || !validKey(request.IdempotencyKey) || wallet == nil {
		return ChestReply{}, ErrInvalidRequest
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return ChestReply{}, fmt.Errorf("slot: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	hash := sha256.Sum256([]byte(request.IdempotencyKey))

	var stored []byte
	err = tx.QueryRow(ctx, `SELECT response FROM idempotency_receipts
		WHERE account_id = $1 AND scope = 'slot/chest' AND key_hash = $2`, accountID, hash[:]).Scan(&stored)
	if err == nil {
		var receipt struct {
			Rarity int        `json:"rarity"`
			Reply  ChestReply `json:"reply"`
		}
		if err := json.Unmarshal(stored, &receipt); err != nil {
			return ChestReply{}, fmt.Errorf("slot: decode chest receipt: %w", err)
		}
		if receipt.Rarity != request.Rarity {
			return ChestReply{}, ErrIdempotencyConflict
		}
		return receipt.Reply, nil
	}
	if !errors.Is(err, pgx.ErrNoRows) {
		return ChestReply{}, fmt.Errorf("slot: read chest receipt: %w", err)
	}

	current, err := economy.WalletWithin(ctx, tx, accountID)
	if err != nil {
		return ChestReply{}, err
	}

	count, err := rollInt(5)
	if err != nil {
		return ChestReply{}, err
	}
	multiple := float64(request.Rarity*5+1) + float64(count)
	payout := scale(current.Banana, multiple)

	reply := ChestReply{Rarity: request.Rarity, Wallet: current}

	// v3.10 odds: rarity^2 * 0.1 for a jackpot, otherwise 70% diamond / 30% gold.
	jackpotRoll, err := rollInt(1000)
	if err != nil {
		return ChestReply{}, err
	}
	jackpotChance := int64(float64(request.Rarity*request.Rarity) * 0.1 * 1000)
	if jackpotRoll < jackpotChance {
		reply.Jackpot = true
	} else if payout.Base > 0 {
		currencyRoll, err := rollInt(10)
		if err != nil {
			return ChestReply{}, err
		}
		currency := "gold"
		if currencyRoll >= 3 {
			currency = "diamond"
		}
		updated, err := economy.CreditWithin(ctx, tx, accountID, currency, payout)
		if err != nil {
			return ChestReply{}, err
		}
		reply.PayoutType = currency
		reply.Payout = &payout
		reply.Wallet = updated
	}

	receipt, _ := json.Marshal(map[string]any{"rarity": request.Rarity, "reply": reply})
	if _, err := tx.Exec(ctx, `INSERT INTO idempotency_receipts (account_id, scope, key_hash, response)
		VALUES ($1, 'slot/chest', $2, $3)`, accountID, hash[:], receipt); err != nil {
		return ChestReply{}, fmt.Errorf("slot: write chest receipt: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return ChestReply{}, fmt.Errorf("slot: commit: %w", err)
	}
	return reply, nil
}

func (s *Store) Spin(ctx context.Context, accountID string, request SpinRequest, wallet *economy.Store) (SpinReply, error) {
	if request.Grade < 0 || request.Grade > 100 || !validKey(request.IdempotencyKey) || wallet == nil {
		return SpinReply{}, ErrInvalidRequest
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return SpinReply{}, fmt.Errorf("slot: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	hash := sha256.Sum256([]byte(request.IdempotencyKey))
	readReceipt := func() (SpinReply, bool, error) {
		var stored []byte
		err := tx.QueryRow(ctx, `SELECT response FROM idempotency_receipts
			WHERE account_id = $1 AND scope = 'slot/spin' AND key_hash = $2`, accountID, hash[:]).Scan(&stored)
		if errors.Is(err, pgx.ErrNoRows) {
			return SpinReply{}, false, nil
		}
		if err != nil {
			return SpinReply{}, false, fmt.Errorf("slot: read receipt: %w", err)
		}
		var receipt struct {
			Grade int       `json:"grade"`
			Reply SpinReply `json:"reply"`
		}
		if err := json.Unmarshal(stored, &receipt); err != nil {
			return SpinReply{}, false, fmt.Errorf("slot: decode receipt: %w", err)
		}
		if receipt.Grade != request.Grade {
			return SpinReply{}, false, ErrIdempotencyConflict
		}
		return receipt.Reply, true, nil
	}
	if reply, found, err := readReceipt(); err != nil || found {
		return reply, err
	}
	var jackpotRemaining int
	if err := tx.QueryRow(ctx, `SELECT slot_jackpot_remaining FROM progress
		WHERE account_id = $1 FOR UPDATE`, accountID).Scan(&jackpotRemaining); errors.Is(err, pgx.ErrNoRows) {
		return SpinReply{}, ErrNotFound
	} else if err != nil {
		return SpinReply{}, fmt.Errorf("slot: lock account: %w", err)
	}
	if reply, found, err := readReceipt(); err != nil || found {
		return reply, err
	}
	walletSnapshot, err := economy.DebitWithin(ctx, tx, accountID, "gold", cost(request.Grade))
	if err != nil {
		return SpinReply{}, err
	}
	var reels []int
	if jackpotRemaining > 0 {
		reels, err = forcedJackpot()
		jackpotRemaining--
	} else {
		reels, err = randomReels()
	}
	if err != nil {
		return SpinReply{}, err
	}
	winCount, symbolIndex := outcome(reels)
	reply := SpinReply{Reels: reels, WinCount: winCount, JackpotRemaining: jackpotRemaining, Wallet: walletSnapshot}
	if winCount > 0 {
		symbol := symbols[symbolIndex]
		if symbol.PayoutType == "jackpot" && winCount == 3 {
			length, err := rand.Int(rand.Reader, big.NewInt(5))
			if err != nil {
				return SpinReply{}, fmt.Errorf("slot: random jackpot length: %w", err)
			}
			jackpotRemaining = int(length.Int64()) + 3
			reply.JackpotRemaining = jackpotRemaining
		} else {
			factor := symbol.Win3
			if winCount == 2 && symbol.Win2 <= 0 {
				factor = 0
			}
			if factor > 0 {
				payout := scale(multiplier(request.Grade), factor)
				walletSnapshot, err = economy.CreditWithin(ctx, tx, accountID, symbol.PayoutType, payout)
				if err != nil {
					return SpinReply{}, err
				}
				reply.PayoutType = symbol.PayoutType
				reply.Payout = &payout
				reply.Wallet = walletSnapshot
			}
		}
	}
	if _, err := tx.Exec(ctx, `UPDATE progress SET slot_jackpot_remaining = $2, updated_at = now()
		WHERE account_id = $1`, accountID, jackpotRemaining); err != nil {
		return SpinReply{}, fmt.Errorf("slot: update state: %w", err)
	}
	receipt, _ := json.Marshal(map[string]any{"grade": request.Grade, "reply": reply})
	if _, err := tx.Exec(ctx, `INSERT INTO idempotency_receipts (account_id, scope, key_hash, response)
		VALUES ($1, 'slot/spin', $2, $3)`, accountID, hash[:], receipt); err != nil {
		return SpinReply{}, fmt.Errorf("slot: write receipt: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return SpinReply{}, fmt.Errorf("slot: commit: %w", err)
	}
	return reply, nil
}
