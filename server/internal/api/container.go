package api

import (
	"context"
	"crypto/rand"
	"encoding/json"
	"errors"
	"io"
	"math/big"
	"sort"
	"strings"

	bolt "go.etcd.io/bbolt"
)

type LootReward struct {
	ItemID   string `json:"item_id"`
	Quantity int    `json:"quantity"`
	Weight   int64  `json:"weight"`
}

type LootTable struct {
	ContainerID string       `json:"container_id"`
	KeyID       string       `json:"key_id"`
	Rewards     []LootReward `json:"rewards"`
	totalWeight int64
}

func (table LootTable) selectReward(position int64) (LootReward, error) {
	if position < 0 || position >= table.totalWeight {
		return LootReward{}, errors.New("loot draw out of range")
	}
	for _, reward := range table.Rewards {
		if position < reward.Weight {
			return reward, nil
		}
		position -= reward.Weight
	}
	return LootReward{}, errors.New("invalid loot distribution")
}

type LootConfig struct {
	source   string
	revision string
	tables   map[string]LootTable
}

func LoadLootConfig(reader io.Reader) (*LootConfig, error) {
	var document struct {
		Source         string      `json:"source"`
		Revision       string      `json:"revision"`
		AllowedItemIDs []string    `json:"allowed_item_ids"`
		Tables         []LootTable `json:"tables"`
	}
	data, err := io.ReadAll(io.LimitReader(reader, (1<<20)+1))
	if err != nil {
		return nil, err
	}
	if len(data) > 1<<20 {
		return nil, errors.New("loot configuration exceeds size limit")
	}
	decoder := json.NewDecoder(strings.NewReader(string(data)))
	decoder.DisallowUnknownFields()
	if err := decoder.Decode(&document); err != nil {
		return nil, err
	}
	if decoder.Decode(new(any)) != io.EOF {
		return nil, errors.New("expected one loot configuration")
	}
	if strings.TrimSpace(document.Source) == "" || !lootID(document.Revision) || len(document.AllowedItemIDs) == 0 || len(document.AllowedItemIDs) > 1024 || len(document.Tables) == 0 || len(document.Tables) > 128 {
		return nil, errors.New("loot provenance, revision, allowlist and tables required")
	}
	allowed := make(map[string]bool)
	for _, itemID := range document.AllowedItemIDs {
		if !lootID(itemID) || allowed[itemID] {
			return nil, errors.New("invalid or duplicate allowed item")
		}
		allowed[itemID] = true
	}
	config := &LootConfig{source: document.Source, revision: document.Revision, tables: make(map[string]LootTable)}
	for _, table := range document.Tables {
		if !allowed[table.ContainerID] || (table.KeyID != "" && (!allowed[table.KeyID] || table.KeyID == table.ContainerID)) || len(table.Rewards) == 0 || len(table.Rewards) > 1024 {
			return nil, errors.New("invalid loot table or key")
		}
		if _, exists := config.tables[table.ContainerID]; exists {
			return nil, errors.New("duplicate container table")
		}
		seen := make(map[string]bool)
		for _, reward := range table.Rewards {
			if (reward.ItemID != "gold_x2" && reward.ItemID != "diamond_x2") || !allowed[reward.ItemID] || seen[reward.ItemID] || reward.ItemID == table.ContainerID || reward.ItemID == table.KeyID || reward.Quantity < 1 || reward.Quantity > 2147483647 || reward.Weight < 1 || reward.Weight > 1000000000 {
				return nil, errors.New("invalid loot reward")
			}
			seen[reward.ItemID] = true
			table.totalWeight += reward.Weight
		}
		config.tables[table.ContainerID] = table
	}
	return config, nil
}

func lootID(value string) bool {
	if len(value) == 0 || len(value) > 128 {
		return false
	}
	for _, char := range value {
		if !(char >= 'a' && char <= 'z' || char >= 'A' && char <= 'Z' || char >= '0' && char <= '9' || char == '_' || char == '-' || char == '.') {
			return false
		}
	}
	return true
}

type OpenContainerRequest struct {
	InstanceID     string `json:"instance_id"`
	KeyInstanceID  string `json:"key_instance_id"`
	IdempotencyKey string `json:"idempotency_key"`
}

type OpenContainerReply struct {
	Container    ConsumeResult   `json:"container"`
	Key          *ConsumeResult  `json:"key,omitempty"`
	GrantedItems []InventoryItem `json:"granted_items"`
	Inventory    []InventoryItem `json:"inventory"`
	Source       string          `json:"source"`
	Revision     string          `json:"revision"`
}

type containerReceipt struct {
	InstanceID    string
	KeyInstanceID string
	Reply         OpenContainerReply
}

func inventorySnapshot(items map[string]InventoryItem) []InventoryItem {
	result := make([]InventoryItem, 0, len(items))
	for _, item := range items {
		if item.RemainingUses > 0 {
			result = append(result, item)
		}
	}
	sort.Slice(result, func(first, second int) bool { return result[first].InstanceID < result[second].InstanceID })
	return result
}

func (store *Store) OpenContainer(ctx context.Context, owner string, request OpenContainerRequest, config *LootConfig) (OpenContainerReply, error) {
	var reply OpenContainerReply
	if !lootID(request.InstanceID) || (request.KeyInstanceID != "" && !lootID(request.KeyInstanceID)) || !validIdempotency(request.IdempotencyKey) {
		return reply, fault(400, "invalid_request", "Valid item instances and idempotency key required")
	}
	err := store.update(ctx, func(tx *bolt.Tx) error {
		var player playerRecord
		if err := get(tx, "players", owner, &player); err != nil {
			return err
		}
		receiptKey := digest(request.IdempotencyKey)
		if previous, exists := player.Opens[receiptKey]; exists {
			if previous.InstanceID != request.InstanceID || previous.KeyInstanceID != request.KeyInstanceID {
				return fault(409, "idempotency_conflict", "Opening key belongs to another request")
			}
			reply = previous.Reply
			return nil
		}
		container, owned := player.Items[request.InstanceID]
		if !owned || container.RemainingUses < 1 {
			return fault(404, "item_not_owned", "No remaining owned container")
		}
		if config == nil {
			return fault(501, "container_rules_unavailable", "No approved loot tables configured; no item was consumed")
		}
		table, exists := config.tables[container.ItemID]
		if !exists {
			return fault(422, "unknown_container_table", "No configured table for this item; no item was consumed")
		}
		var keyItem InventoryItem
		if table.KeyID != "" {
			keyItem, owned = player.Items[request.KeyInstanceID]
			if !owned || keyItem.RemainingUses < 1 || keyItem.ItemID != table.KeyID || request.InstanceID == request.KeyInstanceID {
				return fault(409, "key_not_owned", "A remaining owned matching key is required")
			}
		} else if request.KeyInstanceID != "" {
			return fault(400, "invalid_request", "This container does not use a key")
		}
		draw, err := rand.Int(rand.Reader, big.NewInt(table.totalWeight))
		if err != nil {
			return err
		}
		selected, err := table.selectReward(draw.Int64())
		if err != nil {
			return err
		}
		var granted InventoryItem
		for _, item := range inventorySnapshot(player.Items) {
			if item.ItemID == selected.ItemID {
				granted = item
				break
			}
		}
		if granted.InstanceID == "" {
			instance, err := randomID()
			if err != nil {
				return err
			}
			if _, exists := player.Items[instance]; exists {
				return errors.New("inventory instance collision")
			}
			granted = InventoryItem{ItemID: selected.ItemID, InstanceID: instance}
		}
		if granted.RemainingUses > 2147483647-selected.Quantity {
			return fault(409, "inventory_limit", "Reward would exceed inventory limit")
		}
		granted.RemainingUses += selected.Quantity
		container.RemainingUses--
		player.Items[request.InstanceID] = container
		if table.KeyID != "" {
			keyItem.RemainingUses--
			player.Items[request.KeyInstanceID] = keyItem
			reply.Key = &ConsumeResult{keyItem.InstanceID, keyItem.RemainingUses}
		}
		player.Items[granted.InstanceID] = granted
		reply.Container = ConsumeResult{container.InstanceID, container.RemainingUses}
		reply.GrantedItems = []InventoryItem{{ItemID: selected.ItemID, InstanceID: granted.InstanceID, RemainingUses: selected.Quantity}}
		reply.Inventory = inventorySnapshot(player.Items)
		reply.Source, reply.Revision = config.source, config.revision
		if player.Opens == nil {
			player.Opens = make(map[string]containerReceipt)
		}
		player.Opens[receiptKey] = containerReceipt{request.InstanceID, request.KeyInstanceID, reply}
		return put(tx, "players", owner, player)
	})
	if err != nil {
		return OpenContainerReply{}, err
	}
	return reply, nil
}
