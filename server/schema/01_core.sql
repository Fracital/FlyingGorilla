-- Canonical Flying Gorilla server schema.

CREATE EXTENSION IF NOT EXISTS citext;
CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE TABLE accounts (
	id              uuid PRIMARY KEY DEFAULT gen_random_uuid(),
	username        citext UNIQUE,
	password_hash   text,
	display_name    text NOT NULL,
	is_anonymous    boolean NOT NULL DEFAULT true,
	created_at      timestamptz NOT NULL DEFAULT now(),
	updated_at      timestamptz NOT NULL DEFAULT now(),
	disabled_at     timestamptz,
	-- A claimed account must carry both a username and a hash; anonymous ones carry neither.
	CONSTRAINT accounts_credentials_complete CHECK (
		(is_anonymous AND username IS NULL AND password_hash IS NULL)
		OR (NOT is_anonymous AND username IS NOT NULL AND password_hash IS NOT NULL)
	),
	CONSTRAINT accounts_username_format CHECK (username IS NULL OR username ~ '^[a-z0-9_]{3,20}$'),
	CONSTRAINT accounts_display_name_length CHECK (char_length(display_name) BETWEEN 1 AND 32)
);

-- The 64-hex device key the client already persists; stored only as a digest.
CREATE TABLE device_credentials (
	account_id      uuid NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
	credential_hash bytea PRIMARY KEY,
	created_at      timestamptz NOT NULL DEFAULT now(),
	last_seen_at    timestamptz NOT NULL DEFAULT now(),
	CONSTRAINT device_credentials_hash_length CHECK (octet_length(credential_hash) = 32)
);
CREATE INDEX device_credentials_account_idx ON device_credentials (account_id);

CREATE TABLE sessions (
	id                 uuid PRIMARY KEY DEFAULT gen_random_uuid(),
	account_id         uuid NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
	family_id          uuid NOT NULL,
	refresh_token_hash bytea NOT NULL UNIQUE,
	issued_at          timestamptz NOT NULL DEFAULT now(),
	expires_at         timestamptz NOT NULL,
	revoked_at         timestamptz,
	user_agent         text,
	ip_hash            bytea,
	CONSTRAINT sessions_refresh_hash_length CHECK (octet_length(refresh_token_hash) = 32)
);
CREATE INDEX sessions_account_idx ON sessions (account_id);
CREATE INDEX sessions_family_idx ON sessions (family_id);
CREATE INDEX sessions_expiry_idx ON sessions (expires_at) WHERE revoked_at IS NULL;

-- One row per account; this is the level the menu displays.
CREATE TABLE progress (
	account_id         uuid PRIMARY KEY REFERENCES accounts(id) ON DELETE CASCADE,
	cleared_level      integer NOT NULL DEFAULT 0 CHECK (cleared_level BETWEEN 0 AND 1000000),
	endless_best       integer NOT NULL DEFAULT 0 CHECK (endless_best >= 0),
	slot_machine_level integer NOT NULL DEFAULT 0 CHECK (slot_machine_level BETWEEN 0 AND 1000000),
	player_rank        integer NOT NULL DEFAULT 0 CHECK (player_rank BETWEEN 0 AND 1000),
	chest_progress     integer NOT NULL DEFAULT 0 CHECK (chest_progress BETWEEN 0 AND 4),
	gold_base          double precision NOT NULL DEFAULT 101 CHECK (gold_base >= 0),
	gold_k_power       bigint NOT NULL DEFAULT 0 CHECK (gold_k_power >= 0),
	diamond_base       double precision NOT NULL DEFAULT 5 CHECK (diamond_base >= 0),
	diamond_k_power    bigint NOT NULL DEFAULT 0 CHECK (diamond_k_power >= 0),
	banana_base        double precision NOT NULL DEFAULT 1 CHECK (banana_base >= 0),
	banana_k_power     bigint NOT NULL DEFAULT 0 CHECK (banana_k_power >= 0),
	lottery_machine_level integer NOT NULL DEFAULT 0 CHECK (lottery_machine_level BETWEEN 0 AND 1000000),
	banana_rush_percent double precision NOT NULL DEFAULT 0 CHECK (banana_rush_percent BETWEEN 0 AND 100),
	selected_skin_id  integer NOT NULL DEFAULT 0,
	selected_wing_id  integer NOT NULL DEFAULT 0,
	slot_jackpot_remaining integer NOT NULL DEFAULT 0 CHECK (slot_jackpot_remaining BETWEEN 0 AND 7),
	updated_at         timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX progress_level_board_idx ON progress (cleared_level DESC, account_id) WHERE cleared_level > 0;
CREATE INDEX progress_endless_board_idx ON progress (endless_best DESC, account_id) WHERE endless_best > 0;
CREATE INDEX progress_slot_board_idx ON progress (slot_machine_level DESC, account_id) WHERE slot_machine_level > 0;
CREATE INDEX progress_class_board_idx ON progress (player_rank, endless_best DESC, account_id) WHERE endless_best > 0;

CREATE TABLE inventory_items (
	account_id     uuid NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
	instance_id    text NOT NULL,
	item_id        text NOT NULL,
	remaining_uses integer NOT NULL CHECK (remaining_uses >= 0),
	created_at     timestamptz NOT NULL DEFAULT now(),
	PRIMARY KEY (account_id, instance_id),
	CONSTRAINT inventory_items_id_format CHECK (item_id ~ '^[A-Za-z0-9_.-]{1,128}$'),
	CONSTRAINT inventory_instance_format CHECK (instance_id ~ '^[A-Za-z0-9_.-]{1,128}$')
);
CREATE INDEX inventory_items_item_idx ON inventory_items (account_id, item_id);

CREATE TABLE idempotency_receipts (
	account_id uuid NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
	scope      text NOT NULL,
	key_hash   bytea NOT NULL,
	response   jsonb NOT NULL,
	created_at timestamptz NOT NULL DEFAULT now(),
	PRIMARY KEY (account_id, scope, key_hash),
	CONSTRAINT idempotency_key_hash_length CHECK (octet_length(key_hash) = 32)
);
CREATE INDEX idempotency_receipts_expiry_idx ON idempotency_receipts (created_at);

CREATE TABLE runs (
	id                uuid PRIMARY KEY,
	account_id        uuid NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
	mode              text NOT NULL CHECK (mode IN ('level', 'endless', 'banana')),
	level             integer NOT NULL CHECK (level >= -1),
	state             text NOT NULL CHECK (state IN ('issued', 'active', 'validated', 'rejected', 'abandoned', 'expired')),
	reject_reason     text,
	tick_rate         integer NOT NULL CHECK (tick_rate > 0),
	segment_ticks     integer NOT NULL CHECK (segment_ticks > 0),
	max_ticks         integer NOT NULL CHECK (max_ticks > 0),
	max_segments      integer NOT NULL CHECK (max_segments > 0),
	segments_accepted integer NOT NULL DEFAULT 0 CHECK (segments_accepted >= 0),
	level_config_hash bytea NOT NULL,
	issued_at         timestamptz NOT NULL DEFAULT now(),
	expires_at        timestamptz NOT NULL,
	settled_at        timestamptz,
	-- A settled run must say when, and only a rejected run may carry a reason.
	CONSTRAINT runs_settled_consistent CHECK (
		(state IN ('issued', 'active') AND settled_at IS NULL)
		OR (state NOT IN ('issued', 'active') AND settled_at IS NOT NULL)
	),
	CONSTRAINT runs_reason_only_when_rejected CHECK (state = 'rejected' OR reject_reason IS NULL)
);
CREATE INDEX runs_account_idx ON runs (account_id, issued_at DESC);
-- At most one live run per account per mode.
CREATE UNIQUE INDEX runs_one_open_per_mode_idx ON runs (account_id, mode) WHERE state IN ('issued', 'active');

CREATE TABLE audit_log (
	id         bigserial PRIMARY KEY,
	account_id uuid REFERENCES accounts(id) ON DELETE SET NULL,
	event      text NOT NULL,
	detail     jsonb NOT NULL DEFAULT '{}'::jsonb,
	created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX audit_log_account_idx ON audit_log (account_id, created_at DESC);
CREATE INDEX audit_log_event_idx ON audit_log (event, created_at DESC);
