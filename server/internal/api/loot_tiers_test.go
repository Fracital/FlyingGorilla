package api

import (
	"context"
	"os"
	"reflect"
	"strings"
	"testing"

	bolt "go.etcd.io/bbolt"
)

func tiersJSON(t *testing.T) string {
	t.Helper()
	data, err := os.ReadFile("../../config/loot-tiers-v1.json")
	if err != nil {
		t.Fatal(err)
	}
	return string(data)
}

func tiersLoot(t *testing.T) *LootConfig {
	t.Helper()
	config, err := LoadLootConfig(strings.NewReader(tiersJSON(t)))
	if err != nil {
		t.Fatal(err)
	}
	return config
}

func TestTierTableDistributions(t *testing.T) {
	config := tiersLoot(t)
	if config.revision != "tiers-2026-09-09-v1" || len(config.tables) != 3 {
		t.Fatal("unexpected tier provenance or tables", config)
	}
	for _, expected := range []struct {
		container string
		key       string
		rewards   []LootReward
	}{
		{"chest_0", "", []LootReward{{"gold_x2", 1, 70}, {"diamond_x2", 1, 30}}},
		{"chest_1", "", []LootReward{{"gold_x2", 2, 55}, {"diamond_x2", 1, 45}}},
		{"chest_2", "chest_key_2", []LootReward{{"gold_x2", 3, 40}, {"diamond_x2", 2, 60}}},
	} {
		table := config.tables[expected.container]
		if table.ContainerID != expected.container || table.KeyID != expected.key || table.totalWeight != 100 || !reflect.DeepEqual(table.Rewards, expected.rewards) {
			t.Fatal("unexpected tier balance", table)
		}
		counts := make(map[string]int)
		for position := int64(0); position < 100; position++ {
			reward, err := table.selectReward(position)
			if err != nil {
				t.Fatal(err)
			}
			counts[reward.ItemID]++
		}
		if counts[expected.rewards[0].ItemID] != int(expected.rewards[0].Weight) || counts[expected.rewards[1].ItemID] != int(expected.rewards[1].Weight) {
			t.Fatal(expected.container, counts)
		}
		for _, position := range []int64{-1, 100} {
			if _, err := table.selectReward(position); err == nil {
				t.Fatal("accepted out-of-range draw", expected.container, position)
			}
		}
	}
}

func TestTiersRejectInvalidVariants(t *testing.T) {
	data := tiersJSON(t)
	for name, invalid := range map[string]string{
		"duplicate_container": strings.Replace(data, `"container_id": "chest_1"`, `"container_id": "chest_0"`, 1),
		"unallowed_key":       strings.Replace(data, `"key_id": "chest_key_2"`, `"key_id": "missing_key"`, 1),
		"self_key":            strings.Replace(data, `"key_id": "chest_key_2"`, `"key_id": "chest_2"`, 1),
		"container_reward":    strings.Replace(data, `"item_id": "gold_x2", "quantity": 2`, `"item_id": "chest_0", "quantity": 2`, 1),
		"zero_quantity":       strings.Replace(data, `"quantity": 3`, `"quantity": 0`, 1),
		"trailing_document":   data + `{}`,
	} {
		t.Run(name, func(t *testing.T) {
			if invalid == data {
				t.Fatal("test mutation did not match shipped JSON")
			}
			if _, err := LoadLootConfig(strings.NewReader(invalid)); err == nil {
				t.Fatal("accepted invalid tier configuration")
			}
		})
	}
}

func TestTierOpensGrantConfiguredQuantities(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Tier owner")
	if err := fixture.store.update(context.Background(), func(tx *bolt.Tx) error {
		var record playerRecord
		if err := get(tx, "players", player.Player.ID, &record); err != nil {
			return err
		}
		record.Items = map[string]InventoryItem{
			"tier1": {ItemID: "chest_1", InstanceID: "tier1", RemainingUses: 1},
			"tier2": {ItemID: "chest_2", InstanceID: "tier2", RemainingUses: 1},
			"key2":  {ItemID: "chest_key_2", InstanceID: "key2", RemainingUses: 1},
		}
		return put(tx, "players", player.Player.ID, record)
	}); err != nil {
		t.Fatal(err)
	}
	fixture.handler = newHTTPTestHandler(fixture.store, HTTPConfig{Loot: tiersLoot(t)})

	before := containerPlayerBytes(t, fixture.store, player.Player.ID)
	expectError(t, call(fixture.handler, "POST", "/v1/inventory/open", player.Token, map[string]any{"instance_id": "tier2", "idempotency_key": "no-key"}), 409, "key_not_owned")
	if before != containerPlayerBytes(t, fixture.store, player.Player.ID) {
		t.Fatal("keyless tier 2 open mutated inventory")
	}

	for _, open := range []struct {
		body     map[string]any
		gold     int
		diamond  int
		usesKey  bool
		contains string
	}{
		{map[string]any{"instance_id": "tier1", "idempotency_key": "tier-one"}, 2, 1, false, "chest_1"},
		{map[string]any{"instance_id": "tier2", "key_instance_id": "key2", "idempotency_key": "tier-two"}, 3, 2, true, "chest_2"},
	} {
		reply := unpack[OpenContainerReply](t, call(fixture.handler, "POST", "/v1/inventory/open", player.Token, open.body))
		if reply.Container.RemainingUses != 0 || len(reply.GrantedItems) != 1 || reply.Revision != "tiers-2026-09-09-v1" {
			t.Fatal(open.contains, reply)
		}
		if (open.usesKey && (reply.Key == nil || reply.Key.RemainingUses != 0)) || (!open.usesKey && reply.Key != nil) {
			t.Fatal("unexpected key consumption", open.contains, reply)
		}
		granted := reply.GrantedItems[0]
		want := open.gold
		if granted.ItemID == "diamond_x2" {
			want = open.diamond
		} else if granted.ItemID != "gold_x2" {
			t.Fatal("unsupported tier reward", granted)
		}
		if granted.RemainingUses != want {
			t.Fatal("unexpected tier reward quantity", open.contains, granted)
		}
	}
}
