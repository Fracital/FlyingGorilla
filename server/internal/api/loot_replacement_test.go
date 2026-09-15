package api

import (
	"context"
	"encoding/json"
	"os"
	"reflect"
	"strings"
	"testing"

	bolt "go.etcd.io/bbolt"
)

func replacementJSON(t *testing.T) string {
	t.Helper()
	data, err := os.ReadFile("../../config/loot-replacement-v1.json")
	if err != nil {
		t.Fatal(err)
	}
	return string(data)
}

func replacementLoot(t *testing.T) *LootConfig {
	t.Helper()
	config, err := LoadLootConfig(strings.NewReader(replacementJSON(t)))
	if err != nil {
		t.Fatal(err)
	}
	return config
}

func TestReplacementTableDistribution(t *testing.T) {
	config := replacementLoot(t)
	if config.source != "user-authorized replacement for lost loot table; new balance, not original" || config.revision != "replacement-2026-09-08-v1" || len(config.tables) != 1 {
		t.Fatal("unexpected replacement provenance or tables", config)
	}
	var document struct {
		AllowedItemIDs []string `json:"allowed_item_ids"`
	}
	if err := json.Unmarshal([]byte(replacementJSON(t)), &document); err != nil {
		t.Fatal(err)
	}
	if !reflect.DeepEqual(document.AllowedItemIDs, []string{"chest_0", "gold_x2", "diamond_x2"}) {
		t.Fatal("unexpected replacement allowlist", document)
	}
	table := config.tables["chest_0"]
	want := []LootReward{{ItemID: "gold_x2", Quantity: 1, Weight: 70}, {ItemID: "diamond_x2", Quantity: 1, Weight: 30}}
	if table.ContainerID != "chest_0" || table.KeyID != "" || table.totalWeight != 100 || !reflect.DeepEqual(table.Rewards, want) {
		t.Fatal("unexpected replacement balance", table)
	}
	counts := make(map[string]int)
	for position := int64(0); position < 100; position++ {
		reward, err := table.selectReward(position)
		expected := "gold_x2"
		if position >= 70 {
			expected = "diamond_x2"
		}
		if err != nil || reward.ItemID != expected || reward.Quantity != 1 {
			t.Fatalf("draw %d: got %+v, %v; want %s x1", position, reward, err, expected)
		}
		counts[reward.ItemID]++
	}
	if counts["gold_x2"] != 70 || counts["diamond_x2"] != 30 {
		t.Fatal(counts)
	}
	for _, position := range []int64{-1, 100} {
		if _, err := table.selectReward(position); err == nil {
			t.Fatal("accepted out-of-range draw", position)
		}
	}
}

func TestReplacementRejectsInvalidRewards(t *testing.T) {
	data := replacementJSON(t)
	for name, invalid := range map[string]string{
		"raw_currency_even_allowlisted": strings.ReplaceAll(data, "gold_x2", "gold"),
		"unsupported_even_allowlisted":  strings.ReplaceAll(data, "gold_x2", "unsupported"),
		"unapproved":                    strings.Replace(data, `"item_id": "gold_x2"`, `"item_id": "unknown"`, 1),
		"self_loop":                     strings.Replace(data, `"item_id": "gold_x2"`, `"item_id": "chest_0"`, 1),
		"key_loop":                      strings.Replace(data, `"key_id": ""`, `"key_id": "gold_x2"`, 1),
		"nonexistent_key":               strings.Replace(data, `"key_id": ""`, `"key_id": "missing_key"`, 1),
		"zero_quantity":                 strings.Replace(data, `"quantity": 1`, `"quantity": 0`, 1),
		"negative_weight":               strings.Replace(data, `"weight": 70`, `"weight": -1`, 1),
		"zero_weight":                   strings.Replace(data, `"weight": 70`, `"weight": 0`, 1),
		"trailing_document":             data + `{}`,
	} {
		t.Run(name, func(t *testing.T) {
			if invalid == data {
				t.Fatal("test mutation did not match shipped JSON")
			}
			if _, err := LoadLootConfig(strings.NewReader(invalid)); err == nil {
				t.Fatal("accepted invalid replacement")
			}
		})
	}
}

func TestReplacementRequiresOwnershipAndCreatesReward(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Empty inventory")
	fixture.handler = newHTTPTestHandler(fixture.store, HTTPConfig{Loot: replacementLoot(t)})
	before := containerPlayerBytes(t, fixture.store, player.Player.ID)
	body := map[string]any{"instance_id": "owned-chest", "idempotency_key": "fresh-reward"}
	expectError(t, call(fixture.handler, "POST", "/v1/inventory/open", player.Token, body), 404, "item_not_owned")
	if before != containerPlayerBytes(t, fixture.store, player.Player.ID) {
		t.Fatal("unowned opening granted an item")
	}
	if err := fixture.store.update(context.Background(), func(tx *bolt.Tx) error {
		var record playerRecord
		if err := get(tx, "players", player.Player.ID, &record); err != nil {
			return err
		}
		if len(record.Items) != 0 {
			t.Fatal("new account unexpectedly received inventory")
		}
		record.Items = map[string]InventoryItem{"owned-chest": {ItemID: "chest_0", InstanceID: "owned-chest", RemainingUses: 1}}
		return put(tx, "players", player.Player.ID, record)
	}); err != nil {
		t.Fatal(err)
	}
	reply := unpack[OpenContainerReply](t, call(fixture.handler, "POST", "/v1/inventory/open", player.Token, body))
	if reply.Key != nil || reply.Container.RemainingUses != 0 || len(reply.GrantedItems) != 1 || len(reply.Inventory) != 1 {
		t.Fatal(reply)
	}
	granted := reply.GrantedItems[0]
	if granted.InstanceID == "" || granted.InstanceID == "owned-chest" || granted.RemainingUses != 1 || !reflect.DeepEqual(granted, reply.Inventory[0]) || (granted.ItemID != "gold_x2" && granted.ItemID != "diamond_x2") {
		t.Fatal("new reward instance was not usable", reply)
	}
}

func TestReplacementNoKeyHTTPPersistence(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "No key owner")
	if err := fixture.store.update(context.Background(), func(tx *bolt.Tx) error {
		var record playerRecord
		if err := get(tx, "players", player.Player.ID, &record); err != nil {
			return err
		}
		record.Items = map[string]InventoryItem{
			"chest":   {ItemID: "chest_0", InstanceID: "chest", RemainingUses: 2},
			"gold":    {ItemID: "gold_x2", InstanceID: "gold", RemainingUses: 3},
			"diamond": {ItemID: "diamond_x2", InstanceID: "diamond", RemainingUses: 4},
		}
		return put(tx, "players", player.Player.ID, record)
	}); err != nil {
		t.Fatal(err)
	}
	fixture.handler = newHTTPTestHandler(fixture.store, HTTPConfig{Loot: replacementLoot(t)})
	before := containerPlayerBytes(t, fixture.store, player.Player.ID)
	expectError(t, call(fixture.handler, "POST", "/v1/inventory/open", player.Token, map[string]any{"instance_id": "chest", "key_instance_id": "missing", "idempotency_key": "wrong-key"}), 400, "invalid_request")
	if before != containerPlayerBytes(t, fixture.store, player.Player.ID) {
		t.Fatal("unexpected key request mutated inventory")
	}
	body := map[string]any{"instance_id": "chest", "idempotency_key": "replacement-once"}
	first := call(fixture.handler, "POST", "/v1/inventory/open", player.Token, body)
	reply := unpack[OpenContainerReply](t, first)
	if reply.Key != nil || reply.Container.InstanceID != "chest" || reply.Container.RemainingUses != 1 || len(reply.GrantedItems) != 1 || reply.Revision != "replacement-2026-09-08-v1" || reply.Source != replacementLoot(t).source {
		t.Fatal(reply)
	}
	granted := reply.GrantedItems[0]
	if (granted.ItemID != "gold_x2" && granted.ItemID != "diamond_x2") || granted.RemainingUses != 1 {
		t.Fatal(granted)
	}
	var record playerRecord
	if err := json.Unmarshal([]byte(containerPlayerBytes(t, fixture.store, player.Player.ID)), &record); err != nil {
		t.Fatal(err)
	}
	wantGold, wantDiamond := 3, 4
	if granted.ItemID == "gold_x2" {
		wantGold++
	} else {
		wantDiamond++
	}
	if record.Items["chest"].RemainingUses != 1 || record.Items["gold"].RemainingUses != wantGold || record.Items["diamond"].RemainingUses != wantDiamond || len(record.Items) != 3 || len(record.Opens) != 1 || !reflect.DeepEqual(reply.Inventory, inventorySnapshot(record.Items)) {
		t.Fatal("incorrect persisted debit or reward", record)
	}
	before = containerPlayerBytes(t, fixture.store, player.Player.ID)
	for attempt := 0; attempt < 3; attempt++ {
		retry := call(fixture.handler, "POST", "/v1/inventory/open", player.Token, body)
		if retry.Code != 200 || retry.Body.String() != first.Body.String() || before != containerPlayerBytes(t, fixture.store, player.Player.ID) {
			t.Fatal("retry changed replacement receipt or inventory")
		}
	}
	if err := fixture.store.Close(); err != nil {
		t.Fatal(err)
	}
	fixture.store = nil
	fixture.open(t)
	retry := call(fixture.handler, "POST", "/v1/inventory/open", player.Token, body)
	if retry.Code != 200 || retry.Body.String() != first.Body.String() || before != containerPlayerBytes(t, fixture.store, player.Player.ID) {
		t.Fatal("replacement receipt or inventory lost after reopen")
	}
	for _, instance := range []string{"gold", "diamond"} {
		consume := map[string]any{"instance_id": instance, "idempotency_key": "consume-" + instance}
		response := call(fixture.handler, "POST", "/v1/inventory/consume", player.Token, consume)
		if response.Code != 200 {
			t.Fatal("replacement card is not consumable", response.Body.String())
		}
		before = containerPlayerBytes(t, fixture.store, player.Player.ID)
		duplicate := call(fixture.handler, "POST", "/v1/inventory/consume", player.Token, consume)
		if duplicate.Code != 200 || duplicate.Body.String() != response.Body.String() || before != containerPlayerBytes(t, fixture.store, player.Player.ID) {
			t.Fatal("consume retry changed reward inventory")
		}
	}
}
