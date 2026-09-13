CREATE TABLE account_grants (
	account_id uuid NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
	grant_key  text NOT NULL,
	granted_at timestamptz NOT NULL DEFAULT now(),
	PRIMARY KEY (account_id, grant_key),
	CONSTRAINT account_grant_key_format CHECK (grant_key ~ '^[a-z0-9_]{1,64}$')
);
