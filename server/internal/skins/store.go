// Package skins stores cosmetic ownership and server-authoritative gatcha draws.
package skins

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
	ErrNotFound            = errors.New("skins: account not found")
	ErrInvalidRequest      = errors.New("skins: invalid request")
	ErrNotOwned            = errors.New("skins: cosmetic not owned")
	ErrNotEligible         = errors.New("skins: cosmetic requirement not met")
	ErrInsufficientCandy   = errors.New("skins: insufficient candy")
	ErrMaxLevel            = errors.New("skins: maximum level reached")
	ErrCatalogUnavailable  = errors.New("skins: draw catalog unavailable")
	ErrIdempotencyConflict = errors.New("skins: idempotency key reused with a different request")
)

const gatchaCostPower = 1.3

type OwnedItem struct {
	Kind   string `json:"kind"`
	ItemID int    `json:"item_id"`
	Level  int    `json:"level"`
	Candy  int    `json:"candy"`
}

type State struct {
	SelectedSkinID int           `json:"selected_skin_id"`
	SelectedWingID int           `json:"selected_wing_id"`
	GatchaCost     economy.Value `json:"gatcha_cost"`
	Owned          []OwnedItem   `json:"owned"`
}

type DrawResult struct {
	IsNew    bool `json:"is_new"`
	ItemType int  `json:"item_type"`
	ItemID   int  `json:"item_id"`
}

type DrawRequest struct {
	Count          int    `json:"count"`
	IdempotencyKey string `json:"idempotency_key"`
}

type DrawReply struct {
	Results []DrawResult   `json:"results"`
	State   State          `json:"skins"`
	Wallet  economy.Wallet `json:"wallet"`
}

type SelectRequest struct {
	Kind   string `json:"kind"`
	ItemID int    `json:"item_id"`
}

type ClaimRequest struct {
	Kind   string `json:"kind"`
	ItemID int    `json:"item_id"`
	Source string `json:"source"`
	Value  int    `json:"value"`
}

type UpgradeRequest struct {
	ItemID         int    `json:"item_id"`
	IdempotencyKey string `json:"idempotency_key"`
}

type UpgradeReply struct {
	Success  bool  `json:"success"`
	OldLevel int   `json:"old_level"`
	NewLevel int   `json:"new_level"`
	State    State `json:"skins"`
}

type Store struct{ pool *pgxpool.Pool }

func NewStore(pool *pgxpool.Pool) *Store { return &Store{pool: pool} }

func validKey(value string) bool { return len(value) >= 8 && len(value) <= 128 }

func costForOwned(count int) economy.Value {
	value := math.Pow(gatchaCostPower, float64(count))
	power := int64(0)
	for value >= 1000 {
		value /= 1000
		power++
	}
	return economy.Value{Base: value, KPower: power}
}

func reconcileProgressEntitlements(ctx context.Context, tx pgx.Tx, accountID string) error {
	_, err := tx.Exec(ctx, `INSERT INTO skin_ownership (account_id, kind, item_id, level)
		SELECT p.account_id, c.kind, c.item_id, 1
		FROM progress p CROSS JOIN skin_catalog c
		WHERE p.account_id = $1 AND c.kind = 'gorilla' AND (
			c.get_way = 4 OR
			(c.get_way = 2 AND c.require_value <= p.cleared_level + 1) OR
			(c.get_way = 3 AND c.require_value <= p.endless_best)
		)
		ON CONFLICT (account_id, kind, item_id) DO UPDATE
		SET level = GREATEST(skin_ownership.level, 1), updated_at = now()
		WHERE skin_ownership.level < 1`, accountID)
	if err != nil {
		return fmt.Errorf("skins: reconcile progress entitlements: %w", err)
	}
	return nil
}

func stateWithin(ctx context.Context, tx pgx.Tx, accountID string) (State, error) {
	var state State
	var ownedGorillas int
	if err := reconcileProgressEntitlements(ctx, tx, accountID); err != nil {
		return State{}, err
	}
	if err := tx.QueryRow(ctx, `SELECT selected_skin_id, selected_wing_id,
		(SELECT count(*) FROM skin_ownership WHERE account_id = $1 AND kind = 'gorilla' AND level > 0)
		FROM progress WHERE account_id = $1`, accountID).
		Scan(&state.SelectedSkinID, &state.SelectedWingID, &ownedGorillas); errors.Is(err, pgx.ErrNoRows) {
		return State{}, ErrNotFound
	} else if err != nil {
		return State{}, fmt.Errorf("skins: read state: %w", err)
	}
	state.GatchaCost = costForOwned(ownedGorillas)
	rows, err := tx.Query(ctx, `SELECT kind, item_id, level, candy FROM skin_ownership
		WHERE account_id = $1 AND level > 0 ORDER BY kind, item_id`, accountID)
	if err != nil {
		return State{}, fmt.Errorf("skins: list ownership: %w", err)
	}
	defer rows.Close()
	state.Owned = make([]OwnedItem, 0)
	for rows.Next() {
		var item OwnedItem
		if err := rows.Scan(&item.Kind, &item.ItemID, &item.Level, &item.Candy); err != nil {
			return State{}, fmt.Errorf("skins: scan ownership: %w", err)
		}
		state.Owned = append(state.Owned, item)
	}
	if err := rows.Err(); err != nil {
		return State{}, fmt.Errorf("skins: list ownership: %w", err)
	}
	return state, nil
}

func (s *Store) State(ctx context.Context, accountID string) (State, error) {
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return State{}, fmt.Errorf("skins: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	state, err := stateWithin(ctx, tx, accountID)
	if err != nil {
		return State{}, err
	}
	if err := tx.Commit(ctx); err != nil {
		return State{}, fmt.Errorf("skins: commit state reconciliation: %w", err)
	}
	return state, nil
}

func (s *Store) Claim(ctx context.Context, accountID string, request ClaimRequest) (State, error) {
	if request.Kind != "gorilla" || request.ItemID < 1 || request.Value < 0 {
		return State{}, ErrInvalidRequest
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return State{}, fmt.Errorf("skins: begin claim: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	var getWay, required, clearedLevel, endlessBest int
	err = tx.QueryRow(ctx, `SELECT c.get_way, c.require_value, p.cleared_level, p.endless_best
		FROM skin_catalog c CROSS JOIN progress p
		WHERE p.account_id = $1 AND c.kind = $2 AND c.item_id = $3
		FOR UPDATE OF p`, accountID, request.Kind, request.ItemID).
		Scan(&getWay, &required, &clearedLevel, &endlessBest)
	if errors.Is(err, pgx.ErrNoRows) {
		return State{}, ErrNotEligible
	}
	if err != nil {
		return State{}, fmt.Errorf("skins: read claim eligibility: %w", err)
	}
	eligible := request.Source == "rewarded_ad" && getWay == 1
	eligible = eligible || (request.Source == "level" && getWay == 2 && required <= clearedLevel+1)
	eligible = eligible || (request.Source == "score" && getWay == 3 && request.Value >= required)
	if !eligible {
		return State{}, ErrNotEligible
	}
	if getWay == 3 && request.Value > endlessBest {
		if _, err := tx.Exec(ctx, `UPDATE progress SET endless_best = $2, updated_at = now()
			WHERE account_id = $1`, accountID, request.Value); err != nil {
			return State{}, fmt.Errorf("skins: persist score claim: %w", err)
		}
	}
	if _, err := tx.Exec(ctx, `INSERT INTO skin_ownership (account_id, kind, item_id, level)
		VALUES ($1, $2, $3, 1)
		ON CONFLICT (account_id, kind, item_id) DO UPDATE
		SET level = GREATEST(skin_ownership.level, 1), updated_at = now()
		WHERE skin_ownership.level < 1`, accountID, request.Kind, request.ItemID); err != nil {
		return State{}, fmt.Errorf("skins: persist claim: %w", err)
	}
	state, err := stateWithin(ctx, tx, accountID)
	if err != nil {
		return State{}, err
	}
	if err := tx.Commit(ctx); err != nil {
		return State{}, fmt.Errorf("skins: commit claim: %w", err)
	}
	return state, nil
}

func (s *Store) Select(ctx context.Context, accountID string, request SelectRequest) (State, error) {
	if request.Kind != "gorilla" && request.Kind != "wing" {
		return State{}, ErrInvalidRequest
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return State{}, fmt.Errorf("skins: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	if _, err := tx.Exec(ctx, `SELECT 1 FROM progress WHERE account_id = $1 FOR UPDATE`, accountID); err != nil {
		return State{}, fmt.Errorf("skins: lock account: %w", err)
	}
	var owned bool
	if err := tx.QueryRow(ctx, `SELECT level > 0 FROM skin_ownership
		WHERE account_id = $1 AND kind = $2 AND item_id = $3`, accountID, request.Kind, request.ItemID).Scan(&owned); errors.Is(err, pgx.ErrNoRows) || !owned {
		return State{}, ErrNotOwned
	} else if err != nil {
		return State{}, fmt.Errorf("skins: read selection ownership: %w", err)
	}
	column := "selected_skin_id"
	if request.Kind == "wing" {
		column = "selected_wing_id"
	}
	if _, err := tx.Exec(ctx, `UPDATE progress SET `+column+` = $2, updated_at = now() WHERE account_id = $1`, accountID, request.ItemID); err != nil {
		return State{}, fmt.Errorf("skins: select %s: %w", request.Kind, err)
	}
	state, err := stateWithin(ctx, tx, accountID)
	if err != nil {
		return State{}, err
	}
	if err := tx.Commit(ctx); err != nil {
		return State{}, fmt.Errorf("skins: commit: %w", err)
	}
	return state, nil
}

func randomIndex(length int) (int, error) {
	if length < 1 {
		return 0, ErrCatalogUnavailable
	}
	value, err := rand.Int(rand.Reader, big.NewInt(int64(length)))
	if err != nil {
		return 0, fmt.Errorf("skins: random draw: %w", err)
	}
	return int(value.Int64()), nil
}

func randomBool() (bool, error) {
	value, err := randomIndex(2)
	return value == 0, err
}

func upgradeSucceeds(level int) (bool, error) {
	// 50 / level + 50 percent simplifies to (level + 1) / (2 * level).
	roll, err := randomIndex(2 * level)
	return roll < level+1, err
}

func (s *Store) Upgrade(ctx context.Context, accountID string, request UpgradeRequest) (UpgradeReply, error) {
	if request.ItemID < -1 || !validKey(request.IdempotencyKey) {
		return UpgradeReply{}, ErrInvalidRequest
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return UpgradeReply{}, fmt.Errorf("skins: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	hash := sha256.Sum256([]byte(request.IdempotencyKey))
	readReceipt := func() (UpgradeReply, bool, error) {
		var stored []byte
		err := tx.QueryRow(ctx, `SELECT response FROM idempotency_receipts
			WHERE account_id = $1 AND scope = 'skins/upgrade' AND key_hash = $2`, accountID, hash[:]).Scan(&stored)
		if errors.Is(err, pgx.ErrNoRows) {
			return UpgradeReply{}, false, nil
		}
		if err != nil {
			return UpgradeReply{}, false, fmt.Errorf("skins: read upgrade receipt: %w", err)
		}
		var receipt struct {
			ItemID int          `json:"item_id"`
			Reply  UpgradeReply `json:"reply"`
		}
		if err := json.Unmarshal(stored, &receipt); err != nil {
			return UpgradeReply{}, false, fmt.Errorf("skins: decode upgrade receipt: %w", err)
		}
		if receipt.ItemID != request.ItemID {
			return UpgradeReply{}, false, ErrIdempotencyConflict
		}
		return receipt.Reply, true, nil
	}
	if reply, found, err := readReceipt(); err != nil || found {
		return reply, err
	}
	if _, err := tx.Exec(ctx, `SELECT 1 FROM progress WHERE account_id = $1 FOR UPDATE`, accountID); err != nil {
		return UpgradeReply{}, fmt.Errorf("skins: lock account: %w", err)
	}
	if reply, found, err := readReceipt(); err != nil || found {
		return reply, err
	}
	var level, candy int
	if err := tx.QueryRow(ctx, `SELECT level, candy FROM skin_ownership
		WHERE account_id = $1 AND kind = 'gorilla' AND item_id = $2 FOR UPDATE`, accountID, request.ItemID).
		Scan(&level, &candy); errors.Is(err, pgx.ErrNoRows) || level < 1 {
		return UpgradeReply{}, ErrNotOwned
	} else if err != nil {
		return UpgradeReply{}, fmt.Errorf("skins: read upgrade target: %w", err)
	}
	if level >= 100 {
		return UpgradeReply{}, ErrMaxLevel
	}
	cost := level * level
	if candy < cost {
		return UpgradeReply{}, ErrInsufficientCandy
	}
	success, err := upgradeSucceeds(level)
	if err != nil {
		return UpgradeReply{}, err
	}
	newLevel := level - 1
	if success {
		newLevel = level + 1
	}
	if newLevel < 1 {
		newLevel = 1
	}
	if newLevel > 100 {
		newLevel = 100
	}
	if _, err := tx.Exec(ctx, `UPDATE skin_ownership
		SET level = $3, candy = candy - $4, updated_at = now()
		WHERE account_id = $1 AND kind = 'gorilla' AND item_id = $2`, accountID, request.ItemID, newLevel, cost); err != nil {
		return UpgradeReply{}, fmt.Errorf("skins: apply upgrade: %w", err)
	}
	reply := UpgradeReply{Success: success, OldLevel: level, NewLevel: newLevel}
	reply.State, err = stateWithin(ctx, tx, accountID)
	if err != nil {
		return UpgradeReply{}, err
	}
	receipt, _ := json.Marshal(map[string]any{"item_id": request.ItemID, "reply": reply})
	if _, err := tx.Exec(ctx, `INSERT INTO idempotency_receipts (account_id, scope, key_hash, response)
		VALUES ($1, 'skins/upgrade', $2, $3)`, accountID, hash[:], receipt); err != nil {
		return UpgradeReply{}, fmt.Errorf("skins: write upgrade receipt: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return UpgradeReply{}, fmt.Errorf("skins: commit: %w", err)
	}
	return reply, nil
}

func catalogPool(ctx context.Context, tx pgx.Tx, kind string) ([]int, error) {
	query := `SELECT item_id FROM skin_catalog WHERE kind = $1 AND get_way = 0 ORDER BY item_id`
	if kind == "wing" {
		query = `SELECT item_id FROM skin_catalog WHERE kind = 'wing' AND item_id > 0 ORDER BY item_id`
	}
	var rows pgx.Rows
	var err error
	if kind == "wing" {
		rows, err = tx.Query(ctx, query)
	} else {
		rows, err = tx.Query(ctx, query, kind)
	}
	if err != nil {
		return nil, fmt.Errorf("skins: read %s pool: %w", kind, err)
	}
	defer rows.Close()
	pool := make([]int, 0)
	for rows.Next() {
		var id int
		if err := rows.Scan(&id); err != nil {
			return nil, fmt.Errorf("skins: scan %s pool: %w", kind, err)
		}
		pool = append(pool, id)
	}
	if err := rows.Err(); err != nil {
		return nil, fmt.Errorf("skins: read %s pool: %w", kind, err)
	}
	if len(pool) == 0 {
		return nil, ErrCatalogUnavailable
	}
	return pool, nil
}

func grantWithin(ctx context.Context, tx pgx.Tx, accountID, kind string, itemID int) (bool, error) {
	var level, candy int
	err := tx.QueryRow(ctx, `SELECT level, candy FROM skin_ownership
		WHERE account_id = $1 AND kind = $2 AND item_id = $3 FOR UPDATE`, accountID, kind, itemID).
		Scan(&level, &candy)
	if errors.Is(err, pgx.ErrNoRows) {
		if _, err := tx.Exec(ctx, `INSERT INTO skin_ownership (account_id, kind, item_id, level, candy)
			VALUES ($1, $2, $3, 1, 0)`, accountID, kind, itemID); err != nil {
			return false, fmt.Errorf("skins: grant %s: %w", kind, err)
		}
		return true, nil
	}
	if err != nil {
		return false, fmt.Errorf("skins: read ownership: %w", err)
	}
	if level <= 0 {
		if _, err := tx.Exec(ctx, `UPDATE skin_ownership SET level = 1, updated_at = now()
			WHERE account_id = $1 AND kind = $2 AND item_id = $3`, accountID, kind, itemID); err != nil {
			return false, fmt.Errorf("skins: restore ownership: %w", err)
		}
		return true, nil
	}
	if kind == "gorilla" {
		if _, err := tx.Exec(ctx, `UPDATE skin_ownership SET candy = candy + 2, updated_at = now()
			WHERE account_id = $1 AND kind = $2 AND item_id = $3`, accountID, kind, itemID); err != nil {
			return false, fmt.Errorf("skins: grant duplicate candy: %w", err)
		}
	}
	return false, nil
}

func (s *Store) Draw(ctx context.Context, accountID string, request DrawRequest, wallet *economy.Store) (DrawReply, error) {
	if request.Count < 1 || request.Count > 10 || !validKey(request.IdempotencyKey) || wallet == nil {
		return DrawReply{}, ErrInvalidRequest
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return DrawReply{}, fmt.Errorf("skins: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	hash := sha256.Sum256([]byte(request.IdempotencyKey))
	var stored []byte
	err = tx.QueryRow(ctx, `SELECT response FROM idempotency_receipts
		WHERE account_id = $1 AND scope = 'gatcha/draw' AND key_hash = $2`, accountID, hash[:]).Scan(&stored)
	if err == nil {
		var receipt struct {
			Count int       `json:"count"`
			Reply DrawReply `json:"reply"`
		}
		if err := json.Unmarshal(stored, &receipt); err != nil {
			return DrawReply{}, fmt.Errorf("skins: decode draw receipt: %w", err)
		}
		if receipt.Count != request.Count {
			return DrawReply{}, ErrIdempotencyConflict
		}
		return receipt.Reply, nil
	}
	if !errors.Is(err, pgx.ErrNoRows) {
		return DrawReply{}, fmt.Errorf("skins: read draw receipt: %w", err)
	}

	// The progress row serializes all wallet and gatcha mutations for an account.
	if _, err := tx.Exec(ctx, `SELECT 1 FROM progress WHERE account_id = $1 FOR UPDATE`, accountID); err != nil {
		return DrawReply{}, fmt.Errorf("skins: lock account: %w", err)
	}
	err = tx.QueryRow(ctx, `SELECT response FROM idempotency_receipts
		WHERE account_id = $1 AND scope = 'gatcha/draw' AND key_hash = $2`, accountID, hash[:]).Scan(&stored)
	if err == nil {
		var receipt struct {
			Count int       `json:"count"`
			Reply DrawReply `json:"reply"`
		}
		if err := json.Unmarshal(stored, &receipt); err != nil {
			return DrawReply{}, fmt.Errorf("skins: decode draw receipt: %w", err)
		}
		if receipt.Count != request.Count {
			return DrawReply{}, ErrIdempotencyConflict
		}
		return receipt.Reply, nil
	}
	if !errors.Is(err, pgx.ErrNoRows) {
		return DrawReply{}, fmt.Errorf("skins: reread draw receipt: %w", err)
	}
	// Price from the same owned set State reports, including default grants.
	if err := reconcileProgressEntitlements(ctx, tx, accountID); err != nil {
		return DrawReply{}, err
	}
	var ownedCount int
	if err := tx.QueryRow(ctx, `SELECT count(*) FROM skin_ownership
		WHERE account_id = $1 AND kind = 'gorilla' AND level > 0`, accountID).Scan(&ownedCount); err != nil {
		return DrawReply{}, fmt.Errorf("skins: count ownership: %w", err)
	}
	cost := costForOwned(ownedCount)
	cost.Base *= float64(request.Count)
	for cost.Base >= 1000 {
		cost.Base /= 1000
		cost.KPower++
	}
	walletSnapshot, err := economy.DebitWithin(ctx, tx, accountID, "diamond", cost)
	if err != nil {
		return DrawReply{}, err
	}
	gorillas, err := catalogPool(ctx, tx, "gorilla")
	if err != nil {
		return DrawReply{}, err
	}
	wings, err := catalogPool(ctx, tx, "wing")
	if err != nil {
		return DrawReply{}, err
	}

	reply := DrawReply{Results: make([]DrawResult, 0, request.Count), Wallet: walletSnapshot}
	for index := 0; index < request.Count; index++ {
		drawGorilla, err := randomBool()
		if err != nil {
			return DrawReply{}, err
		}
		kind, itemType, pool := "wing", 1, wings
		if drawGorilla {
			kind, itemType, pool = "gorilla", 0, gorillas
		}
		pick, err := randomIndex(len(pool))
		if err != nil {
			return DrawReply{}, err
		}
		itemID := pool[pick]
		isNew, err := grantWithin(ctx, tx, accountID, kind, itemID)
		if err != nil {
			return DrawReply{}, err
		}
		reply.Results = append(reply.Results, DrawResult{IsNew: isNew, ItemType: itemType, ItemID: itemID})
	}
	reply.State, err = stateWithin(ctx, tx, accountID)
	if err != nil {
		return DrawReply{}, err
	}
	receipt, _ := json.Marshal(map[string]any{"count": request.Count, "reply": reply})
	if _, err := tx.Exec(ctx, `INSERT INTO idempotency_receipts (account_id, scope, key_hash, response)
		VALUES ($1, 'gatcha/draw', $2, $3)`, accountID, hash[:], receipt); err != nil {
		return DrawReply{}, fmt.Errorf("skins: write draw receipt: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return DrawReply{}, fmt.Errorf("skins: commit: %w", err)
	}
	return reply, nil
}
