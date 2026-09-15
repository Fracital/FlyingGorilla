package api

import (
	"context"
	"crypto/sha256"
	"net/http/httptest"
	"os"
	"testing"

	"fg-api/internal/accounts"
)

func leaderboardAccount(t *testing.T, ctx context.Context, store *accounts.Store, name string) accounts.Account {
	t.Helper()
	device := sha256.Sum256([]byte(t.Name() + name))
	account, _, err := store.EnsureAnonymous(ctx, device, name)
	if err != nil {
		t.Fatal(err)
	}
	return account
}

func TestV2LeaderboardRoutes(t *testing.T) {
	if os.Getenv("TEST_DATABASE_URL") == "" {
		t.Skip("TEST_DATABASE_URL is not set")
	}
	t.Setenv("FG_TEST_POSTGRES_DSN", os.Getenv("TEST_DATABASE_URL"))

	legacy, pool, ctx, first, firstToken := economyHTTPFixture(t)
	store := accounts.NewStore(pool)
	second := leaderboardAccount(t, ctx, store, "leaderboard-second")
	third := leaderboardAccount(t, ctx, store, "leaderboard-third")
	disabled := leaderboardAccount(t, ctx, store, "leaderboard-disabled")
	t.Cleanup(func() {
		_, _ = pool.Exec(context.Background(), "DELETE FROM accounts WHERE id = ANY($1::uuid[])", []string{second.ID, third.ID, disabled.ID})
	})

	if _, err := pool.Exec(ctx, `UPDATE progress SET cleared_level = 20, endless_best = 300, slot_machine_level = 8, player_rank = 2 WHERE account_id = $1`, first.ID); err != nil {
		t.Fatal(err)
	}
	if _, err := pool.Exec(ctx, `UPDATE progress SET cleared_level = 20, endless_best = 200, slot_machine_level = 9, player_rank = 2 WHERE account_id = $1`, second.ID); err != nil {
		t.Fatal(err)
	}
	if _, err := pool.Exec(ctx, `UPDATE progress SET cleared_level = 10, endless_best = 400, slot_machine_level = 7, player_rank = 3 WHERE account_id = $1`, third.ID); err != nil {
		t.Fatal(err)
	}
	if _, err := pool.Exec(ctx, `UPDATE progress SET cleared_level = 999 WHERE account_id = $1`, disabled.ID); err != nil {
		t.Fatal(err)
	}
	if _, err := pool.Exec(ctx, `UPDATE accounts SET disabled_at = now() WHERE id = $1`, disabled.ID); err != nil {
		t.Fatal(err)
	}

	type board struct {
		Entries []Entry `json:"entries"`
	}
	levels := unpack[board](t, call(legacy.handler, "GET", "/v2/leaderboard?mode=level&limit=2&offset=0", "", nil))
	if len(levels.Entries) != 2 || levels.Entries[0].Score != 20 || levels.Entries[1].Score != 20 || levels.Entries[0].PlayerID > levels.Entries[1].PlayerID {
		t.Fatalf("level board ordering: %+v", levels.Entries)
	}
	page := unpack[board](t, call(legacy.handler, "GET", "/v2/leaderboard?mode=level&limit=1&offset=2", "", nil))
	if len(page.Entries) != 1 || page.Entries[0].PlayerID != third.ID || page.Entries[0].Position != 3 {
		t.Fatalf("level board page: %+v", page.Entries)
	}
	mine := unpack[map[string]*Entry](t, call(legacy.handler, "GET", "/v2/leaderboard/me?mode=level", firstToken, nil))["entry"]
	if mine == nil || mine.PlayerID != first.ID || mine.Position < 1 {
		t.Fatalf("my rank: %+v", mine)
	}
	endless := unpack[board](t, call(legacy.handler, "GET", "/v2/leaderboard?mode=endless&limit=10&offset=0", "", nil))
	if len(endless.Entries) < 3 || endless.Entries[0].PlayerID != third.ID || endless.Entries[0].Score != 400 {
		t.Fatalf("endless board: %+v", endless.Entries)
	}
	classTwo := unpack[board](t, call(legacy.handler, "GET", "/v2/leaderboard?mode=endless&class=2&limit=10&offset=0", "", nil))
	if len(classTwo.Entries) < 2 || classTwo.Entries[0].PlayerID != first.ID || classTwo.Entries[1].PlayerID != second.ID {
		t.Fatalf("class-separated endless board: %+v", classTwo.Entries)
	}
	slots := unpack[board](t, call(legacy.handler, "GET", "/v2/leaderboard?mode=slot&limit=10&offset=0", "", nil))
	if len(slots.Entries) < 3 || slots.Entries[0].PlayerID != second.ID || slots.Entries[0].Score != 9 {
		t.Fatalf("slot board: %+v", slots.Entries)
	}
	myEndless := unpack[map[string]*Entry](t, call(legacy.handler, "GET", "/v2/leaderboard/me?mode=endless", firstToken, nil))["entry"]
	if myEndless == nil || myEndless.PlayerID != first.ID || myEndless.Score != 300 {
		t.Fatalf("my endless rank: %+v", myEndless)
	}

	for _, query := range []string{"mode=bogus", "mode=level&class=2", "mode=slot&class=2", "mode=endless&class=-1"} {
		expectError(t, call(legacy.handler, "GET", "/v2/leaderboard?"+query, "", nil), 400, "invalid_board")
	}
	expectError(t, call(legacy.handler, "GET", "/v2/leaderboard?limit=0", "", nil), 400, "invalid_pagination")
	expectError(t, call(legacy.handler, "GET", "/v2/leaderboard/me", "", nil), 401, "unauthorized")
	for _, path := range []string{"/v2/stats/level", "/v2/stats/endless", "/v2/stats/slot"} {
		response := httptest.NewRecorder()
		legacy.handler.ServeHTTP(response, httptest.NewRequest("POST", path, nil))
		if response.Code != 404 {
			t.Fatalf("removed route %s returned %d", path, response.Code)
		}
	}
}
