package api

import (
	"context"
	"crypto/sha256"
	"math"
	"net/http/httptest"
	"os"
	"testing"
	"time"

	"fg-api/internal/accounts"
	"fg-api/internal/auth"
	"fg-api/internal/economy"
	"fg-api/internal/inventory"
	"fg-api/internal/pg"
	"fg-api/internal/skins"
	"fg-api/internal/slot"
	"fg-api/schema"
	"github.com/jackc/pgx/v5/pgxpool"
)

func economyHTTPFixture(t *testing.T) (*fixture, *pgxpool.Pool, context.Context, accounts.Account, string) {
	t.Helper()
	dsn := os.Getenv("FG_TEST_POSTGRES_DSN")
	if dsn == "" {
		t.Skip("FG_TEST_POSTGRES_DSN is not set")
	}
	ctx, cancel := context.WithTimeout(context.Background(), 20*time.Second)
	t.Cleanup(cancel)
	pool, err := pg.Connect(ctx, pg.Config{DSN: dsn, MaxConns: 8, MinConns: 1, ConnectTimeout: 5 * time.Second})
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(pool.Close)
	if _, err := pg.EnsureSchema(ctx, pool, schema.FS); err != nil {
		t.Fatal(err)
	}
	device := sha256.Sum256([]byte(t.Name()))
	account, _, err := accounts.NewStore(pool).EnsureAnonymous(ctx, device, "economy-http-test")
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _, _ = pool.Exec(context.Background(), "DELETE FROM accounts WHERE id = $1", account.ID) })

	legacy := newFixture(t)
	service := &AuthService{
		Accounts:  accounts.NewStore(pool),
		Economy:   economy.NewStore(pool),
		Inventory: inventory.NewStore(pool),
		Skins:     skins.NewStore(pool),
		Slot:      slot.NewStore(pool),
		Tokens: auth.NewTokens(auth.TokenConfig{
			SigningKey: []byte("01234567890123456789012345678901"),
			KeyID:      "test",
			AccessTTL:  time.Hour,
			RefreshTTL: 24 * time.Hour,
		}, time.Now),
	}
	legacy.handler = newHTTPTestHandler(legacy.store, HTTPConfig{RatePerMinute: 100000, Auth: service})
	request := httptest.NewRequest("GET", "/v2/me", nil)
	tokens, err := service.issue(ctx, account, request, "")
	if err != nil {
		t.Fatal(err)
	}
	return legacy, pool, ctx, account, tokens.AccessToken
}

func TestSlotHTTPRouteChargesAndReplays(t *testing.T) {
	legacy, pool, ctx, account, token := economyHTTPFixture(t)
	first := unpack[slot.SpinReply](t, call(legacy.handler, "POST", "/v2/slot/spin", token,
		map[string]any{"grade": 0, "idempotency_key": "slot-http-one"}))
	if len(first.Reels) != 3 {
		t.Fatalf("slot response: %+v", first)
	}
	retry := unpack[slot.SpinReply](t, call(legacy.handler, "POST", "/v2/slot/spin", token,
		map[string]any{"grade": 0, "idempotency_key": "slot-http-one"}))
	if retry.Wallet != first.Wallet || retry.WinCount != first.WinCount || retry.JackpotRemaining != first.JackpotRemaining {
		t.Fatalf("slot replay changed: first=%+v retry=%+v", first, retry)
	}
	for index := range first.Reels {
		if retry.Reels[index] != first.Reels[index] {
			t.Fatalf("slot replay changed reel %d", index)
		}
	}
	expectError(t, call(legacy.handler, "POST", "/v2/slot/spin", token,
		map[string]any{"grade": 1, "idempotency_key": "slot-http-one"}), 409, "idempotency_conflict")
	expectError(t, call(legacy.handler, "POST", "/v2/slot/spin", token,
		map[string]any{"grade": -1, "idempotency_key": "slot-http-bad"}), 400, "invalid_slot_request")
	if _, err := pool.Exec(ctx, `UPDATE progress SET gold_base = 0, gold_k_power = 0 WHERE account_id = $1`, account.ID); err != nil {
		t.Fatal(err)
	}
	expectError(t, call(legacy.handler, "POST", "/v2/slot/spin", token,
		map[string]any{"grade": 0, "idempotency_key": "slot-http-poor"}), 409, "insufficient_balance")
}

func TestGatchaHTTPRouteChargesAndReplays(t *testing.T) {
	legacy, pool, ctx, account, token := economyHTTPFixture(t)
	economyStore := economy.NewStore(pool)
	if _, err := economyStore.Credit(ctx, account.ID, "diamond", economy.Value{Base: 95}); err != nil {
		t.Fatal(err)
	}
	type stateReply struct {
		Skins skins.State `json:"skins"`
	}
	state := unpack[stateReply](t, call(legacy.handler, "GET", "/v2/skins", token, nil)).Skins
	// Default gorillas 0 and 42 plus wing 0; two owned gorillas price a draw at 1.3^2.
	if len(state.Owned) != 3 || state.GatchaCost.Base != math.Pow(1.3, 2) {
		t.Fatalf("skin state: %+v", state)
	}
	first := unpack[skins.DrawReply](t, call(legacy.handler, "POST", "/v2/gatcha/draw", token,
		map[string]any{"count": 3, "idempotency_key": "gatcha-http"}))
	if len(first.Results) != 3 || first.Wallet.Diamond.Base != 94.93 {
		t.Fatalf("gatcha response: %+v", first)
	}
	retry := unpack[skins.DrawReply](t, call(legacy.handler, "POST", "/v2/gatcha/draw", token,
		map[string]any{"count": 3, "idempotency_key": "gatcha-http"}))
	if retry.Wallet != first.Wallet || len(retry.Results) != len(first.Results) {
		t.Fatalf("gatcha replay changed: first=%+v retry=%+v", first, retry)
	}
	for index := range first.Results {
		if retry.Results[index] != first.Results[index] {
			t.Fatalf("gatcha result %d changed", index)
		}
	}
	expectError(t, call(legacy.handler, "POST", "/v2/gatcha/draw", token,
		map[string]any{"count": 4, "idempotency_key": "gatcha-http"}), 409, "idempotency_conflict")
}

func TestSkinSelectionRequiresOwnership(t *testing.T) {
	legacy, pool, ctx, account, token := economyHTTPFixture(t)
	if _, err := pool.Exec(ctx, `INSERT INTO skin_ownership (account_id, kind, item_id, level)
		VALUES ($1, 'gorilla', 3, 1), ($1, 'wing', 2, 1)`, account.ID); err != nil {
		t.Fatal(err)
	}
	type stateReply struct {
		Skins skins.State `json:"skins"`
	}
	selected := unpack[stateReply](t, call(legacy.handler, "POST", "/v2/skins/select", token,
		map[string]any{"kind": "gorilla", "item_id": 3})).Skins
	if selected.SelectedSkinID != 3 {
		t.Fatalf("selected skin not persisted: %+v", selected)
	}
	selected = unpack[stateReply](t, call(legacy.handler, "POST", "/v2/skins/select", token,
		map[string]any{"kind": "wing", "item_id": 2})).Skins
	if selected.SelectedWingID != 2 {
		t.Fatalf("selected wing not persisted: %+v", selected)
	}
	loaded := unpack[stateReply](t, call(legacy.handler, "GET", "/v2/skins", token, nil)).Skins
	if loaded.SelectedSkinID != 3 || loaded.SelectedWingID != 2 {
		t.Fatalf("selection reload: %+v", loaded)
	}
	expectError(t, call(legacy.handler, "POST", "/v2/skins/select", token,
		map[string]any{"kind": "gorilla", "item_id": 4}), 409, "skin_not_owned")
}

func TestSkinClaimsAndProgressReconciliation(t *testing.T) {
	legacy, pool, ctx, account, token := economyHTTPFixture(t)
	if _, err := pool.Exec(ctx, `UPDATE progress SET cleared_level = 23 WHERE account_id = $1`, account.ID); err != nil {
		t.Fatal(err)
	}
	type stateReply struct {
		Skins skins.State `json:"skins"`
	}
	state := unpack[stateReply](t, call(legacy.handler, "GET", "/v2/skins", token, nil)).Skins
	if !hasOwnedSkin(state, 6) || !hasOwnedSkin(state, 7) || hasOwnedSkin(state, 8) {
		t.Fatalf("level reconciliation: %+v", state.Owned)
	}
	state = unpack[stateReply](t, call(legacy.handler, "POST", "/v2/skins/claim", token,
		map[string]any{"kind": "gorilla", "item_id": 1, "source": "rewarded_ad", "value": 0})).Skins
	if !hasOwnedSkin(state, 1) {
		t.Fatalf("rewarded claim missing: %+v", state.Owned)
	}
	state = unpack[stateReply](t, call(legacy.handler, "POST", "/v2/skins/claim", token,
		map[string]any{"kind": "gorilla", "item_id": 12, "source": "score", "value": 500})).Skins
	if !hasOwnedSkin(state, 11) || !hasOwnedSkin(state, 12) || hasOwnedSkin(state, 13) {
		t.Fatalf("score claim reconciliation: %+v", state.Owned)
	}
	expectError(t, call(legacy.handler, "POST", "/v2/skins/claim", token,
		map[string]any{"kind": "gorilla", "item_id": 3, "source": "score", "value": 999999}), 409, "skin_not_eligible")
}

func hasOwnedSkin(state skins.State, itemID int) bool {
	for _, item := range state.Owned {
		if item.Kind == "gorilla" && item.ItemID == itemID && item.Level > 0 {
			return true
		}
	}
	return false
}

func TestSkinUpgradeHTTPRouteSpendsCandyOnce(t *testing.T) {
	legacy, pool, ctx, account, token := economyHTTPFixture(t)
	if _, err := pool.Exec(ctx, `UPDATE skin_ownership SET level = 2, candy = 5
		WHERE account_id = $1 AND kind = 'gorilla' AND item_id = 0`, account.ID); err != nil {
		t.Fatal(err)
	}
	first := unpack[skins.UpgradeReply](t, call(legacy.handler, "POST", "/v2/skins/upgrade", token,
		map[string]any{"item_id": 0, "idempotency_key": "upgrade-http"}))
	if first.OldLevel != 2 || (first.NewLevel != 1 && first.NewLevel != 3) {
		t.Fatalf("upgrade response: %+v", first)
	}
	retry := unpack[skins.UpgradeReply](t, call(legacy.handler, "POST", "/v2/skins/upgrade", token,
		map[string]any{"item_id": 0, "idempotency_key": "upgrade-http"}))
	if retry.Success != first.Success || retry.OldLevel != first.OldLevel || retry.NewLevel != first.NewLevel {
		t.Fatalf("upgrade replay changed: first=%+v retry=%+v", first, retry)
	}
	if _, err := pool.Exec(ctx, `UPDATE skin_ownership SET candy = 0
		WHERE account_id = $1 AND kind = 'gorilla' AND item_id = 0`, account.ID); err != nil {
		t.Fatal(err)
	}
	expectError(t, call(legacy.handler, "POST", "/v2/skins/upgrade", token,
		map[string]any{"item_id": 0, "idempotency_key": "upgrade-http-two"}), 409, "insufficient_candy")
}

func TestEconomyHTTPRoutesAndDebitReplay(t *testing.T) {
	legacy, pool, ctx, account, token := economyHTTPFixture(t)
	economyStore := economy.NewStore(pool)
	inventoryStore := inventory.NewStore(pool)
	if _, err := economyStore.Credit(ctx, account.ID, "gold", economy.Value{Base: 100}); err != nil {
		t.Fatal(err)
	}
	item, err := inventoryStore.Grant(ctx, account.ID, "gold_x2", 1)
	if err != nil {
		t.Fatal(err)
	}
	me := unpack[MeReply](t, call(legacy.handler, "GET", "/v2/me", token, nil))
	if me.Player.ID != account.ID || me.Wallet == nil || me.Wallet.Diamond.Base != 5 {
		t.Fatalf("unexpected v2 me: %+v", me)
	}
	wallet := unpack[economy.Wallet](t, call(legacy.handler, "GET", "/v2/wallet", token, nil))
	if wallet.Gold.Base != 201 {
		t.Fatalf("wallet route: %+v", wallet)
	}
	first := unpack[economy.Wallet](t, call(legacy.handler, "POST", "/v2/wallet/consume", token,
		map[string]any{"currency": "gold", "base": 10, "k_power": 0, "idempotency_key": "debit-one"}))
	if first.Gold.Base != 191 {
		t.Fatalf("first debit: %+v", first)
	}
	if _, err := economyStore.Credit(ctx, account.ID, "gold", economy.Value{Base: 5}); err != nil {
		t.Fatal(err)
	}
	retry := unpack[economy.Wallet](t, call(legacy.handler, "POST", "/v2/wallet/consume", token,
		map[string]any{"currency": "gold", "base": 10, "k_power": 0, "idempotency_key": "debit-one"}))
	if retry.Gold.Base != first.Gold.Base {
		t.Fatalf("debit replay changed response: first=%+v retry=%+v", first, retry)
	}
	card := unpack[inventory.ConsumeReply](t, call(legacy.handler, "POST", "/v2/inventory/consume", token,
		map[string]any{"instance_id": item.InstanceID, "idempotency_key": "card-one"}))
	if card.Consumed.RemainingUses != 0 || card.Wallet.Gold.Base != 392 {
		t.Fatalf("card consume: %+v", card)
	}
	replayedCard := unpack[inventory.ConsumeReply](t, call(legacy.handler, "POST", "/v2/inventory/consume", token,
		map[string]any{"instance_id": item.InstanceID, "idempotency_key": "card-one"}))
	if replayedCard != card {
		t.Fatalf("card replay changed response: first=%+v retry=%+v", card, replayedCard)
	}
}
