package skins_test

import (
	"context"
	"crypto/sha256"
	"errors"
	"math"
	"os"
	"sync"
	"testing"
	"time"

	"fg-api/internal/accounts"
	"fg-api/internal/economy"
	"fg-api/internal/pg"
	"fg-api/internal/skins"
	"fg-api/schema"
)

func TestPostgresGatchaIsAtomicAndIdempotent(t *testing.T) {
	dsn := os.Getenv("FG_TEST_POSTGRES_DSN")
	if dsn == "" {
		t.Skip("FG_TEST_POSTGRES_DSN is not set")
	}
	ctx, cancel := context.WithTimeout(context.Background(), 20*time.Second)
	defer cancel()
	pool, err := pg.Connect(ctx, pg.Config{DSN: dsn, MaxConns: 8, MinConns: 1, ConnectTimeout: 5 * time.Second})
	if err != nil {
		t.Fatal(err)
	}
	defer pool.Close()
	if _, err := pg.EnsureSchema(ctx, pool, schema.FS); err != nil {
		t.Fatal(err)
	}
	device := sha256.Sum256([]byte(t.Name()))
	account, _, err := accounts.NewStore(pool).EnsureAnonymous(ctx, device, "gatcha-test")
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _, _ = pool.Exec(context.Background(), "DELETE FROM accounts WHERE id = $1", account.ID) }()

	economyStore := economy.NewStore(pool)
	skinStore := skins.NewStore(pool)
	if _, err := economyStore.Credit(ctx, account.ID, "diamond", economy.Value{Base: 95}); err != nil {
		t.Fatal(err)
	}
	before, err := skinStore.State(ctx, account.ID)
	if err != nil {
		t.Fatal(err)
	}
	// Default gorillas 0 and 42 plus wing 0; two owned gorillas price a draw at 1.3^2.
	if len(before.Owned) != 3 || before.GatchaCost.Base != math.Pow(1.3, 2) || before.GatchaCost.KPower != 0 {
		t.Fatalf("initial skin state: %+v", before)
	}

	request := skins.DrawRequest{Count: 10, IdempotencyKey: "gatcha-one"}
	first, err := skinStore.Draw(ctx, account.ID, request, economyStore)
	if err != nil {
		t.Fatal(err)
	}
	if len(first.Results) != 10 || first.Wallet.Diamond.Base != 83.1 {
		t.Fatalf("draw reply: %+v", first)
	}
	for _, result := range first.Results {
		if result.ItemType == 0 && (result.ItemID == 0 || result.ItemID == 1 || result.ItemID == 2 || result.ItemID == 4 || result.ItemID == 5 || result.ItemID == 6 || result.ItemID == 7 || result.ItemID == 8 || result.ItemID == 9 || result.ItemID == 10 || result.ItemID == 11 || result.ItemID == 12 || result.ItemID == 13 || result.ItemID == 14 || result.ItemID == 42) {
			t.Fatalf("non-random gorilla in draw: %+v", result)
		}
		if result.ItemType == 1 && (result.ItemID < 1 || result.ItemID > 22) {
			t.Fatalf("invalid wing in draw: %+v", result)
		}
	}
	retry, err := skinStore.Draw(ctx, account.ID, request, economyStore)
	if err != nil {
		t.Fatal(err)
	}
	if len(retry.Results) != len(first.Results) || retry.Wallet != first.Wallet {
		t.Fatalf("draw replay changed wallet or result count: first=%+v retry=%+v", first, retry)
	}
	for index := range first.Results {
		if retry.Results[index] != first.Results[index] {
			t.Fatalf("draw replay changed result %d: first=%+v retry=%+v", index, first.Results[index], retry.Results[index])
		}
	}
	if _, err := skinStore.Draw(ctx, account.ID, skins.DrawRequest{Count: 9, IdempotencyKey: "gatcha-one"}, economyStore); !errors.Is(err, skins.ErrIdempotencyConflict) {
		t.Fatalf("conflicting draw key: %v", err)
	}
	wallet, err := economyStore.Wallet(ctx, account.ID)
	if err != nil {
		t.Fatal(err)
	}
	if wallet.Diamond.Base != 83.1 {
		t.Fatalf("draw charged more than once: %+v", wallet)
	}
}

func TestPostgresConcurrentGatchaReplayChargesOnce(t *testing.T) {
	dsn := os.Getenv("FG_TEST_POSTGRES_DSN")
	if dsn == "" {
		t.Skip("FG_TEST_POSTGRES_DSN is not set")
	}
	ctx, cancel := context.WithTimeout(context.Background(), 20*time.Second)
	defer cancel()
	pool, err := pg.Connect(ctx, pg.Config{DSN: dsn, MaxConns: 8, MinConns: 1, ConnectTimeout: 5 * time.Second})
	if err != nil {
		t.Fatal(err)
	}
	defer pool.Close()
	if _, err := pg.EnsureSchema(ctx, pool, schema.FS); err != nil {
		t.Fatal(err)
	}
	device := sha256.Sum256([]byte(t.Name()))
	account, _, err := accounts.NewStore(pool).EnsureAnonymous(ctx, device, "gatcha-race-test")
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _, _ = pool.Exec(context.Background(), "DELETE FROM accounts WHERE id = $1", account.ID) }()
	economyStore := economy.NewStore(pool)
	skinStore := skins.NewStore(pool)
	if _, err := economyStore.Credit(ctx, account.ID, "diamond", economy.Value{Base: 95}); err != nil {
		t.Fatal(err)
	}

	replies := make(chan skins.DrawReply, 2)
	errorsOut := make(chan error, 2)
	var group sync.WaitGroup
	for index := 0; index < 2; index++ {
		group.Add(1)
		go func() {
			defer group.Done()
			reply, drawErr := skinStore.Draw(context.Background(), account.ID, skins.DrawRequest{Count: 1, IdempotencyKey: "same-draw"}, economyStore)
			replies <- reply
			errorsOut <- drawErr
		}()
	}
	group.Wait()
	close(replies)
	close(errorsOut)
	for err := range errorsOut {
		if err != nil {
			t.Fatal(err)
		}
	}
	var first *skins.DrawReply
	for reply := range replies {
		if first == nil {
			copy := reply
			first = &copy
			continue
		}
		if len(reply.Results) != len(first.Results) || reply.Results[0] != first.Results[0] || reply.Wallet != first.Wallet {
			t.Fatalf("concurrent replay differed: first=%+v second=%+v", *first, reply)
		}
	}
	wallet, err := economyStore.Wallet(ctx, account.ID)
	if err != nil {
		t.Fatal(err)
	}
	if wallet.Diamond.Base != 98.31 {
		t.Fatalf("concurrent replay charged twice: %+v", wallet)
	}
}

func TestPostgresUpgradeSpendsCandyOnce(t *testing.T) {
	dsn := os.Getenv("FG_TEST_POSTGRES_DSN")
	if dsn == "" {
		t.Skip("FG_TEST_POSTGRES_DSN is not set")
	}
	ctx, cancel := context.WithTimeout(context.Background(), 20*time.Second)
	defer cancel()
	pool, err := pg.Connect(ctx, pg.Config{DSN: dsn, MaxConns: 4, MinConns: 1, ConnectTimeout: 5 * time.Second})
	if err != nil {
		t.Fatal(err)
	}
	defer pool.Close()
	if _, err := pg.EnsureSchema(ctx, pool, schema.FS); err != nil {
		t.Fatal(err)
	}
	device := sha256.Sum256([]byte(t.Name()))
	account, _, err := accounts.NewStore(pool).EnsureAnonymous(ctx, device, "upgrade-test")
	if err != nil {
		t.Fatal(err)
	}
	defer func() { _, _ = pool.Exec(context.Background(), "DELETE FROM accounts WHERE id = $1", account.ID) }()
	if _, err := pool.Exec(ctx, `UPDATE skin_ownership SET level = 2, candy = 5
		WHERE account_id = $1 AND kind = 'gorilla' AND item_id = 0`, account.ID); err != nil {
		t.Fatal(err)
	}
	store := skins.NewStore(pool)
	request := skins.UpgradeRequest{ItemID: 0, IdempotencyKey: "upgrade-one"}
	first, err := store.Upgrade(ctx, account.ID, request)
	if err != nil {
		t.Fatal(err)
	}
	if first.OldLevel != 2 || (first.NewLevel != 1 && first.NewLevel != 3) {
		t.Fatalf("invalid upgrade result: %+v", first)
	}
	var level, candy int
	if err := pool.QueryRow(ctx, `SELECT level, candy FROM skin_ownership
		WHERE account_id = $1 AND kind = 'gorilla' AND item_id = 0`, account.ID).Scan(&level, &candy); err != nil {
		t.Fatal(err)
	}
	if level != first.NewLevel || candy != 1 {
		t.Fatalf("upgrade mutation: level=%d candy=%d reply=%+v", level, candy, first)
	}
	retry, err := store.Upgrade(ctx, account.ID, request)
	if err != nil {
		t.Fatal(err)
	}
	if retry.Success != first.Success || retry.OldLevel != first.OldLevel || retry.NewLevel != first.NewLevel {
		t.Fatalf("upgrade replay changed: first=%+v retry=%+v", first, retry)
	}
	if _, err := pool.Exec(ctx, `UPDATE skin_ownership SET candy = 0
		WHERE account_id = $1 AND kind = 'gorilla' AND item_id = 0`, account.ID); err != nil {
		t.Fatal(err)
	}
	if _, err := store.Upgrade(ctx, account.ID, skins.UpgradeRequest{ItemID: 0, IdempotencyKey: "upgrade-two"}); !errors.Is(err, skins.ErrInsufficientCandy) {
		t.Fatalf("insufficient candy error: %v", err)
	}
	if err := pool.QueryRow(ctx, `SELECT level, candy FROM skin_ownership
		WHERE account_id = $1 AND kind = 'gorilla' AND item_id = 0`, account.ID).Scan(&level, &candy); err != nil {
		t.Fatal(err)
	}
	if level != first.NewLevel || candy != 0 {
		t.Fatalf("rejected upgrade mutated state: level=%d candy=%d", level, candy)
	}
}
