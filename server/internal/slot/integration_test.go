package slot_test

import (
	"context"
	"crypto/sha256"
	"errors"
	"os"
	"testing"
	"time"

	"fg-api/internal/accounts"
	"fg-api/internal/economy"
	"fg-api/internal/pg"
	"fg-api/internal/slot"
	"fg-api/schema"
)

func TestPostgresSpinIsAtomicAndIdempotent(t *testing.T) {
	dsn := os.Getenv("FG_TEST_POSTGRES_DSN")
	if dsn == "" {
		t.Skip("FG_TEST_POSTGRES_DSN is not set")
	}
	ctx, cancel := context.WithTimeout(context.Background(), 20*time.Second)
	defer cancel()
	pool, err := pg.Connect(ctx, pg.Config{DSN: dsn, MaxConns: 6, MinConns: 1, ConnectTimeout: 5 * time.Second})
	if err != nil {
		t.Fatal(err)
	}
	defer pool.Close()
	if _, err := pg.EnsureSchema(ctx, pool, schema.FS); err != nil {
		t.Fatal(err)
	}
	device := sha256.Sum256([]byte(t.Name()))
	account, _, err := accounts.NewStore(pool).EnsureAnonymous(ctx, device, "slot-test")
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _, _ = pool.Exec(context.Background(), "DELETE FROM accounts WHERE id = $1", account.ID) }()

	economyStore := economy.NewStore(pool)
	store := slot.NewStore(pool)
	wallet, err := economyStore.Wallet(ctx, account.ID)
	if err != nil {
		t.Fatal(err)
	}
	if wallet.Gold.Base != 101 || wallet.Gold.KPower != 0 {
		t.Fatalf("new-account title grant: %+v", wallet)
	}

	request := slot.SpinRequest{Grade: 0, IdempotencyKey: "spin-one"}
	first, err := store.Spin(ctx, account.ID, request, economyStore)
	if err != nil {
		t.Fatal(err)
	}
	if len(first.Reels) != 3 || first.WinCount < 0 || first.WinCount > 3 {
		t.Fatalf("invalid spin reply: %+v", first)
	}
	storedWallet, err := economyStore.Wallet(ctx, account.ID)
	if err != nil {
		t.Fatal(err)
	}
	if storedWallet != first.Wallet {
		t.Fatalf("reply wallet differs from database: reply=%+v stored=%+v", first.Wallet, storedWallet)
	}
	retry, err := store.Spin(ctx, account.ID, request, economyStore)
	if err != nil {
		t.Fatal(err)
	}
	if retry.Wallet != first.Wallet || retry.WinCount != first.WinCount || retry.JackpotRemaining != first.JackpotRemaining {
		t.Fatalf("spin replay changed: first=%+v retry=%+v", first, retry)
	}
	for index := range first.Reels {
		if retry.Reels[index] != first.Reels[index] {
			t.Fatalf("spin replay changed reel %d", index)
		}
	}
	if _, err := store.Spin(ctx, account.ID, slot.SpinRequest{Grade: 1, IdempotencyKey: "spin-one"}, economyStore); !errors.Is(err, slot.ErrIdempotencyConflict) {
		t.Fatalf("conflicting spin key: %v", err)
	}

	if _, err := pool.Exec(ctx, `UPDATE progress SET slot_jackpot_remaining = 2 WHERE account_id = $1`, account.ID); err != nil {
		t.Fatal(err)
	}
	forced, err := store.Spin(ctx, account.ID, slot.SpinRequest{Grade: 0, IdempotencyKey: "spin-forced"}, economyStore)
	if err != nil {
		t.Fatal(err)
	}
	if forced.Reels[0] == 0 || forced.Reels[0] != forced.Reels[1] || forced.Reels[1] != forced.Reels[2] || forced.JackpotRemaining != 1 {
		t.Fatalf("forced jackpot streak spin: %+v", forced)
	}
}
