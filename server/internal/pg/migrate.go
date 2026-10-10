package pg

import (
	"context"
	"fmt"

	"github.com/jackc/pgx/v5"
)

// migrations are idempotent, in-place DDL statements applied to an existing
// database before its schema fingerprint is re-stamped. They deliberately keep
// no per-migration bookkeeping table: every statement must be safe to re-run,
// so the canonical schema files stay the single description of the schema.
//
// Rules for anything added here:
//   - Use IF NOT EXISTS / IF EXISTS so a repeat run is a no-op.
//   - Never drop or rewrite a column that holds live data.
//   - Keep the statement equivalent to the canonical schema files, so a fresh
//     database created from those files ends up identical to a migrated one.
var migrations = []string{
	`ALTER TABLE skin_catalog ADD COLUMN IF NOT EXISTS ability_type integer NOT NULL DEFAULT 0`,
	`ALTER TABLE skin_catalog ADD COLUMN IF NOT EXISTS ability_power double precision NOT NULL DEFAULT 0`,
	SkinAbilityBackfill,
	`CREATE TABLE IF NOT EXISTS passkey_credentials (
		account_id uuid NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
		rp_id text NOT NULL,
		credential_id bytea NOT NULL,
		name text NOT NULL CONSTRAINT passkey_credentials_name_length CHECK (char_length(name) BETWEEN 1 AND 32),
		credential jsonb NOT NULL,
		created_at timestamptz NOT NULL DEFAULT now(),
		updated_at timestamptz NOT NULL DEFAULT now(),
		last_used_at timestamptz,
		PRIMARY KEY (rp_id, credential_id)
	)`,
	`ALTER TABLE passkey_credentials ADD COLUMN IF NOT EXISTS name text`,
	`UPDATE passkey_credentials AS credential SET name = numbered.name
	FROM (
		SELECT rp_id, credential_id, 'Passkey ' || row_number() OVER (PARTITION BY account_id, rp_id ORDER BY created_at, credential_id) AS name
		FROM passkey_credentials WHERE name IS NULL OR btrim(name) = ''
	) AS numbered
	WHERE credential.rp_id = numbered.rp_id AND credential.credential_id = numbered.credential_id`,
	`ALTER TABLE passkey_credentials ALTER COLUMN name SET NOT NULL`,
	`ALTER TABLE passkey_credentials ADD COLUMN IF NOT EXISTS last_used_at timestamptz`,
	`DO $$ BEGIN
		ALTER TABLE passkey_credentials ADD CONSTRAINT passkey_credentials_name_length CHECK (char_length(name) BETWEEN 1 AND 32);
	EXCEPTION WHEN duplicate_object THEN NULL;
	END $$`,
	`CREATE INDEX IF NOT EXISTS passkey_credentials_account_idx ON passkey_credentials (account_id, rp_id)`,
	`CREATE TABLE IF NOT EXISTS passkey_ceremonies (
		id text PRIMARY KEY,
		account_id uuid REFERENCES accounts(id) ON DELETE CASCADE,
		rp_id text NOT NULL,
		kind text NOT NULL CHECK (kind IN ('enrollment', 'assertion', 'discoverable_assertion')),
		session jsonb NOT NULL,
		expires_at timestamptz NOT NULL,
		created_at timestamptz NOT NULL DEFAULT now()
	)`,
	`ALTER TABLE passkey_ceremonies ALTER COLUMN account_id DROP NOT NULL`,
	`ALTER TABLE passkey_ceremonies DROP CONSTRAINT IF EXISTS passkey_ceremonies_kind_check`,
	`ALTER TABLE passkey_ceremonies ADD CONSTRAINT passkey_ceremonies_kind_check CHECK (kind IN ('enrollment', 'assertion', 'discoverable_assertion'))`,
	`CREATE INDEX IF NOT EXISTS passkey_ceremonies_expiry_idx ON passkey_ceremonies (expires_at)`,
	`INSERT INTO skin_catalog (kind, item_id, rarity, get_way, require_value, is_human)
	VALUES ('gorilla', 42, 0, 4, 0, false) ON CONFLICT (kind, item_id) DO NOTHING`,
	SkinAbilityBackfill,
}

// SkinAbilityBackfill loads the per-skin ability values transcribed from
// Assets/Resources/GorillaSkins.asset. Ability type 3 is CoinValue, which is the
// only one that scales banana payouts. The canonical schema runs this too, so a
// fresh database and a migrated one agree.
const SkinAbilityBackfill = `
UPDATE skin_catalog AS c SET ability_type = v.ability_type, ability_power = v.ability_power
FROM (VALUES
	(-1, 4, 5.0),
	(0, 0, 0.5), (1, 1, 2.0), (2, 1, 0.5), (3, 3, 1.0), (4, 3, 1.0),
	(5, 0, 1.0), (6, 2, 0.1), (7, 4, 1.0), (8, 3, 1.0), (9, 3, 1.5),
	(10, 3, 1.0), (11, 3, 1.0), (12, 0, 0.4), (13, 0, 0.5), (14, 0, 1.0),
	(15, 0, 0.8), (16, 0, 0.4), (17, 0, 0.6), (18, 0, 1.0), (19, 1, 1.0),
	(20, 1, 0.0), (21, 1, 0.0), (22, 1, 1.0), (23, 2, 1.0), (24, 2, 2.0),
	(25, 2, 0.3), (26, 2, 0.4), (27, 3, 1.0), (28, 3, 2.0), (29, 3, 3.0),
	(30, 4, 1.0), (31, 4, 0.2), (32, 4, 1.0), (33, 4, 0.5), (34, 2, 0.1),
	(35, 3, 1.0), (36, 1, 1.0), (37, 3, 1.0), (38, 4, 1.0), (39, 3, 1.0),
	(40, 4, 4.0), (41, 4, 5.0), (42, 0, 0.5)
) AS v(item_id, ability_type, ability_power)
WHERE c.kind = 'gorilla' AND c.item_id = v.item_id
	AND (c.ability_type, c.ability_power) IS DISTINCT FROM (v.ability_type, v.ability_power)`

func applyMigrations(ctx context.Context, tx pgx.Tx) error {
	for index, statement := range migrations {
		if _, err := tx.Exec(ctx, statement); err != nil {
			return fmt.Errorf("pg: apply migration %d: %w", index, err)
		}
	}
	return nil
}
