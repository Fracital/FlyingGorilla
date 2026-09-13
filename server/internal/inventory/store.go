// Package inventory is the Postgres-backed store for owned items and chest
// opening. A draw, the item it grants, and its receipt all commit together, so
// a retry or a crash can never pay out twice.
package inventory

import (
	"context"
	"crypto/rand"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"math/big"

	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"

	"fg-api/internal/economy"
	"fg-api/internal/loot"
)

var (
	ErrInvalidRequest      = errors.New("inventory: valid item instances and idempotency key required")
	ErrItemNotOwned        = errors.New("inventory: no remaining owned container")
	ErrKeyNotOwned         = errors.New("inventory: a remaining owned matching key is required")
	ErrUnknownTable        = errors.New("inventory: no configured table for this item")
	ErrRulesUnavailable    = errors.New("inventory: no approved loot tables configured")
	ErrInventoryLimit      = errors.New("inventory: reward would exceed inventory limit")
	ErrIdempotencyConflict = errors.New("inventory: idempotency key reused with a different request")
)

const maxUses = 2147483647

// Item is one owned stack.
type Item struct {
	ItemID        string `json:"item_id"`
	InstanceID    string `json:"instance_id"`
	RemainingUses int    `json:"remaining_uses"`
}

type Stack struct {
	InstanceID    string `json:"instance_id"`
	RemainingUses int    `json:"remaining_uses"`
}

type OpenRequest struct {
	InstanceID     string `json:"instance_id"`
	KeyInstanceID  string `json:"key_instance_id"`
	IdempotencyKey string `json:"idempotency_key"`
}

type OpenReply struct {
	Container    Stack  `json:"container"`
	Key          *Stack `json:"key,omitempty"`
	GrantedItems []Item `json:"granted_items"`
	Inventory    []Item `json:"inventory"`
	Source       string `json:"source"`
	Revision     string `json:"revision"`
}

type ConsumeRequest struct {
	InstanceID     string `json:"instance_id"`
	IdempotencyKey string `json:"idempotency_key"`
}

type ConsumeReply struct {
	Consumed Item           `json:"consumed"`
	Wallet   economy.Wallet `json:"wallet"`
}

type Store struct {
	pool *pgxpool.Pool
}

func NewStore(pool *pgxpool.Pool) *Store { return &Store{pool: pool} }

func validKey(value string) bool { return len(value) >= 8 && len(value) <= 128 }

// newInstanceID matches the identifier charset the schema's CHECK enforces.
func newInstanceID() (string, error) {
	var raw [16]byte
	if _, err := rand.Read(raw[:]); err != nil {
		return "", fmt.Errorf("inventory: read random: %w", err)
	}
	return hex.EncodeToString(raw[:]), nil
}

// List returns every stack the account still owns.
func (s *Store) List(ctx context.Context, accountID string) ([]Item, error) {
	rows, err := s.pool.Query(ctx,
		`SELECT item_id, instance_id, remaining_uses FROM inventory_items
		WHERE account_id = $1 AND remaining_uses > 0 ORDER BY instance_id`, accountID)
	if err != nil {
		return nil, fmt.Errorf("inventory: list: %w", err)
	}
	defer rows.Close()
	items := make([]Item, 0)
	for rows.Next() {
		var item Item
		if err := rows.Scan(&item.ItemID, &item.InstanceID, &item.RemainingUses); err != nil {
			return nil, fmt.Errorf("inventory: scan item: %w", err)
		}
		items = append(items, item)
	}
	if err := rows.Err(); err != nil {
		return nil, fmt.Errorf("inventory: list: %w", err)
	}
	return items, nil
}

// Grant adds uses to an account's stack of an item, creating one if needed.
func (s *Store) Grant(ctx context.Context, accountID, itemID string, quantity int) (Item, error) {
	if !loot.ValidID(itemID) || quantity < 1 || quantity > maxUses {
		return Item{}, ErrInvalidRequest
	}
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return Item{}, fmt.Errorf("inventory: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	item, err := grantWithin(ctx, tx, accountID, itemID, quantity)
	if err != nil {
		return Item{}, err
	}
	if err := tx.Commit(ctx); err != nil {
		return Item{}, fmt.Errorf("inventory: commit: %w", err)
	}
	return item, nil
}

// Consume doubles the balance associated with a doubling card in the same
// transaction that decrements its remaining use.
func (s *Store) Consume(ctx context.Context, accountID string, request ConsumeRequest, wallet *economy.Store) (ConsumeReply, error) {
	if !loot.ValidID(request.InstanceID) || !validKey(request.IdempotencyKey) || wallet == nil {
		return ConsumeReply{}, ErrInvalidRequest
	}
	hash := sha256.Sum256([]byte(request.IdempotencyKey))
	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return ConsumeReply{}, fmt.Errorf("inventory: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()
	var stored []byte
	err = tx.QueryRow(ctx, `SELECT response FROM idempotency_receipts
		WHERE account_id = $1 AND scope = 'inventory/consume' AND key_hash = $2`, accountID, hash[:]).Scan(&stored)
	if err == nil {
		var identity struct {
			InstanceID string       `json:"instance_id"`
			Reply      ConsumeReply `json:"reply"`
		}
		if json.Unmarshal(stored, &identity) != nil {
			return ConsumeReply{}, fmt.Errorf("inventory: decode consume receipt")
		}
		if identity.InstanceID != request.InstanceID {
			return ConsumeReply{}, ErrIdempotencyConflict
		}
		return identity.Reply, nil
	}
	if !errors.Is(err, pgx.ErrNoRows) {
		return ConsumeReply{}, fmt.Errorf("inventory: read consume receipt: %w", err)
	}

	var item Item
	err = tx.QueryRow(ctx, `SELECT item_id, instance_id, remaining_uses FROM inventory_items
		WHERE account_id = $1 AND instance_id = $2`, accountID, request.InstanceID).
		Scan(&item.ItemID, &item.InstanceID, &item.RemainingUses)
	if errors.Is(err, pgx.ErrNoRows) || item.RemainingUses < 1 {
		return ConsumeReply{}, ErrItemNotOwned
	}
	if err != nil {
		return ConsumeReply{}, fmt.Errorf("inventory: read consumable: %w", err)
	}
	currency := ""
	switch item.ItemID {
	case "gold_x2":
		currency = "gold"
	case "diamond_x2":
		currency = "diamond"
	default:
		return ConsumeReply{}, ErrRulesUnavailable
	}
	walletSnapshot, err := economy.DoubleWithin(ctx, tx, accountID, currency)
	if err != nil {
		return ConsumeReply{}, err
	}
	// Another request using the same key may have committed while this request
	// waited for the account progress row. Its receipt is authoritative; the
	// enclosing rollback undoes the speculative wallet mutation below.
	err = tx.QueryRow(ctx, `SELECT response FROM idempotency_receipts
		WHERE account_id = $1 AND scope = 'inventory/consume' AND key_hash = $2`, accountID, hash[:]).Scan(&stored)
	if err == nil {
		var identity struct {
			InstanceID string       `json:"instance_id"`
			Reply      ConsumeReply `json:"reply"`
		}
		if json.Unmarshal(stored, &identity) != nil {
			return ConsumeReply{}, fmt.Errorf("inventory: decode consume receipt")
		}
		if identity.InstanceID != request.InstanceID {
			return ConsumeReply{}, ErrIdempotencyConflict
		}
		return identity.Reply, nil
	}
	if !errors.Is(err, pgx.ErrNoRows) {
		return ConsumeReply{}, fmt.Errorf("inventory: reread consume receipt: %w", err)
	}
	// The wallet row is locked now, so take the item lock in the same order used
	// by other account mutations and re-check its current ownership.
	err = tx.QueryRow(ctx, `SELECT item_id, instance_id, remaining_uses FROM inventory_items
		WHERE account_id = $1 AND instance_id = $2 FOR UPDATE`, accountID, request.InstanceID).
		Scan(&item.ItemID, &item.InstanceID, &item.RemainingUses)
	if errors.Is(err, pgx.ErrNoRows) || item.RemainingUses < 1 {
		return ConsumeReply{}, ErrItemNotOwned
	}
	if err != nil {
		return ConsumeReply{}, fmt.Errorf("inventory: lock consumable: %w", err)
	}
	item.RemainingUses--
	if _, err := tx.Exec(ctx, `UPDATE inventory_items SET remaining_uses = $3
		WHERE account_id = $1 AND instance_id = $2`, accountID, item.InstanceID, item.RemainingUses); err != nil {
		return ConsumeReply{}, fmt.Errorf("inventory: consume item: %w", err)
	}
	reply := ConsumeReply{
		Consumed: Item{ItemID: item.ItemID, InstanceID: item.InstanceID, RemainingUses: item.RemainingUses},
		Wallet:   walletSnapshot,
	}
	receipt, _ := json.Marshal(map[string]any{
		"instance_id": request.InstanceID,
		"reply":       reply,
	})
	if _, err := tx.Exec(ctx, `INSERT INTO idempotency_receipts (account_id, scope, key_hash, response)
		VALUES ($1, 'inventory/consume', $2, $3)`, accountID, hash[:], receipt); err != nil {
		return ConsumeReply{}, fmt.Errorf("inventory: write consume receipt: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return ConsumeReply{}, fmt.Errorf("inventory: commit: %w", err)
	}
	return reply, nil
}

func grantWithin(ctx context.Context, tx pgx.Tx, accountID, itemID string, quantity int) (Item, error) {
	var existing Item
	err := tx.QueryRow(ctx,
		`SELECT item_id, instance_id, remaining_uses FROM inventory_items
		WHERE account_id = $1 AND item_id = $2 ORDER BY instance_id LIMIT 1`,
		accountID, itemID).Scan(&existing.ItemID, &existing.InstanceID, &existing.RemainingUses)
	if err != nil && !errors.Is(err, pgx.ErrNoRows) {
		return Item{}, fmt.Errorf("inventory: find stack: %w", err)
	}
	if errors.Is(err, pgx.ErrNoRows) {
		instance, idErr := newInstanceID()
		if idErr != nil {
			return Item{}, idErr
		}
		if _, err := tx.Exec(ctx,
			`INSERT INTO inventory_items (account_id, instance_id, item_id, remaining_uses)
			VALUES ($1, $2, $3, $4)`, accountID, instance, itemID, quantity); err != nil {
			return Item{}, fmt.Errorf("inventory: insert stack: %w", err)
		}
		return Item{ItemID: itemID, InstanceID: instance, RemainingUses: quantity}, nil
	}
	if existing.RemainingUses > maxUses-quantity {
		return Item{}, ErrInventoryLimit
	}
	existing.RemainingUses += quantity
	if _, err := tx.Exec(ctx,
		`UPDATE inventory_items SET remaining_uses = $3
		WHERE account_id = $1 AND instance_id = $2`,
		accountID, existing.InstanceID, existing.RemainingUses); err != nil {
		return Item{}, fmt.Errorf("inventory: update stack: %w", err)
	}
	return existing, nil
}

// OpenContainer consumes a container (and its key, when the table needs one)
// and grants one weighted reward.
func (s *Store) OpenContainer(ctx context.Context, accountID string, request OpenRequest, config *loot.Config) (OpenReply, error) {
	if !loot.ValidID(request.InstanceID) ||
		(request.KeyInstanceID != "" && !loot.ValidID(request.KeyInstanceID)) ||
		!validKey(request.IdempotencyKey) {
		return OpenReply{}, ErrInvalidRequest
	}
	keyHash := sha256.Sum256([]byte(request.IdempotencyKey))

	tx, err := s.pool.Begin(ctx)
	if err != nil {
		return OpenReply{}, fmt.Errorf("inventory: begin: %w", err)
	}
	defer func() { _ = tx.Rollback(context.WithoutCancel(ctx)) }()

	// Locking the account's whole inventory in a stable order keeps concurrent
	// opens from interleaving into a double grant.
	if _, err := tx.Exec(ctx,
		`SELECT 1 FROM inventory_items WHERE account_id = $1 ORDER BY instance_id FOR UPDATE`,
		accountID); err != nil {
		return OpenReply{}, fmt.Errorf("inventory: lock: %w", err)
	}

	var receipt []byte
	err = tx.QueryRow(ctx,
		`SELECT response FROM idempotency_receipts
		WHERE account_id = $1 AND scope = 'inventory/open' AND key_hash = $2`,
		accountID, keyHash[:]).Scan(&receipt)
	if err == nil {
		var stored struct {
			InstanceID    string    `json:"instance_id"`
			KeyInstanceID string    `json:"key_instance_id"`
			Reply         OpenReply `json:"reply"`
		}
		if err := json.Unmarshal(receipt, &stored); err != nil {
			return OpenReply{}, fmt.Errorf("inventory: decode receipt: %w", err)
		}
		if stored.InstanceID != request.InstanceID || stored.KeyInstanceID != request.KeyInstanceID {
			return OpenReply{}, ErrIdempotencyConflict
		}
		return stored.Reply, nil
	}
	if !errors.Is(err, pgx.ErrNoRows) {
		return OpenReply{}, fmt.Errorf("inventory: read receipt: %w", err)
	}

	var container Item
	err = tx.QueryRow(ctx,
		`SELECT item_id, instance_id, remaining_uses FROM inventory_items
		WHERE account_id = $1 AND instance_id = $2`,
		accountID, request.InstanceID).Scan(&container.ItemID, &container.InstanceID, &container.RemainingUses)
	if errors.Is(err, pgx.ErrNoRows) {
		return OpenReply{}, ErrItemNotOwned
	}
	if err != nil {
		return OpenReply{}, fmt.Errorf("inventory: read container: %w", err)
	}
	if container.RemainingUses < 1 {
		return OpenReply{}, ErrItemNotOwned
	}
	// Fail closed before anything is consumed: an unconfigured server must not
	// destroy a container it cannot pay out for.
	if config == nil {
		return OpenReply{}, ErrRulesUnavailable
	}
	table, err := config.Table(container.ItemID)
	if err != nil {
		return OpenReply{}, ErrUnknownTable
	}

	var keyItem Item
	if table.KeyID != "" {
		if request.KeyInstanceID == "" || request.KeyInstanceID == request.InstanceID {
			return OpenReply{}, ErrKeyNotOwned
		}
		err = tx.QueryRow(ctx,
			`SELECT item_id, instance_id, remaining_uses FROM inventory_items
			WHERE account_id = $1 AND instance_id = $2`,
			accountID, request.KeyInstanceID).Scan(&keyItem.ItemID, &keyItem.InstanceID, &keyItem.RemainingUses)
		if errors.Is(err, pgx.ErrNoRows) {
			return OpenReply{}, ErrKeyNotOwned
		}
		if err != nil {
			return OpenReply{}, fmt.Errorf("inventory: read key: %w", err)
		}
		if keyItem.RemainingUses < 1 || keyItem.ItemID != table.KeyID {
			return OpenReply{}, ErrKeyNotOwned
		}
	} else if request.KeyInstanceID != "" {
		return OpenReply{}, ErrInvalidRequest
	}

	// crypto/rand rather than the shared PRNG: a loot draw must not be
	// predictable from anything the client chooses, including its own key.
	draw, err := rand.Int(rand.Reader, big.NewInt(table.TotalWeight))
	if err != nil {
		return OpenReply{}, fmt.Errorf("inventory: draw: %w", err)
	}
	selected, err := table.SelectReward(draw.Int64())
	if err != nil {
		return OpenReply{}, err
	}

	granted, err := grantWithin(ctx, tx, accountID, selected.ItemID, selected.Quantity)
	if err != nil {
		return OpenReply{}, err
	}

	container.RemainingUses--
	if _, err := tx.Exec(ctx,
		`UPDATE inventory_items SET remaining_uses = $3 WHERE account_id = $1 AND instance_id = $2`,
		accountID, container.InstanceID, container.RemainingUses); err != nil {
		return OpenReply{}, fmt.Errorf("inventory: consume container: %w", err)
	}

	reply := OpenReply{
		Container:    Stack{InstanceID: container.InstanceID, RemainingUses: container.RemainingUses},
		GrantedItems: []Item{{ItemID: selected.ItemID, InstanceID: granted.InstanceID, RemainingUses: selected.Quantity}},
		Source:       config.Source,
		Revision:     config.Revision,
	}
	if table.KeyID != "" {
		keyItem.RemainingUses--
		if _, err := tx.Exec(ctx,
			`UPDATE inventory_items SET remaining_uses = $3 WHERE account_id = $1 AND instance_id = $2`,
			accountID, keyItem.InstanceID, keyItem.RemainingUses); err != nil {
			return OpenReply{}, fmt.Errorf("inventory: consume key: %w", err)
		}
		reply.Key = &Stack{InstanceID: keyItem.InstanceID, RemainingUses: keyItem.RemainingUses}
	}

	snapshot, err := listWithin(ctx, tx, accountID)
	if err != nil {
		return OpenReply{}, err
	}
	reply.Inventory = snapshot

	stored, err := json.Marshal(map[string]any{
		"instance_id":     request.InstanceID,
		"key_instance_id": request.KeyInstanceID,
		"reply":           reply,
	})
	if err != nil {
		return OpenReply{}, fmt.Errorf("inventory: encode receipt: %w", err)
	}
	if _, err := tx.Exec(ctx,
		`INSERT INTO idempotency_receipts (account_id, scope, key_hash, response)
		VALUES ($1, 'inventory/open', $2, $3)`, accountID, keyHash[:], stored); err != nil {
		return OpenReply{}, fmt.Errorf("inventory: insert receipt: %w", err)
	}
	if err := tx.Commit(ctx); err != nil {
		return OpenReply{}, fmt.Errorf("inventory: commit: %w", err)
	}
	return reply, nil
}

func listWithin(ctx context.Context, tx pgx.Tx, accountID string) ([]Item, error) {
	rows, err := tx.Query(ctx,
		`SELECT item_id, instance_id, remaining_uses FROM inventory_items
		WHERE account_id = $1 AND remaining_uses > 0 ORDER BY instance_id`, accountID)
	if err != nil {
		return nil, fmt.Errorf("inventory: snapshot: %w", err)
	}
	defer rows.Close()
	items := make([]Item, 0)
	for rows.Next() {
		var item Item
		if err := rows.Scan(&item.ItemID, &item.InstanceID, &item.RemainingUses); err != nil {
			return nil, fmt.Errorf("inventory: scan snapshot: %w", err)
		}
		items = append(items, item)
	}
	if err := rows.Err(); err != nil {
		return nil, fmt.Errorf("inventory: snapshot: %w", err)
	}
	return items, nil
}
