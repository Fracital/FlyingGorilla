-- Loot revisions allow a complete reward configuration to become active
-- atomically with the inventory transaction that consumes it.

CREATE TABLE loot_revisions (
	revision   text PRIMARY KEY,
	source     text NOT NULL,
	created_at timestamptz NOT NULL DEFAULT now(),
	CONSTRAINT loot_revision_format CHECK (revision ~ '^[A-Za-z0-9_.-]{1,128}$'),
	CONSTRAINT loot_source_present CHECK (btrim(source) <> '')
);

CREATE TABLE loot_tables (
	revision     text NOT NULL REFERENCES loot_revisions(revision) ON DELETE CASCADE,
	container_id text NOT NULL,
	-- Empty string means the container needs no key; NULL would complicate the
	-- self-reference check below.
	key_id       text NOT NULL DEFAULT '',
	PRIMARY KEY (revision, container_id),
	CONSTRAINT loot_container_format CHECK (container_id ~ '^[A-Za-z0-9_.-]{1,128}$'),
	CONSTRAINT loot_key_format CHECK (key_id = '' OR key_id ~ '^[A-Za-z0-9_.-]{1,128}$'),
	CONSTRAINT loot_key_not_container CHECK (key_id <> container_id)
);

CREATE TABLE loot_rewards (
	revision     text NOT NULL,
	container_id text NOT NULL,
	item_id      text NOT NULL,
	quantity     integer NOT NULL CHECK (quantity BETWEEN 1 AND 2147483647),
	weight       bigint NOT NULL CHECK (weight BETWEEN 1 AND 1000000000),
	PRIMARY KEY (revision, container_id, item_id),
	FOREIGN KEY (revision, container_id) REFERENCES loot_tables(revision, container_id) ON DELETE CASCADE,
	CONSTRAINT loot_reward_item_format CHECK (item_id ~ '^[A-Za-z0-9_.-]{1,128}$'),
	CONSTRAINT loot_reward_not_container CHECK (item_id <> container_id)
);

-- Single-row pointer to the revision currently serving draws. Opening is
-- fail-closed: with no row here, chests stay owned but unopenable.
CREATE TABLE loot_active (
	pin        boolean PRIMARY KEY DEFAULT true,
	revision   text NOT NULL REFERENCES loot_revisions(revision),
	activated_at timestamptz NOT NULL DEFAULT now(),
	CONSTRAINT loot_active_single_row CHECK (pin)
);

-- InfiniCoin is stored as base+kPower to round-trip the client representation.
CREATE TYPE fg_bignum AS (base double precision, k_power bigint);

-- Adds a plain amount to a base+k_power pair and renormalizes the base back
-- into [1, 1000). The shift is computed in closed form so one large payout
-- cannot leave the base un-normalized the way a single-step carry would.
CREATE FUNCTION fg_bignum_add(base double precision, k_power bigint, amount double precision)
RETURNS fg_bignum
LANGUAGE plpgsql
IMMUTABLE
AS $$
DECLARE
	total double precision;
	shift integer;
BEGIN
	IF amount < 0 THEN
		RAISE EXCEPTION 'fg_bignum_add: refusing negative amount %', amount;
	END IF;
	total := base + amount / power(1000::double precision, k_power);
	IF total <= 0 THEN
		RETURN ROW(0::double precision, k_power)::fg_bignum;
	END IF;
	shift := floor(ln(total) / ln(1000::double precision))::integer;
	IF shift <= 0 THEN
		RETURN ROW(total, k_power)::fg_bignum;
	END IF;
	RETURN ROW(total / power(1000::double precision, shift), k_power + shift)::fg_bignum;
END;
$$;
