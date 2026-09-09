package api

import (
	"context"
	"fmt"
	"net/http/httptest"
	"sync"
	"testing"

	bolt "go.etcd.io/bbolt"
)

func TestLevelSubmissionKeepsBestValue(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Player")
	if reply := fixture.submitLevel(t, player.Token, 7); reply.Player.ClearedLevel != 7 || reply.Player.ChestProgress != 1 {
		t.Fatal(reply)
	}
	if reply := fixture.submitLevel(t, player.Token, 3); reply.Player.ClearedLevel != 7 || reply.Player.ChestProgress != 1 {
		t.Fatal("lower submission regressed the best or earned progress")
	}
	if reply := fixture.submitLevel(t, player.Token, 7); reply.Player.ClearedLevel != 7 || reply.Player.ChestProgress != 1 {
		t.Fatal("equal submission earned progress")
	}
	fixture.store.Close()
	fixture.store = nil
	fixture.open(t)
	if me := fixture.me(t, player.Token); me.Player.ClearedLevel != 7 || me.Player.ChestProgress != 1 {
		t.Fatal(me)
	}
}

func TestEndlessSubmissionBestValueAndRetries(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Player")
	first := fixture.submitEndless(t, player.Token, 400, "one")
	if first.Player.EndlessBest != 400 || first.Player.ChestProgress != 1 {
		t.Fatal(first)
	}
	if retry := fixture.submitEndless(t, player.Token, 400, "one"); retry.Player.ChestProgress != 1 || retry.Player.EndlessBest != 400 {
		t.Fatal("retry counted twice")
	}
	expectError(t, call(fixture.handler, "POST", "/v1/stats/endless", player.Token, map[string]any{"score": 401, "idempotency_key": "one"}), 409, "idempotency_conflict")
	if lower := fixture.submitEndless(t, player.Token, 20, "two"); lower.Player.EndlessBest != 400 || lower.Player.ChestProgress != 2 {
		t.Fatal("lower score regressed the best or skipped progress")
	}
	if me := fixture.me(t, player.Token); me.Player.ClearedLevel != 0 {
		t.Fatal("endless play advanced level progression")
	}
}

func TestBoardsPerModeAndClassAuthority(t *testing.T) {
	fixture := newFixture(t)
	low := fixture.register(t, "Low")
	high := fixture.register(t, "High")
	fixture.submitEndless(t, low.Token, 100, "low")
	fixture.submitEndless(t, high.Token, 900, "high")
	unpack[map[string]Player](t, call(fixture.handler, "POST", "/v1/stats/slot", high.Token, map[string]any{"level": 12}))
	type board struct {
		Entries []Entry `json:"entries"`
	}
	endless := unpack[board](t, call(fixture.handler, "GET", "/v1/leaderboard?mode=endless", "", nil))
	if len(endless.Entries) != 2 || endless.Entries[0].PlayerID != high.Player.ID || endless.Entries[0].Score != 900 || endless.Entries[1].Score != 100 {
		t.Fatal(endless.Entries)
	}
	classed := unpack[board](t, call(fixture.handler, "GET", "/v1/leaderboard?mode=endless&class=0", "", nil))
	if len(classed.Entries) != 2 || classed.Entries[0].PlayerID != high.Player.ID {
		t.Fatal("class board did not use the server-held rank")
	}
	if other := unpack[board](t, call(fixture.handler, "GET", "/v1/leaderboard?mode=endless&class=3", "", nil)); len(other.Entries) != 0 {
		t.Fatal("scores leaked into another class")
	}
	slot := unpack[board](t, call(fixture.handler, "GET", "/v1/leaderboard?mode=slot", "", nil))
	if len(slot.Entries) != 1 || slot.Entries[0].Score != 12 {
		t.Fatal(slot.Entries)
	}
	if levels := unpack[board](t, call(fixture.handler, "GET", "/v1/leaderboard", "", nil)); len(levels.Entries) != 0 {
		t.Fatal("endless or slot scores appeared on the level board")
	}
	mine := unpack[map[string]Entry](t, call(fixture.handler, "GET", "/v1/leaderboard/me?mode=endless", low.Token, nil))["entry"]
	if mine.Position != 1 || mine.Score != 100 {
		t.Fatal(mine)
	}
}

func TestChestEarnedEveryFiveSubmissions(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Player")
	for level := 1; level <= 4; level++ {
		if reply := fixture.submitLevel(t, player.Token, level); reply.EarnedChest != nil || reply.Player.ChestProgress != level {
			t.Fatal("chest granted before the fifth submission")
		}
	}
	earned := fixture.submitLevel(t, player.Token, 5)
	if earned.EarnedChest == nil || earned.EarnedChest.ItemID != "chest_0" || earned.EarnedChest.RemainingUses != 1 || earned.Player.ChestProgress != 0 {
		t.Fatal(earned)
	}
	inventory := unpack[map[string][]InventoryItem](t, call(fixture.handler, "GET", "/v1/inventory", player.Token, nil))["inventory"]
	if len(inventory) != 1 || inventory[0].ItemID != "chest_0" || inventory[0].RemainingUses != 1 {
		t.Fatal(inventory)
	}
	for level := 6; level <= 9; level++ {
		if reply := fixture.submitLevel(t, player.Token, level); reply.EarnedChest != nil {
			t.Fatal("second chest granted early")
		}
	}
	second := fixture.submitEndless(t, player.Token, 50, "mixed")
	if second.EarnedChest == nil {
		t.Fatal("mixed level and endless submissions did not reach the threshold")
	}
	fixture.store.Close()
	fixture.store = nil
	fixture.open(t)
	inventory = unpack[map[string][]InventoryItem](t, call(fixture.handler, "GET", "/v1/inventory", player.Token, nil))["inventory"]
	if len(inventory) != 1 || inventory[0].RemainingUses != 2 {
		t.Fatal("chest uses did not persist")
	}
}

func TestChestNeverDoubleGrantsOnConcurrentRetries(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Player")
	for level := 1; level <= 4; level++ {
		fixture.submitLevel(t, player.Token, level)
	}
	responses := make([]*httptest.ResponseRecorder, 16)
	var group sync.WaitGroup
	for index := range responses {
		group.Add(1)
		go func(index int) {
			defer group.Done()
			responses[index] = call(fixture.handler, "POST", "/v1/stats/endless", player.Token, map[string]any{"score": 30, "idempotency_key": "same"})
		}(index)
	}
	group.Wait()
	for _, response := range responses {
		if response.Body.String() != responses[0].Body.String() {
			t.Fatal("duplicate submissions returned different results")
		}
	}
	inventory := unpack[map[string][]InventoryItem](t, call(fixture.handler, "GET", "/v1/inventory", player.Token, nil))["inventory"]
	if len(inventory) != 1 || inventory[0].RemainingUses != 1 {
		t.Fatal("concurrent retries granted more than one chest")
	}
	if me := fixture.me(t, player.Token); me.Player.ChestProgress != 0 {
		t.Fatal(me)
	}
}

func TestLegacyRecordsEarnNothingRetroactively(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Legacy")
	if err := fixture.store.update(context.Background(), func(tx *bolt.Tx) error {
		var record playerRecord
		if err := get(tx, "players", player.Player.ID, &record); err != nil {
			return err
		}
		previous := record.Player
		record.Player.ClearedLevel = 40
		record.Player.EndlessBest = 5000
		return savePlayer(tx, &previous, record)
	}); err != nil {
		t.Fatal(err)
	}
	fixture.store.Close()
	fixture.store = nil
	fixture.open(t)
	me := fixture.me(t, player.Token)
	if me.Player.ClearedLevel != 40 || me.Player.EndlessBest != 5000 || me.Player.ChestProgress != 0 {
		t.Fatal(me)
	}
	if inventory := unpack[map[string][]InventoryItem](t, call(fixture.handler, "GET", "/v1/inventory", player.Token, nil))["inventory"]; len(inventory) != 0 {
		t.Fatal("legacy progress granted a chest")
	}
	if reply := fixture.submitLevel(t, player.Token, 41); reply.Player.ChestProgress != 1 || reply.EarnedChest != nil {
		t.Fatal(reply)
	}
	type board struct {
		Entries []Entry `json:"entries"`
	}
	if levels := unpack[board](t, call(fixture.handler, "GET", "/v1/leaderboard", "", nil)); len(levels.Entries) != 1 || levels.Entries[0].Score != 41 {
		t.Fatal("reindexed legacy record missing from the level board")
	}
}

func TestSubmissionsAreScopedToTheAuthenticatedPlayer(t *testing.T) {
	fixture := newFixture(t)
	owner := fixture.register(t, "Owner")
	stranger := fixture.register(t, "Stranger")
	for index := 0; index < 5; index++ {
		fixture.submitEndless(t, owner.Token, 10, fmt.Sprintf("owner-%d", index))
	}
	if me := fixture.me(t, stranger.Token); me.Player.EndlessBest != 0 || me.Player.ChestProgress != 0 {
		t.Fatal("submissions credited another player")
	}
	if inventory := unpack[map[string][]InventoryItem](t, call(fixture.handler, "GET", "/v1/inventory", stranger.Token, nil))["inventory"]; len(inventory) != 0 {
		t.Fatal("another player received the chest")
	}
	if inventory := unpack[map[string][]InventoryItem](t, call(fixture.handler, "GET", "/v1/inventory", owner.Token, nil))["inventory"]; len(inventory) != 1 {
		t.Fatal("owner did not receive the chest")
	}
}
