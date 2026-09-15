package api

import (
	"context"
	"encoding/json"
	"reflect"
	"strings"
	"sync"
	"testing"

	bolt "go.etcd.io/bbolt"
)

const testLootJSON = `{"source":"synthetic isolated test fixture, not original game balance","revision":"test-v1","allowed_item_ids":["chest_0","test_key","gold_x2","diamond_x2"],"tables":[{"container_id":"chest_0","key_id":"test_key","rewards":[{"item_id":"gold_x2","quantity":2,"weight":1}]}]}`

func testLoot(t *testing.T) *LootConfig {
	t.Helper()
	config, err := LoadLootConfig(strings.NewReader(testLootJSON))
	if err != nil {
		t.Fatal(err)
	}
	return config
}

func seedContainer(t *testing.T, store *Store, owner string, count int) {
	t.Helper()
	if err := store.update(context.Background(), func(tx *bolt.Tx) error {
		var player playerRecord
		if err := get(tx, "players", owner, &player); err != nil {
			return err
		}
		player.Items = map[string]InventoryItem{
			"chest":   {ItemID: "chest_0", InstanceID: "chest", RemainingUses: count},
			"key":     {ItemID: "test_key", InstanceID: "key", RemainingUses: count},
			"gold":    {ItemID: "gold_x2", InstanceID: "gold", RemainingUses: 3},
			"unknown": {ItemID: "unknown", InstanceID: "unknown", RemainingUses: 1},
		}
		return put(tx, "players", owner, player)
	}); err != nil {
		t.Fatal(err)
	}
}

func containerPlayerBytes(t *testing.T, store *Store, owner string) string {
	t.Helper()
	var raw string
	if err := store.db.View(func(tx *bolt.Tx) error { raw = string(tx.Bucket([]byte("players")).Get([]byte(owner))); return nil }); err != nil {
		t.Fatal(err)
	}
	return raw
}

func TestContainerAtomicHTTPPersistence(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Container owner")
	seedContainer(t, fixture.store, player.Player.ID, 1)
	fixture.handler = newHTTPTestHandler(fixture.store, HTTPConfig{Loot: testLoot(t)})
	body := map[string]any{"instance_id": "chest", "key_instance_id": "key", "idempotency_key": "open-once"}
	first := call(fixture.handler, "POST", "/v1/inventory/open", player.Token, body)
	reply := unpack[OpenContainerReply](t, first)
	if reply.Container.RemainingUses != 0 || reply.Key == nil || reply.Key.RemainingUses != 0 || len(reply.GrantedItems) != 1 || reply.GrantedItems[0].ItemID != "gold_x2" || reply.GrantedItems[0].RemainingUses != 2 {
		t.Fatal(reply)
	}
	var record playerRecord
	if err := json.Unmarshal([]byte(containerPlayerBytes(t, fixture.store, player.Player.ID)), &record); err != nil {
		t.Fatal(err)
	}
	if record.Items["gold"].RemainingUses != 5 || len(record.Opens) != 1 {
		t.Fatal(record)
	}
	for index := 0; index < 3; index++ {
		retry := call(fixture.handler, "POST", "/v1/inventory/open", player.Token, body)
		if retry.Code != 200 || retry.Body.String() != first.Body.String() {
			t.Fatal("retry changed receipt", retry.Body.String())
		}
	}
	items := unpack[struct {
		Inventory []InventoryItem `json:"inventory"`
	}](t, call(fixture.handler, "GET", "/v1/inventory", player.Token, nil))
	if len(items.Inventory) != len(reply.Inventory) {
		t.Fatal("inventory did not reconcile")
	}
	for _, item := range items.Inventory {
		if item.ItemID == "gold_x2" && item.RemainingUses != 5 {
			t.Fatal(item)
		}
	}
	if err := fixture.store.Close(); err != nil {
		t.Fatal(err)
	}
	fixture.store = nil
	fixture.open(t)
	retry := call(fixture.handler, "POST", "/v1/inventory/open", player.Token, body)
	if retry.Code != 200 || retry.Body.String() != first.Body.String() {
		t.Fatal("receipt lost after restart or table removal")
	}
}

func TestContainerOwnershipAndRollback(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Owner")
	other := fixture.register(t, "Other")
	seedContainer(t, fixture.store, player.Player.ID, 1)
	config := testLoot(t)
	request := OpenContainerRequest{InstanceID: "chest", KeyInstanceID: "key", IdempotencyKey: "one"}
	for _, check := range []struct {
		owner   string
		request OpenContainerRequest
		config  *LootConfig
		code    string
	}{
		{other.Player.ID, request, config, "item_not_owned"},
		{player.Player.ID, OpenContainerRequest{"chest", "missing", "one"}, config, "key_not_owned"},
		{player.Player.ID, OpenContainerRequest{"chest", "gold", "one"}, config, "key_not_owned"},
		{player.Player.ID, OpenContainerRequest{"unknown", "", "one"}, config, "unknown_container_table"},
		{player.Player.ID, request, nil, "container_rules_unavailable"},
	} {
		before := containerPlayerBytes(t, fixture.store, player.Player.ID)
		_, err := fixture.store.OpenContainer(context.Background(), check.owner, check.request, check.config)
		if err == nil || err.Error() != check.code {
			t.Fatalf("wanted %s got %v", check.code, err)
		}
		if before != containerPlayerBytes(t, fixture.store, player.Player.ID) {
			t.Fatal("failed open mutated player")
		}
	}
	ctx, cancel := context.WithCancel(context.Background())
	cancel()
	before := containerPlayerBytes(t, fixture.store, player.Player.ID)
	if _, err := fixture.store.OpenContainer(ctx, player.Player.ID, request, config); err == nil {
		t.Fatal("cancelled open succeeded")
	}
	if before != containerPlayerBytes(t, fixture.store, player.Player.ID) {
		t.Fatal("cancelled open committed")
	}
	if _, err := fixture.store.OpenContainer(context.Background(), player.Player.ID, request, config); err != nil {
		t.Fatal(err)
	}
	before = containerPlayerBytes(t, fixture.store, player.Player.ID)
	request.KeyInstanceID = "gold"
	if _, err := fixture.store.OpenContainer(context.Background(), player.Player.ID, request, config); err == nil || err.Error() != "idempotency_conflict" {
		t.Fatal(err)
	}
	request.KeyInstanceID, request.IdempotencyKey = "key", "two"
	if _, err := fixture.store.OpenContainer(context.Background(), player.Player.ID, request, config); err == nil || err.Error() != "item_not_owned" {
		t.Fatal(err)
	}
	if before != containerPlayerBytes(t, fixture.store, player.Player.ID) {
		t.Fatal("rejected retry mutated player")
	}
}

func TestContainerConcurrentRetries(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Concurrent loot")
	seedContainer(t, fixture.store, player.Player.ID, 1)
	config := testLoot(t)
	request := OpenContainerRequest{"chest", "key", "concurrent"}
	var group sync.WaitGroup
	replies := make([]OpenContainerReply, 16)
	errors := make([]error, 16)
	for index := range replies {
		group.Add(1)
		go func(index int) {
			defer group.Done()
			replies[index], errors[index] = fixture.store.OpenContainer(context.Background(), player.Player.ID, request, config)
		}(index)
	}
	group.Wait()
	for index := range replies {
		if errors[index] != nil || !reflect.DeepEqual(replies[0], replies[index]) {
			t.Fatal(index, errors[index], replies[index])
		}
	}
	var record playerRecord
	if err := json.Unmarshal([]byte(containerPlayerBytes(t, fixture.store, player.Player.ID)), &record); err != nil {
		t.Fatal(err)
	}
	if record.Items["gold"].RemainingUses != 5 || record.Items["chest"].RemainingUses != 0 || record.Items["key"].RemainingUses != 0 || len(record.Opens) != 1 {
		t.Fatal(record)
	}
}

func TestContainerConfigurationValidation(t *testing.T) {
	for _, data := range []string{
		`{}`, testLootJSON + `{}`, strings.Replace(testLootJSON, `"weight":1`, `"weight":0`, 1),
		strings.Replace(testLootJSON, `"quantity":2`, `"quantity":-1`, 1),
		strings.Replace(testLootJSON, `"item_id":"gold_x2"`, `"item_id":"unapproved"`, 1),
		strings.Replace(testLootJSON, `"key_id":"test_key"`, `"key_id":"chest_0"`, 1),
		strings.Replace(testLootJSON, `"revision":"test-v1"`, `"revision":"test-v1","reward_id":"gold_x2"`, 1),
	} {
		if _, err := LoadLootConfig(strings.NewReader(data)); err == nil {
			t.Fatal("accepted invalid loot configuration", data)
		}
	}
}

func TestContainerHTTPValidation(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Container validation")
	expectError(t, call(fixture.handler, "POST", "/v1/inventory/open", "", map[string]any{}), 401, "unauthorized")
	for _, body := range []map[string]any{
		{},
		{"instance_id": "owned", "idempotency_key": "open-once", "reward_id": "gold_x2"},
	} {
		expectError(t, call(fixture.handler, "POST", "/v1/inventory/open", player.Token, body), 400, "invalid_json")
	}
	expectError(t, call(fixture.handler, "POST", "/v1/inventory/open", player.Token, map[string]any{"instance_id": "owned", "idempotency_key": ""}), 400, "invalid_request")
	expectError(t, call(fixture.handler, "POST", "/v1/inventory/open", player.Token, map[string]any{"instance_id": "owned", "idempotency_key": ""}), 400, "invalid_request")
}
