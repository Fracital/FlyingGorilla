package economy_test

import (
	"context"
	"crypto/sha256"
	"errors"
	"os"
	"sync"
	"testing"
	"time"

	"fg-api/internal/accounts"
	"fg-api/internal/economy"
	"fg-api/internal/inventory"
	"fg-api/internal/pg"
	"fg-api/schema"
	"github.com/jackc/pgx/v5/pgxpool"
)

func testPostgres(t *testing.T) (*pgxpool.Pool, context.Context, accounts.Account) {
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
	account, _, err := accounts.NewStore(pool).EnsureAnonymous(ctx, device, "economy-test")
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		_, _ = pool.Exec(context.Background(), "DELETE FROM accounts WHERE id = $1", account.ID)
	})
	return pool, ctx, account
}

func TestPostgresCardConsumptionIsAtomicAndIdempotent(t *testing.T) {
	pool, ctx, account := testPostgres(t)
	economyStore := economy.NewStore(pool)
	inventoryStore := inventory.NewStore(pool)
	if _, err := economyStore.Credit(ctx, account.ID, "gold", economy.Value{Base: 125}); err != nil {
		t.Fatal(err)
	}
	item, err := inventoryStore.Grant(ctx, account.ID, "gold_x2", 2)
	if err != nil {
		t.Fatal(err)
	}

	first, err := inventoryStore.Consume(ctx, account.ID, inventory.ConsumeRequest{InstanceID: item.InstanceID, IdempotencyKey: "consume-one"}, economyStore)
	if err != nil {
		t.Fatal(err)
	}
	if first.Consumed.RemainingUses != 1 || first.Wallet.Gold.Base != 452 || first.Wallet.Gold.KPower != 0 {
		t.Fatalf("first consume: %+v", first)
	}
	retry, err := inventoryStore.Consume(ctx, account.ID, inventory.ConsumeRequest{InstanceID: item.InstanceID, IdempotencyKey: "consume-one"}, economyStore)
	if err != nil {
		t.Fatal(err)
	}
	if retry != first {
		t.Fatalf("idempotent retry changed response: first=%+v retry=%+v", first, retry)
	}
	if _, err := inventoryStore.Consume(ctx, account.ID, inventory.ConsumeRequest{InstanceID: item.InstanceID, IdempotencyKey: "consume-two"}, economyStore); err != nil {
		t.Fatal(err)
	}
	if _, err := inventoryStore.Consume(ctx, account.ID, inventory.ConsumeRequest{InstanceID: item.InstanceID, IdempotencyKey: "consume-three"}, economyStore); !errors.Is(err, inventory.ErrItemNotOwned) {
		t.Fatalf("third consume error: %v", err)
	}
	wallet, err := economyStore.Wallet(ctx, account.ID)
	if err != nil {
		t.Fatal(err)
	}
	if wallet.Gold.Base != 904 || wallet.Gold.KPower != 0 {
		t.Fatalf("wallet after two doubles: %+v", wallet)
	}
}

func TestPostgresConcurrentConsumptionsDoNotDoubleApply(t *testing.T) {
	pool, ctx, account := testPostgres(t)
	economyStore := economy.NewStore(pool)
	inventoryStore := inventory.NewStore(pool)
	if _, err := economyStore.Credit(ctx, account.ID, "gold", economy.Value{Base: 10}); err != nil {
		t.Fatal(err)
	}
	item, err := inventoryStore.Grant(ctx, account.ID, "gold_x2", 2)
	if err != nil {
		t.Fatal(err)
	}

	results := make(chan error, 2)
	var group sync.WaitGroup
	for _, key := range []string{"parallel-a", "parallel-b"} {
		group.Add(1)
		go func(key string) {
			defer group.Done()
			_, consumeErr := inventoryStore.Consume(context.Background(), account.ID, inventory.ConsumeRequest{InstanceID: item.InstanceID, IdempotencyKey: key}, economyStore)
			results <- consumeErr
		}(key)
	}
	group.Wait()
	close(results)
	for err := range results {
		if err != nil {
			t.Fatal(err)
		}
	}
	wallet, err := economyStore.Wallet(ctx, account.ID)
	if err != nil {
		t.Fatal(err)
	}
	if wallet.Gold.Base != 444 || wallet.Gold.KPower != 0 {
		t.Fatalf("concurrent doubles applied incorrectly: %+v", wallet)
	}
}
