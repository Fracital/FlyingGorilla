// Package economy stores the server-authoritative InfiniCoin balances.
package economy

import (
	"context"
	"crypto/sha256"
	"encoding/json"
	"errors"
	"fmt"
	"math"

	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgconn"
	"github.com/jackc/pgx/v5/pgxpool"
)

var (
	ErrNotFound            = errors.New("economy: account not found")
	ErrInvalidRequest      = errors.New("economy: invalid wallet operation")
	ErrInsufficientBalance = errors.New("economy: insufficient balance")
	ErrIdempotencyConflict = errors.New("economy: idempotency key reused with a different operation")
)

type Value struct {
	Base   float64 `json:"base"`
	KPower int64   `json:"k_power"`
}

type Wallet struct {
	Gold    Value `json:"gold"`
	Diamond Value `json:"diamond"`
	Banana  Value `json:"banana"`
}

type rowQuerier interface {
	QueryRow(context.Context, string, ...any) pgx.Row
}

type txer interface {
	rowQuerier
	Exec(context.Context, string, ...any) (pgconn.CommandTag, error)
}

type Store struct{ pool *pgxpool.Pool }

func NewStore(pool *pgxpool.Pool) *Store { return &Store{pool: pool} }

func validCurrency(currency string) bool {
	return currency == "gold" || currency == "diamond" || currency == "banana"
}

// Values are normalized in the same range as the Unity InfiniCoin type.
func validValue(value Value) bool {
	return value.Base > 0 && value.Base < 1000 && value.KPower >= 0 &&
		!math.IsNaN(value.Base) && !math.IsInf(value.Base, 0)
}

func normalize(value Value) Value {
	if value.Base <= 0 || math.IsNaN(value.Base) {
		return Value{}
	}
	for value.Base >= 1000 {
		value.Base /= 1000
		value.KPower++
	}
	for value.Base < 1 && value.KPower > 0 {
		value.Base *= 1000
		value.KPower--
	}
	return value
}

func scaleDown(value float64, powers int64) float64 {
	if powers > 4 {
		return 0
	}
	return value / math.Pow(1000, float64(powers))
}

func compare(left, right Value) int {
	if left.KPower < right.KPower {
		return -1
	}
	if left.KPower > right.KPower {
		return 1
	}
	if left.Base < right.Base {
		return -1
	}
	if left.Base > right.Base {
		return 1
	}
	return 0
}

func add(left, right Value) Value {
	if left.KPower < right.KPower {
		left, right = right, left
	}
	return normalize(Value{Base: left.Base + scaleDown(right.Base, left.KPower-right.KPower), KPower: left.KPower})
}

func subtract(left, right Value) (Value, error) {
	if compare(left, right) < 0 {
		return Value{}, ErrInsufficientBalance
	}
	// Match InfiniCoin's four-power precision window. A much smaller debit is
	// ineffective, but it cannot make a balance negative.
	if left.KPower-right.KPower > 4 {
		return left, nil
	}
	return normalize(Value{Base: left.Base - scaleDown(right.Base, left.KPower-right.KPower), KPower: left.KPower}), nil
}

func valueFor(wallet *Wallet, currency string) *Value {
	switch currency {
	case "gold":
		return &wallet.Gold
	case "diamond":
		return &wallet.Diamond
	case "banana":
		return &wallet.Banana
	default:
		return nil
	}
}

func columns(currency string) (string, string, bool) {
	if !validCurrency(currency) {
		return "", "", false
	}
	return currency + "_base", currency + "_k_power", true
}

func WalletWithin(ctx context.Context, q rowQuerier, accountID string) (Wallet, error) {
	var wallet Wallet
	err := q.QueryRow(ctx, `SELECT gold_base, gold_k_power, diamond_base, diamond_k_power,
		banana_base, banana_k_power FROM progress WHERE account_id = $1`, accountID).Scan(
		&wallet.Gold.Base, &wallet.Gold.KPower, &wallet.Diamond.Base, &wallet.Diamond.KPower,
		&wallet.Banana.Base, &wallet.Banana.KPower)
	if errors.Is(err, pgx.ErrNoRows) {
		return Wallet{}, ErrNotFound
	}
	if err != nil {
		return Wallet{}, fmt.Errorf("economy: read wallet: %w", err)
	}
	return wallet, nil
}

func (s *Store) Wallet(ctx context.Context, accountID string) (Wallet, error) {
	return WalletWithin(ctx, s.pool, accountID)
}

func lockedWallet(ctx context.Context, tx txer, accountID string) (Wallet, error) {
	var wallet Wallet
	err := tx.QueryRow(ctx, `SELECT gold_base, gold_k_power, diamond_base, diamond_k_power,
		banana_base, banana_k_power FROM progress WHERE account_id = $1 FOR UPDATE`, accountID).Scan(
		&wallet.Gold.Base, &wallet.Gold.KPower, &wallet.Diamond.Base, &wallet.Diamond.KPower,
		&wallet.Banana.Base, &wallet.Banana.KPower)
	if errors.Is(err, pgx.ErrNoRows) {
		return Wallet{}, ErrNotFound
	}
	if err != nil {
		return Wallet{}, fmt.Errorf("economy: lock wallet: %w", err)
	}
	return wallet, nil
}

func writeValue(ctx context.Context, tx txer, accountID, currency string, value Value) error {
	baseColumn, powerColumn, ok := columns(currency)
	if !ok {
		return ErrInvalidRequest
	}
	if _, err := tx.Exec(ctx, `UPDATE progress SET `+baseColumn+` = $2, `+powerColumn+` = $3, updated_at = now() WHERE account_id = $1`, accountID, value.Base, value.KPower); err != nil {
		return fmt.Errorf("economy: write %s: %w", currency, err)
	}
	return nil
}

// CreditWithin adds a normalized value to a transaction held by the caller.
func CreditWithin(ctx context.Context, tx txer, accountID, currency string, value Value) (Wallet, error) {
	if !validCurrency(currency) || !validValue(value) {
		return Wallet{}, ErrInvalidRequest
	}
	wallet, err := lockedWallet(ctx, tx, accountID)
	if err != nil {
		return Wallet{}, err
	}
	current := valueFor(&wallet, currency)
	*current = add(*current, value)
	if err := writeValue(ctx, tx, accountID, currency, *current); err != nil {
		return Wallet{}, err
	}
	return wallet, nil
}

// CreditBananaPickupsWithin credits collected bananas at the account's own banana
// value, which is the same multiplier the client shows while the run is played.
// coinValueBoost mirrors GorillaSkinManager.GetAbilityRate(CoinValue): zero
// unless the equipped gorilla's ability is CoinValue, else (power*level+100)/100.
func coinValueBoost(ctx context.Context, tx txer, accountID string) (float64, error) {
	var boost float64
	err := tx.QueryRow(ctx, `SELECT (c.ability_power * o.level + 100) * 0.01
		FROM progress p
		JOIN skin_catalog c ON c.kind = 'gorilla' AND c.item_id = p.selected_skin_id
		JOIN skin_ownership o ON o.account_id = p.account_id AND o.kind = 'gorilla'
			AND o.item_id = p.selected_skin_id
		WHERE p.account_id = $1 AND c.ability_type = 3`, accountID).Scan(&boost)
	if errors.Is(err, pgx.ErrNoRows) {
		return 0, nil
	}
	if err != nil {
		return 0, fmt.Errorf("economy: read coin value boost: %w", err)
	}
	if boost < 0 {
		return 0, nil
	}
	return boost, nil
}

// CreditBananaPickupsWithin pays a settled run's bananas. coefSum is the summed
// per-pickup tier coefficient (Banana.GetCoinPower's gpCoef), so the gold credit
// mirrors the client: bananaValue * coefSum * (1 + CoinValue boost). coefSum of
// zero means no bananas were collected and is a no-op.
func CreditBananaPickupsWithin(ctx context.Context, tx txer, accountID string, coefSum float64) (Wallet, error) {
	if coefSum < 0 {
		return Wallet{}, ErrInvalidRequest
	}
	wallet, err := lockedWallet(ctx, tx, accountID)
	if err != nil {
		return Wallet{}, err
	}
	if coefSum == 0 {
		return wallet, nil
	}
	boost, err := coinValueBoost(ctx, tx, accountID)
	if err != nil {
		return Wallet{}, err
	}
	gain := normalize(Value{Base: wallet.Banana.Base * coefSum * (1 + boost), KPower: wallet.Banana.KPower})
	if gain.Base <= 0 {
		return wallet, nil
	}
	wallet.Gold = add(wallet.Gold, gain)
	if err := writeValue(ctx, tx, accountID, "gold", wallet.Gold); err != nil {
		return Wallet{}, err
	}
	return wallet, nil
}

// ClaimBananaValueWithin grows the account's banana multiplier by a lottery
// CoinValue prize. The server owns this value, so the prize commits here or the
// next wallet snapshot would clamp the client's display back down.
func ClaimBananaValueWithin(ctx context.Context, tx txer, accountID string, value Value) (Wallet, error) {
	if !validValue(value) {
		return Wallet{}, ErrInvalidRequest
	}
	wallet, err := lockedWallet(ctx, tx, accountID)
	if err != nil {
		return Wallet{}, err
	}
	wallet.Banana = add(wallet.Banana, value)
	if err := writeValue(ctx, tx, accountID, "banana", wallet.Banana); err != nil {
		return Wallet{}, err
	}
	return wallet, nil
}

// ClaimBananaValue credits a lottery CoinValue prize once per idempotency key.
func (s *Store) ClaimBananaValue(ctx context.Context, accountID string, value Value, key string) (Wallet, error) {
	if !validValue(value) || len(key) < 8 || len(key) > 128 {
		return Wallet{}, ErrInvalidRequest
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return Wallet{}, fmt.Errorf("economy: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	hash := sha256.Sum256([]byte(key))
	var stored []byte
	err = tx.QueryRow(ctx, `SELECT response FROM idempotency_receipts
		WHERE account_id = $1 AND scope = 'lottery/banana-value' AND key_hash = $2`, accountID, hash[:]).Scan(&stored)
	if err == nil {
		var receipt struct {
			Value  Value   `json:"value"`
			Wallet *Wallet `json:"wallet"`
		}
		if err := json.Unmarshal(stored, &receipt); err != nil {
			return Wallet{}, fmt.Errorf("economy: decode banana-value receipt: %w", err)
		}
		if receipt.Value != value {
			return Wallet{}, ErrIdempotencyConflict
		}
		if receipt.Wallet == nil {
			return WalletWithin(ctx, tx, accountID)
		}
		return *receipt.Wallet, nil
	}
	if !errors.Is(err, pgx.ErrNoRows) {
		return Wallet{}, fmt.Errorf("economy: read banana-value receipt: %w", err)
	}
	wallet, err := ClaimBananaValueWithin(ctx, tx, accountID, value)
	if err != nil {
		return Wallet{}, err
	}
	receipt, _ := json.Marshal(struct {
		Value  Value  `json:"value"`
		Wallet Wallet `json:"wallet"`
	}{value, wallet})
	if _, err := tx.Exec(ctx, `INSERT INTO idempotency_receipts (account_id, scope, key_hash, response)
		VALUES ($1, 'lottery/banana-value', $2, $3)`, accountID, hash[:], receipt); err != nil {
		return Wallet{}, fmt.Errorf("economy: write banana-value receipt: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return Wallet{}, fmt.Errorf("economy: commit: %w", err)
	}
	return wallet, nil
}

// DebitWithin subtracts a normalized value from a transaction held by the caller.
func DebitWithin(ctx context.Context, tx txer, accountID, currency string, value Value) (Wallet, error) {
	if !validCurrency(currency) || !validValue(value) {
		return Wallet{}, ErrInvalidRequest
	}
	wallet, err := lockedWallet(ctx, tx, accountID)
	if err != nil {
		return Wallet{}, err
	}
	current := valueFor(&wallet, currency)
	next, err := subtract(*current, value)
	if err != nil {
		return Wallet{}, err
	}
	*current = next
	if err := writeValue(ctx, tx, accountID, currency, next); err != nil {
		return Wallet{}, err
	}
	return wallet, nil
}

// DoubleWithin applies a card's current-balance doubling in the same transaction
// that consumes the card. A zero balance remains zero.
func DoubleWithin(ctx context.Context, tx txer, accountID, currency string) (Wallet, error) {
	if !validCurrency(currency) {
		return Wallet{}, ErrInvalidRequest
	}
	wallet, err := lockedWallet(ctx, tx, accountID)
	if err != nil {
		return Wallet{}, err
	}
	current := valueFor(&wallet, currency)
	*current = add(*current, *current)
	if current.Base > 0 {
		if err := writeValue(ctx, tx, accountID, currency, *current); err != nil {
			return Wallet{}, err
		}
	}
	return wallet, nil
}

func (s *Store) Credit(ctx context.Context, accountID, currency string, value Value) (Wallet, error) {
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return Wallet{}, fmt.Errorf("economy: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	wallet, err := CreditWithin(ctx, tx, accountID, currency, value)
	if err != nil {
		return Wallet{}, err
	}
	if err := tx.Commit(ctx); err != nil {
		return Wallet{}, fmt.Errorf("economy: commit: %w", err)
	}
	return wallet, nil
}

// ClaimBananaPickups credits a finished run's bananas once per idempotency key.
// Banana Rush has no validated run, so this is its only settlement path.
func (s *Store) ClaimBananaPickups(ctx context.Context, accountID string, count int, key string) (Wallet, error) {
	if count <= 0 || count > 100000 || len(key) < 8 || len(key) > 128 {
		return Wallet{}, ErrInvalidRequest
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return Wallet{}, fmt.Errorf("economy: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	hash := sha256.Sum256([]byte(key))
	var stored []byte
	err = tx.QueryRow(ctx, `SELECT response FROM idempotency_receipts
		WHERE account_id = $1 AND scope = 'run/bananas' AND key_hash = $2`, accountID, hash[:]).Scan(&stored)
	if err == nil {
		var receipt struct {
			Count  int     `json:"count"`
			Wallet *Wallet `json:"wallet"`
		}
		if err := json.Unmarshal(stored, &receipt); err != nil {
			return Wallet{}, fmt.Errorf("economy: decode banana receipt: %w", err)
		}
		if receipt.Count != count {
			return Wallet{}, ErrIdempotencyConflict
		}
		if receipt.Wallet == nil {
			return WalletWithin(ctx, tx, accountID)
		}
		return *receipt.Wallet, nil
	}
	if !errors.Is(err, pgx.ErrNoRows) {
		return Wallet{}, fmt.Errorf("economy: read banana receipt: %w", err)
	}
	// Banana Rush pickups have no tier positions, so they pay the base coefficient.
	if _, err := CreditBananaPickupsWithin(ctx, tx, accountID, float64(count)); err != nil {
		return Wallet{}, err
	}
	wallet, err := WalletWithin(ctx, tx, accountID)
	if err != nil {
		return Wallet{}, err
	}
	receipt, _ := json.Marshal(struct {
		Count  int    `json:"count"`
		Wallet Wallet `json:"wallet"`
	}{count, wallet})
	if _, err := tx.Exec(ctx, `INSERT INTO idempotency_receipts (account_id, scope, key_hash, response)
		VALUES ($1, 'run/bananas', $2, $3)`, accountID, hash[:], receipt); err != nil {
		return Wallet{}, fmt.Errorf("economy: write banana receipt: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return Wallet{}, fmt.Errorf("economy: commit: %w", err)
	}
	return wallet, nil
}

func (s *Store) Debit(ctx context.Context, accountID, currency string, value Value, key string) (Wallet, error) {
	if len(key) < 8 || len(key) > 128 {
		return Wallet{}, ErrInvalidRequest
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return Wallet{}, fmt.Errorf("economy: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	hash := sha256.Sum256([]byte(key))
	var stored []byte
	err = tx.QueryRow(ctx, `SELECT response FROM idempotency_receipts
		WHERE account_id = $1 AND scope = 'wallet/' || $2 AND key_hash = $3`, accountID, currency, hash[:]).Scan(&stored)
	if err == nil {
		var receipt struct {
			Currency string  `json:"currency"`
			Value    Value   `json:"value"`
			Wallet   *Wallet `json:"wallet"`
		}
		if err := json.Unmarshal(stored, &receipt); err != nil {
			return Wallet{}, fmt.Errorf("economy: decode debit receipt: %w", err)
		}
		if receipt.Currency != currency || receipt.Value != value {
			return Wallet{}, ErrIdempotencyConflict
		}
		if receipt.Wallet == nil {
			return WalletWithin(ctx, tx, accountID)
		}
		return *receipt.Wallet, nil
	}
	if !errors.Is(err, pgx.ErrNoRows) {
		return Wallet{}, fmt.Errorf("economy: read receipt: %w", err)
	}
	wallet, err := DebitWithin(ctx, tx, accountID, currency, value)
	if err != nil {
		return Wallet{}, err
	}
	receipt, _ := json.Marshal(struct {
		Currency string `json:"currency"`
		Value    Value  `json:"value"`
		Wallet   Wallet `json:"wallet"`
	}{currency, value, wallet})
	if _, err := tx.Exec(ctx, `INSERT INTO idempotency_receipts (account_id, scope, key_hash, response)
		VALUES ($1, 'wallet/' || $2, $3, $4)`, accountID, currency, hash[:], receipt); err != nil {
		return Wallet{}, fmt.Errorf("economy: write receipt: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return Wallet{}, fmt.Errorf("economy: commit: %w", err)
	}
	return wallet, nil
}
