CREATE TABLE passkey_credentials (
	account_id   uuid NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
	rp_id        text NOT NULL,
	credential_id bytea NOT NULL,
	name         text NOT NULL CONSTRAINT passkey_credentials_name_length CHECK (char_length(name) BETWEEN 1 AND 32),
	credential   jsonb NOT NULL,
	created_at   timestamptz NOT NULL DEFAULT now(),
	updated_at   timestamptz NOT NULL DEFAULT now(),
	last_used_at timestamptz,
	PRIMARY KEY (rp_id, credential_id)
);
CREATE INDEX passkey_credentials_account_idx ON passkey_credentials (account_id, rp_id);

CREATE TABLE passkey_ceremonies (
	id         text PRIMARY KEY,
	account_id uuid REFERENCES accounts(id) ON DELETE CASCADE,
	rp_id      text NOT NULL,
	kind       text NOT NULL CHECK (kind IN ('enrollment', 'assertion', 'discoverable_assertion')),
	session    jsonb NOT NULL,
	expires_at timestamptz NOT NULL,
	created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX passkey_ceremonies_expiry_idx ON passkey_ceremonies (expires_at);