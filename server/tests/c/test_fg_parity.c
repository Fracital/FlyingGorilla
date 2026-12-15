/*
 * tests/c/test_fg_parity.c - Unit and integration tests for full Go->C11 endpoint parity:
 * Argon2id, accounts/auth, WebAuthn ECDSA P-256 passkeys, InfiniCoin wallet,
 * inventory, skins/gatcha, slot machine, stats, leaderboard, and WebSocket routes.
 */
#include "internal.h"
#include "test.h"

#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#if defined(FG_HAVE_OPENSSL) && FG_HAVE_OPENSSL
#include <openssl/bn.h>
#include <openssl/ec.h>
#include <openssl/evp.h>
#include <openssl/obj_mac.h>
#endif

// ---- Stateful mock Redis & PG ----------------------------------------------------------------

typedef struct kv_entry {
	char key[128];
	char val[1024];
	int in_use;
} kv_entry;

typedef struct mock_redis {
	kv_entry entries[64];
} mock_redis;

static int mr_get(void *impl, const char *key, char **val_out, size_t *len_out) {
	mock_redis *r = (mock_redis *)impl;
	for (size_t i = 0; i < 64; i++) {
		if (r->entries[i].in_use && strcmp(r->entries[i].key, key) == 0) {
			*val_out = strdup(r->entries[i].val);
			if (len_out) *len_out = strlen(*val_out);
			return 1;
		}
	}
	*val_out = NULL;
	if (len_out) *len_out = 0;
	return 0;
}

static int mr_set(void *impl, const char *key, const void *val, size_t len, uint64_t ttl_ms) {
	mock_redis *r = (mock_redis *)impl;
	(void)ttl_ms;
	size_t free_i = 64;
	for (size_t i = 0; i < 64; i++) {
		if (r->entries[i].in_use && strcmp(r->entries[i].key, key) == 0) {
			free_i = i;
			break;
		}
		if (!r->entries[i].in_use && free_i == 64) free_i = i;
	}
	if (free_i >= 64) return -1;
	snprintf(r->entries[free_i].key, sizeof(r->entries[free_i].key), "%s", key);
	size_t cp = len < sizeof(r->entries[free_i].val) - 1 ? len : sizeof(r->entries[free_i].val) - 1;
	memcpy(r->entries[free_i].val, val, cp);
	r->entries[free_i].val[cp] = '\0';
	r->entries[free_i].in_use = 1;
	return 0;
}

static int mr_del(void *impl, const char *key) {
	mock_redis *r = (mock_redis *)impl;
	for (size_t i = 0; i < 64; i++) {
		if (r->entries[i].in_use && strcmp(r->entries[i].key, key) == 0) {
			r->entries[i].in_use = 0;
			return 1;
		}
	}
	return 0;
}

static const fg_redis_ops MOCK_REDIS_OPS = {
	.get = mr_get,
	.set = mr_set,
	.del = mr_del,
};

typedef struct mock_acct {
	char id[37];
	char username[32];
	char password_hash[256];
	char display_name[64];
	bool is_anonymous;
	bool disabled;
	int cleared_level;
	int endless_best;
	int slot_machine_level;
	int player_rank;
	int chest_progress;
	double gold_base;
	long long gold_k;
	double diamond_base;
	long long diamond_k;
	double banana_base;
	long long banana_k;
	int selected_skin_id;
	int selected_wing_id;
	int slot_jackpot_remaining;
	bool in_use;
} mock_acct;

typedef struct mock_device {
	char account_id[37];
	char hash_hex[65];
	bool in_use;
} mock_device;

typedef struct mock_sess {
	char id[37];
	char account_id[37];
	char family_id[37];
	char refresh_hex[65];
	bool revoked;
	bool expired;
	char user_agent[128];
	bool in_use;
} mock_sess;

typedef struct mock_receipt {
	char account_id[37];
	char scope[48];
	char key_hex[65];
	char response[4096];
	bool in_use;
} mock_receipt;

typedef struct mock_inv {
	char account_id[37];
	char instance_id[64];
	char item_id[64];
	int remaining_uses;
	bool in_use;
} mock_inv;

typedef struct mock_skin {
	char account_id[37];
	char kind[16];
	int item_id;
	int level;
	int candy;
	bool in_use;
} mock_skin;

typedef struct mock_ceremony {
	char id[96];
	char account_id[37];
	char rp_id[128];
	char kind[32];
	char session[512];
	bool in_use;
} mock_ceremony;

typedef struct mock_passkey {
	char account_id[37];
	char rp_id[128];
	char cred_hex[513];
	char name[64];
	char credential[1024];
	bool in_use;
} mock_passkey;

typedef struct mock_pg {
	mock_acct accts[8];
	mock_device devices[16];
	mock_sess sessions[32];
	mock_receipt receipts[64];
	mock_inv inv[32];
	mock_skin skins[64];
	mock_ceremony ceremonies[16];
	mock_passkey passkeys[16];
} mock_pg;

static void pg_add_row(fg_pg_result *out, size_t ncols, const char *const *vals) {
	size_t idx = out->row_count;
	fg_pg_row *nr = realloc(out->rows, (idx + 1) * sizeof(*nr));
	if (!nr) return;
	out->rows = nr;
	out->col_count = ncols;
	out->rows[idx].col_count = ncols;
	out->rows[idx].cols = calloc(ncols, sizeof(char *));
	for (size_t i = 0; i < ncols; i++) {
		out->rows[idx].cols[i] = vals[i] ? strdup(vals[i]) : NULL;
	}
	out->row_count++;
}

static mock_acct *find_acct(mock_pg *pg, const char *id) {
	for (size_t i = 0; i < 8; i++) {
		if (pg->accts[i].in_use && strcmp(pg->accts[i].id, id) == 0) return &pg->accts[i];
	}
	return NULL;
}

static void grant_skin(mock_pg *pg, const char *acct_id, const char *kind, int item_id, int lvl, int candy) {
	for (size_t i = 0; i < 64; i++) {
		if (pg->skins[i].in_use && strcmp(pg->skins[i].account_id, acct_id) == 0 &&
		    strcmp(pg->skins[i].kind, kind) == 0 && pg->skins[i].item_id == item_id) {
			if (lvl > pg->skins[i].level) pg->skins[i].level = lvl;
			pg->skins[i].candy += candy;
			return;
		}
	}
	for (size_t i = 0; i < 64; i++) {
		if (!pg->skins[i].in_use) {
			pg->skins[i].in_use = true;
			snprintf(pg->skins[i].account_id, sizeof(pg->skins[i].account_id), "%s", acct_id);
			snprintf(pg->skins[i].kind, sizeof(pg->skins[i].kind), "%s", kind);
			pg->skins[i].item_id = item_id;
			pg->skins[i].level = lvl;
			pg->skins[i].candy = candy;
			return;
		}
	}
}

static int mock_pg_exec(void *impl, const char *sql, int nparams, const char *const *params, fg_pg_result *out) {
	mock_pg *pg = (mock_pg *)impl;
	memset(out, 0, sizeof(*out));

	if (strcmp(sql, "SELECT 1") == 0) return 0;

	if (strstr(sql, "FROM device_credentials d JOIN accounts a")) {
		for (size_t i = 0; i < 16; i++) {
			if (pg->devices[i].in_use && strcmp(pg->devices[i].hash_hex, params[0]) == 0) {
				mock_acct *a = find_acct(pg, pg->devices[i].account_id);
				if (a) {
					const char *row[6] = {
						a->id, a->display_name, a->username,
						a->is_anonymous ? "t" : "f", "2026-12-01T00:00:00Z",
						a->disabled ? "t" : "f"
					};
					pg_add_row(out, 6, row);
				}
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "INSERT INTO accounts")) {
		for (size_t i = 0; i < 8; i++) {
			if (!pg->accts[i].in_use) {
				mock_acct *a = &pg->accts[i];
				memset(a, 0, sizeof(*a));
				a->in_use = true;
				snprintf(a->id, sizeof(a->id), "%s", params[0]);
				snprintf(a->display_name, sizeof(a->display_name), "%s", params[1]);
				a->is_anonymous = true;
				a->gold_base = 101.0;
				a->diamond_base = 5.0;
				a->banana_base = 1.0;
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "INSERT INTO progress")) return 0;
	if (strstr(sql, "INSERT INTO account_grants")) return 0;
	if (strstr(sql, "UPDATE device_credentials SET last_seen_at")) return 0;

	if (strstr(sql, "INSERT INTO device_credentials")) {
		for (size_t i = 0; i < 16; i++) {
			if (pg->devices[i].in_use && strcmp(pg->devices[i].hash_hex, params[1]) == 0) {
				if (strcmp(pg->devices[i].account_id, params[0]) == 0) {
					const char *row[1] = { pg->devices[i].account_id };
					pg_add_row(out, 1, row);
				}
				return 0;
			}
		}
		for (size_t i = 0; i < 16; i++) {
			if (!pg->devices[i].in_use) {
				pg->devices[i].in_use = true;
				snprintf(pg->devices[i].account_id, sizeof(pg->devices[i].account_id), "%s", params[0]);
				snprintf(pg->devices[i].hash_hex, sizeof(pg->devices[i].hash_hex), "%s", params[1]);
				const char *row[1] = { pg->devices[i].account_id };
				pg_add_row(out, 1, row);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "WITH retired AS")) {
		for (size_t i = 0; i < 32; i++) {
			if (pg->sessions[i].in_use && strcmp(pg->sessions[i].id, params[0]) == 0 && !pg->sessions[i].revoked) {
				pg->sessions[i].revoked = true;
				for (size_t j = 0; j < 32; j++) {
					if (!pg->sessions[j].in_use) {
						pg->sessions[j].in_use = true;
						snprintf(pg->sessions[j].id, sizeof(pg->sessions[j].id), "%s", params[1]);
						snprintf(pg->sessions[j].account_id, sizeof(pg->sessions[j].account_id), "%s", params[2]);
						snprintf(pg->sessions[j].family_id, sizeof(pg->sessions[j].family_id), "%s", params[3]);
						snprintf(pg->sessions[j].refresh_hex, sizeof(pg->sessions[j].refresh_hex), "%s", params[4]);
						snprintf(pg->sessions[j].user_agent, sizeof(pg->sessions[j].user_agent), "%s", params[6]);
						const char *row[1] = { pg->sessions[j].id };
						pg_add_row(out, 1, row);
						return 0;
					}
				}
			}
		}
		return 0;
	}

	if (strstr(sql, "INSERT INTO sessions")) {
		for (size_t i = 0; i < 32; i++) {
			if (!pg->sessions[i].in_use) {
				pg->sessions[i].in_use = true;
				snprintf(pg->sessions[i].id, sizeof(pg->sessions[i].id), "%s", params[0]);
				snprintf(pg->sessions[i].account_id, sizeof(pg->sessions[i].account_id), "%s", params[1]);
				snprintf(pg->sessions[i].family_id, sizeof(pg->sessions[i].family_id), "%s", params[0]);
				snprintf(pg->sessions[i].refresh_hex, sizeof(pg->sessions[i].refresh_hex), "%s", params[2]);
				if (nparams >= 5 && params[4]) {
					snprintf(pg->sessions[i].user_agent, sizeof(pg->sessions[i].user_agent), "%s", params[4]);
				}
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "FROM sessions s JOIN accounts a")) {
		for (size_t i = 0; i < 32; i++) {
			if (pg->sessions[i].in_use && strcmp(pg->sessions[i].refresh_hex, params[0]) == 0) {
				mock_acct *a = find_acct(pg, pg->sessions[i].account_id);
				if (a) {
					const char *row[10] = {
						pg->sessions[i].id, pg->sessions[i].account_id, pg->sessions[i].family_id,
						pg->sessions[i].revoked ? "t" : "f", pg->sessions[i].expired ? "t" : "f",
						a->disabled ? "t" : "f", a->display_name, a->username,
						a->is_anonymous ? "t" : "f", "2026-12-01T00:00:00Z"
					};
					pg_add_row(out, 10, row);
				}
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "FROM accounts WHERE username = $1")) {
		for (size_t i = 0; i < 8; i++) {
			if (pg->accts[i].in_use && strcmp(pg->accts[i].username, params[0]) == 0) {
				mock_acct *a = &pg->accts[i];
				const char *row[7] = {
					a->id, a->username, a->password_hash, a->display_name,
					a->is_anonymous ? "t" : "f", "2026-12-01T00:00:00Z", a->disabled ? "t" : "f"
				};
				pg_add_row(out, 7, row);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "UPDATE accounts SET username = $2, password_hash = $3")) {
		for (size_t i = 0; i < 8; i++) {
			if (pg->accts[i].in_use && strcmp(pg->accts[i].username, params[1]) == 0) {
				snprintf(out->err, sizeof(out->err), "ERROR: 23505 duplicate key value violates unique constraint \"accounts_username_key\"");
				return -1;
			}
		}
		mock_acct *a = find_acct(pg, params[0]);
		if (a && a->is_anonymous && !a->disabled) {
			snprintf(a->username, sizeof(a->username), "%s", params[1]);
			snprintf(a->password_hash, sizeof(a->password_hash), "%s", params[2]);
			a->is_anonymous = false;
			const char *row[2] = { a->display_name, "2026-12-01T00:00:00Z" };
			pg_add_row(out, 2, row);
		}
		return 0;
	}

	if (strstr(sql, "UPDATE accounts SET username = $2, updated_at")) {
		for (size_t i = 0; i < 8; i++) {
			if (pg->accts[i].in_use && strcmp(pg->accts[i].username, params[1]) == 0) {
				snprintf(out->err, sizeof(out->err), "ERROR: 23505 duplicate key value violates unique constraint \"accounts_username_key\"");
				return -1;
			}
		}
		mock_acct *a = find_acct(pg, params[0]);
		if (a && !a->is_anonymous && !a->disabled) {
			snprintf(a->username, sizeof(a->username), "%s", params[1]);
			const char *row[2] = { a->display_name, "2026-12-01T00:00:00Z" };
			pg_add_row(out, 2, row);
		}
		return 0;
	}

	if (strstr(sql, "SELECT (disabled_at IS NOT NULL) FROM accounts WHERE id = $1")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			const char *row[1] = { a->disabled ? "t" : "f" };
			pg_add_row(out, 1, row);
		}
		return 0;
	}

	if (strstr(sql, "SELECT is_anonymous, COALESCE(password_hash")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			const char *row[3] = { a->is_anonymous ? "t" : "f", a->password_hash, a->disabled ? "t" : "f" };
			pg_add_row(out, 3, row);
		}
		return 0;
	}

	if (strstr(sql, "UPDATE accounts SET password_hash = $2")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a && !a->is_anonymous && !a->disabled) {
			snprintf(a->password_hash, sizeof(a->password_hash), "%s", params[1]);
			const char *row[1] = { a->id };
			pg_add_row(out, 1, row);
		}
		return 0;
	}

	if (strstr(sql, "UPDATE accounts SET display_name = $1")) {
		mock_acct *a = find_acct(pg, params[1]);
		if (a) snprintf(a->display_name, sizeof(a->display_name), "%s", params[0]);
		return 0;
	}

	if (strstr(sql, "DELETE FROM accounts WHERE id = $1")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			a->in_use = false;
			const char *row[1] = { params[0] };
			pg_add_row(out, 1, row);
		}
		return 0;
	}

	if (strstr(sql, "UPDATE sessions SET revoked_at = now() WHERE family_id = $1")) {
		for (size_t i = 0; i < 32; i++) {
			if (pg->sessions[i].in_use && strcmp(pg->sessions[i].family_id, params[0]) == 0 && !pg->sessions[i].revoked) {
				pg->sessions[i].revoked = true;
				const char *row[1] = { pg->sessions[i].id };
				pg_add_row(out, 1, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "UPDATE sessions SET revoked_at = now() WHERE account_id = $1")) {
		for (size_t i = 0; i < 32; i++) {
			if (pg->sessions[i].in_use && strcmp(pg->sessions[i].account_id, params[0]) == 0 && !pg->sessions[i].revoked) {
				pg->sessions[i].revoked = true;
				const char *row[1] = { pg->sessions[i].id };
				pg_add_row(out, 1, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "UPDATE sessions SET revoked_at = now() WHERE id = $1 AND account_id = $2")) {
		for (size_t i = 0; i < 32; i++) {
			if (pg->sessions[i].in_use && strcmp(pg->sessions[i].id, params[0]) == 0 &&
			    strcmp(pg->sessions[i].account_id, params[1]) == 0 && !pg->sessions[i].revoked) {
				pg->sessions[i].revoked = true;
				const char *row[1] = { pg->sessions[i].id };
				pg_add_row(out, 1, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "FROM sessions WHERE account_id = $1")) {
		for (size_t i = 0; i < 32; i++) {
			if (pg->sessions[i].in_use && strcmp(pg->sessions[i].account_id, params[0]) == 0 &&
			    !pg->sessions[i].revoked && !pg->sessions[i].expired) {
				const char *row[4] = {
					pg->sessions[i].id, "2026-12-01T00:00:00Z",
					"2027-03-01T00:00:00Z", pg->sessions[i].user_agent
				};
				pg_add_row(out, 4, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "INSERT INTO passkey_ceremonies")) {
		for (size_t i = 0; i < 16; i++) {
			if (!pg->ceremonies[i].in_use) {
				pg->ceremonies[i].in_use = true;
				snprintf(pg->ceremonies[i].id, sizeof(pg->ceremonies[i].id), "%s", params[0]);
				if (nparams == 3) {
					pg->ceremonies[i].account_id[0] = '\0';
					snprintf(pg->ceremonies[i].rp_id, sizeof(pg->ceremonies[i].rp_id), "%s", params[1]);
					snprintf(pg->ceremonies[i].kind, sizeof(pg->ceremonies[i].kind), "discoverable_assertion");
					snprintf(pg->ceremonies[i].session, sizeof(pg->ceremonies[i].session), "%s", params[2]);
				} else {
					snprintf(pg->ceremonies[i].account_id, sizeof(pg->ceremonies[i].account_id), "%s", params[1]);
					snprintf(pg->ceremonies[i].rp_id, sizeof(pg->ceremonies[i].rp_id), "%s", params[2]);
					snprintf(pg->ceremonies[i].kind, sizeof(pg->ceremonies[i].kind), "enrollment");
					snprintf(pg->ceremonies[i].session, sizeof(pg->ceremonies[i].session), "%s", params[3]);
				}
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "DELETE FROM passkey_ceremonies")) {
		for (size_t i = 0; i < 16; i++) {
			if (pg->ceremonies[i].in_use && strcmp(pg->ceremonies[i].id, params[0]) == 0 &&
			    strcmp(pg->ceremonies[i].rp_id, params[1]) == 0) {
				if (nparams == 3 && strcmp(pg->ceremonies[i].account_id, params[2]) != 0) continue;
				pg->ceremonies[i].in_use = false;
				const char *row[1] = { pg->ceremonies[i].session };
				pg_add_row(out, 1, row);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "INSERT INTO passkey_credentials")) {
		for (size_t i = 0; i < 16; i++) {
			if (!pg->passkeys[i].in_use) {
				pg->passkeys[i].in_use = true;
				snprintf(pg->passkeys[i].account_id, sizeof(pg->passkeys[i].account_id), "%s", params[0]);
				snprintf(pg->passkeys[i].rp_id, sizeof(pg->passkeys[i].rp_id), "%s", params[1]);
				snprintf(pg->passkeys[i].cred_hex, sizeof(pg->passkeys[i].cred_hex), "%s", params[2]);
				snprintf(pg->passkeys[i].name, sizeof(pg->passkeys[i].name), "%s", params[3]);
				snprintf(pg->passkeys[i].credential, sizeof(pg->passkeys[i].credential), "%s", params[4]);
				const char *row[1] = { pg->passkeys[i].account_id };
				pg_add_row(out, 1, row);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "FROM passkey_credentials p JOIN accounts a")) {
		for (size_t i = 0; i < 16; i++) {
			if (pg->passkeys[i].in_use && strcmp(pg->passkeys[i].rp_id, params[0]) == 0 &&
			    strcmp(pg->passkeys[i].cred_hex, params[1]) == 0) {
				mock_acct *a = find_acct(pg, pg->passkeys[i].account_id);
				if (a) {
					const char *row[7] = {
						a->id, a->display_name, a->username, a->is_anonymous ? "t" : "f",
						"2026-12-01T00:00:00Z", a->disabled ? "t" : "f", pg->passkeys[i].credential
					};
					pg_add_row(out, 7, row);
				}
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "UPDATE passkey_credentials SET last_used_at")) return 0;

	if (strstr(sql, "SELECT encode(credential_id, 'hex'), name")) {
		for (size_t i = 0; i < 16; i++) {
			if (pg->passkeys[i].in_use && strcmp(pg->passkeys[i].account_id, params[0]) == 0 &&
			    strcmp(pg->passkeys[i].rp_id, params[1]) == 0) {
				const char *row[4] = { pg->passkeys[i].cred_hex, pg->passkeys[i].name, "2026-12-01T00:00:00Z", "" };
				pg_add_row(out, 4, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "SELECT encode(credential_id, 'hex') FROM passkey_credentials")) {
		for (size_t i = 0; i < 16; i++) {
			if (pg->passkeys[i].in_use && strcmp(pg->passkeys[i].account_id, params[0]) == 0 &&
			    strcmp(pg->passkeys[i].rp_id, params[1]) == 0) {
				const char *row[1] = { pg->passkeys[i].cred_hex };
				pg_add_row(out, 1, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "UPDATE passkey_credentials SET name = $4")) {
		for (size_t i = 0; i < 16; i++) {
			if (pg->passkeys[i].in_use && strcmp(pg->passkeys[i].account_id, params[0]) == 0 &&
			    strcmp(pg->passkeys[i].rp_id, params[1]) == 0 &&
			    strcmp(pg->passkeys[i].cred_hex, params[2]) == 0) {
				snprintf(pg->passkeys[i].name, sizeof(pg->passkeys[i].name), "%s", params[3]);
				const char *row[1] = { pg->passkeys[i].name };
				pg_add_row(out, 1, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "DELETE FROM passkey_credentials")) {
		for (size_t i = 0; i < 16; i++) {
			if (pg->passkeys[i].in_use && strcmp(pg->passkeys[i].account_id, params[0]) == 0 &&
			    strcmp(pg->passkeys[i].rp_id, params[1]) == 0 &&
			    strcmp(pg->passkeys[i].cred_hex, params[2]) == 0) {
				pg->passkeys[i].in_use = false;
				const char *row[1] = { pg->passkeys[i].name };
				pg_add_row(out, 1, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "SELECT response::text FROM idempotency_receipts")) {
		for (size_t i = 0; i < 64; i++) {
			if (pg->receipts[i].in_use && strcmp(pg->receipts[i].account_id, params[0]) == 0 &&
			    strcmp(pg->receipts[i].scope, params[1]) == 0 &&
			    strcmp(pg->receipts[i].key_hex, params[2]) == 0) {
				const char *row[1] = { pg->receipts[i].response };
				pg_add_row(out, 1, row);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "SELECT COALESCE(display_name,'Gorilla'), COALESCE(username::text,''), is_anonymous FROM accounts")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			const char *row[3] = { a->display_name, a->username, a->is_anonymous ? "t" : "f" };
			pg_add_row(out, 3, row);
		}
		return 0;
	}

	if (strstr(sql, "SELECT cleared_level, endless_best")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			char b[13][32];
			snprintf(b[0], 32, "%d", a->cleared_level);
			snprintf(b[1], 32, "%d", a->endless_best);
			snprintf(b[2], 32, "%d", a->slot_machine_level);
			snprintf(b[3], 32, "%d", a->player_rank);
			snprintf(b[4], 32, "%d", a->chest_progress);
			snprintf(b[5], 32, "%.17g", a->gold_base);
			snprintf(b[6], 32, "%lld", a->gold_k);
			snprintf(b[7], 32, "%.17g", a->diamond_base);
			snprintf(b[8], 32, "%lld", a->diamond_k);
			snprintf(b[9], 32, "%.17g", a->banana_base);
			snprintf(b[10], 32, "%lld", a->banana_k);
			snprintf(b[11], 32, "%d", a->selected_skin_id);
			snprintf(b[12], 32, "%d", a->selected_wing_id);
			const char *row[13];
			for (int k = 0; k < 13; k++) row[k] = b[k];
			pg_add_row(out, 13, row);
		}
		return 0;
	}

	if (strstr(sql, "SELECT gold_base, gold_k_power")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			char b[7][32];
			snprintf(b[0], 32, "%.17g", a->gold_base);
			snprintf(b[1], 32, "%lld", a->gold_k);
			snprintf(b[2], 32, "%.17g", a->diamond_base);
			snprintf(b[3], 32, "%lld", a->diamond_k);
			snprintf(b[4], 32, "%.17g", a->banana_base);
			snprintf(b[5], 32, "%lld", a->banana_k);
			snprintf(b[6], 32, "%d", a->slot_jackpot_remaining);
			const char *row[7];
			for (int k = 0; k < 7; k++) row[k] = b[k];
			pg_add_row(out, 7, row);
		}
		return 0;
	}

	if (strstr(sql, "SELECT selected_skin_id, selected_wing_id FROM progress")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			char b0[16], b1[16];
			snprintf(b0, sizeof(b0), "%d", a->selected_skin_id);
			snprintf(b1, sizeof(b1), "%d", a->selected_wing_id);
			const char *row[2] = { b0, b1 };
			pg_add_row(out, 2, row);
		}
		return 0;
	}

	if (strstr(sql, "INSERT INTO skin_ownership") && strstr(sql, "VALUES ($1, 'gorilla', 0, 1)")) {
		grant_skin(pg, params[0], "gorilla", 0, 1, 0);
		grant_skin(pg, params[0], "wing", 0, 1, 0);
		return 0;
	}

	if (strstr(sql, "INSERT INTO skin_ownership") && strstr(sql, "FROM progress p CROSS JOIN skin_catalog")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			grant_skin(pg, a->id, "gorilla", 0, 1, 0);
			grant_skin(pg, a->id, "gorilla", 42, 1, 0);
			if (a->cleared_level + 1 >= 7) grant_skin(pg, a->id, "gorilla", 6, 1, 0);
			if (a->endless_best >= 500) grant_skin(pg, a->id, "gorilla", 12, 1, 0);
		}
		return 0;
	}

	if (strstr(sql, "SELECT kind, item_id, level, candy FROM skin_ownership")) {
		for (size_t i = 0; i < 64; i++) {
			if (pg->skins[i].in_use && strcmp(pg->skins[i].account_id, params[0]) == 0 && pg->skins[i].level > 0) {
				char b1[16], b2[16], b3[16];
				snprintf(b1, sizeof(b1), "%d", pg->skins[i].item_id);
				snprintf(b2, sizeof(b2), "%d", pg->skins[i].level);
				snprintf(b3, sizeof(b3), "%d", pg->skins[i].candy);
				const char *row[4] = { pg->skins[i].kind, b1, b2, b3 };
				pg_add_row(out, 4, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "SELECT count(*) FROM skin_ownership")) {
		int cnt = 0;
		for (size_t i = 0; i < 64; i++) {
			if (pg->skins[i].in_use && strcmp(pg->skins[i].account_id, params[0]) == 0 &&
			    strcmp(pg->skins[i].kind, "gorilla") == 0 && pg->skins[i].level > 0) {
				cnt++;
			}
		}
		char b[16];
		snprintf(b, sizeof(b), "%d", cnt);
		const char *row[1] = { b };
		pg_add_row(out, 1, row);
		return 0;
	}

	if (strstr(sql, "SELECT (level > 0) FROM skin_ownership")) {
		int target = atoi(params[2]);
		for (size_t i = 0; i < 64; i++) {
			if (pg->skins[i].in_use && strcmp(pg->skins[i].account_id, params[0]) == 0 &&
			    strcmp(pg->skins[i].kind, params[1]) == 0 && pg->skins[i].item_id == target &&
			    pg->skins[i].level > 0) {
				const char *row[1] = { "t" };
				pg_add_row(out, 1, row);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "UPDATE progress SET selected_skin_id = $2")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) a->selected_skin_id = atoi(params[1]);
		return 0;
	}
	if (strstr(sql, "UPDATE progress SET selected_wing_id = $2")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) a->selected_wing_id = atoi(params[1]);
		return 0;
	}

	if (strstr(sql, "SELECT c.get_way, c.require_value")) {
		mock_acct *a = find_acct(pg, params[0]);
		int item_id = atoi(params[2]);
		if (a && strcmp(params[1], "gorilla") == 0) {
			int gw = -1, rv = 0;
			if (item_id == 1) { gw = 1; rv = 0; }
			else if (item_id == 6) { gw = 2; rv = 7; }
			else if (item_id == 12) { gw = 3; rv = 500; }
			else if (item_id == 3) { gw = 0; rv = 0; }
			if (gw >= 0) {
				char b[4][16];
				snprintf(b[0], 16, "%d", gw);
				snprintf(b[1], 16, "%d", rv);
				snprintf(b[2], 16, "%d", a->cleared_level);
				snprintf(b[3], 16, "%d", a->endless_best);
				const char *row[4] = { b[0], b[1], b[2], b[3] };
				pg_add_row(out, 4, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "UPDATE progress SET endless_best = GREATEST")) {
		mock_acct *a = find_acct(pg, params[0]);
		int v = atoi(params[1]);
		if (a && v > a->endless_best) a->endless_best = v;
		return 0;
	}

	if (strstr(sql, "INSERT INTO skin_ownership (account_id, kind, item_id, level) VALUES ($1, $2, $3::int, 1)")) {
		grant_skin(pg, params[0], params[1], atoi(params[2]), 1, 0);
		return 0;
	}

	if (strstr(sql, "SELECT level, candy FROM skin_ownership")) {
		int target = atoi(params[1]);
		for (size_t i = 0; i < 64; i++) {
			if (pg->skins[i].in_use && strcmp(pg->skins[i].account_id, params[0]) == 0 &&
			    strcmp(pg->skins[i].kind, "gorilla") == 0 && pg->skins[i].item_id == target) {
				char b0[16], b1[16];
				snprintf(b0, sizeof(b0), "%d", pg->skins[i].level);
				snprintf(b1, sizeof(b1), "%d", pg->skins[i].candy);
				const char *row[2] = { b0, b1 };
				pg_add_row(out, 2, row);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "UPDATE skin_ownership SET level = $3::int, candy = candy - $4::int")) {
		int target = atoi(params[1]);
		for (size_t i = 0; i < 64; i++) {
			if (pg->skins[i].in_use && strcmp(pg->skins[i].account_id, params[0]) == 0 &&
			    strcmp(pg->skins[i].kind, "gorilla") == 0 && pg->skins[i].item_id == target) {
				pg->skins[i].level = atoi(params[2]);
				pg->skins[i].candy -= atoi(params[3]);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "SELECT item_id FROM skin_catalog WHERE kind = 'gorilla'")) {
		const char *r1[1] = { "3" };
		const char *r2[1] = { "15" };
		pg_add_row(out, 1, r1);
		pg_add_row(out, 1, r2);
		return 0;
	}
	if (strstr(sql, "SELECT item_id FROM skin_catalog WHERE kind = 'wing'")) {
		const char *r1[1] = { "1" };
		const char *r2[1] = { "2" };
		pg_add_row(out, 1, r1);
		pg_add_row(out, 1, r2);
		return 0;
	}

	if (strstr(sql, "UPDATE progress SET diamond_base = $2::double precision")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			a->diamond_base = strtod(params[1], NULL);
			a->diamond_k = strtoll(params[2], NULL, 10);
		}
		return 0;
	}

	if (strstr(sql, "RETURNING (xmax = 0)")) {
		int iid = atoi(params[2]);
		bool is_new = true;
		for (size_t i = 0; i < 64; i++) {
			if (pg->skins[i].in_use && strcmp(pg->skins[i].account_id, params[0]) == 0 &&
			    strcmp(pg->skins[i].kind, params[1]) == 0 && pg->skins[i].item_id == iid &&
			    pg->skins[i].level > 0) {
				is_new = false;
				if (strcmp(params[1], "gorilla") == 0) pg->skins[i].candy += 2;
				break;
			}
		}
		if (is_new) grant_skin(pg, params[0], params[1], iid, 1, 0);
		const char *row[1] = { is_new ? "t" : "f" };
		pg_add_row(out, 1, row);
		return 0;
	}

	if (strstr(sql, "SELECT (c.ability_power * o.level + 100) * 0.01")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a && a->selected_skin_id == 3) {
			const char *row[1] = { "1.01" };
			pg_add_row(out, 1, row);
		}
		return 0;
	}

	if (strstr(sql, "INSERT INTO idempotency_receipts") && strstr(sql, "WITH upd AS")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (!a) return 0;
		const char *scope = NULL, *khex = NULL, *resp_json = NULL;
		if (strstr(sql, "slot_jackpot_remaining")) {
			a->gold_base = strtod(params[1], NULL);
			a->gold_k = strtoll(params[2], NULL, 10);
			a->diamond_base = strtod(params[3], NULL);
			a->diamond_k = strtoll(params[4], NULL, 10);
			a->banana_base = strtod(params[5], NULL);
			a->banana_k = strtoll(params[6], NULL, 10);
			a->slot_jackpot_remaining = atoi(params[7]);
			scope = "slot/spin";
			khex = params[8];
			resp_json = params[9];
		} else if (strstr(sql, "diamond_base = $4")) {
			a->gold_base = strtod(params[1], NULL);
			a->gold_k = strtoll(params[2], NULL, 10);
			a->diamond_base = strtod(params[3], NULL);
			a->diamond_k = strtoll(params[4], NULL, 10);
			scope = "slot/chest";
			khex = params[5];
			resp_json = params[6];
		} else if (strstr(sql, "banana_base = $2")) {
			a->banana_base = strtod(params[1], NULL);
			a->banana_k = strtoll(params[2], NULL, 10);
			scope = "lottery/banana-value";
			khex = params[3];
			resp_json = params[4];
		} else if (strstr(sql, "'run/bananas'")) {
			a->gold_base = strtod(params[1], NULL);
			a->gold_k = strtoll(params[2], NULL, 10);
			scope = "run/bananas";
			khex = params[3];
			resp_json = params[4];
		} else {
			if (strstr(sql, "gold_base")) {
				a->gold_base = strtod(params[1], NULL);
				a->gold_k = strtoll(params[2], NULL, 10);
			} else if (strstr(sql, "diamond_base")) {
				a->diamond_base = strtod(params[1], NULL);
				a->diamond_k = strtoll(params[2], NULL, 10);
			} else if (strstr(sql, "banana_base")) {
				a->banana_base = strtod(params[1], NULL);
				a->banana_k = strtoll(params[2], NULL, 10);
			}
			scope = params[3];
			khex = params[4];
			resp_json = params[5];
		}
		for (size_t i = 0; i < 64; i++) {
			if (!pg->receipts[i].in_use) {
				pg->receipts[i].in_use = true;
				snprintf(pg->receipts[i].account_id, sizeof(pg->receipts[i].account_id), "%s", params[0]);
				snprintf(pg->receipts[i].scope, sizeof(pg->receipts[i].scope), "%s", scope);
				snprintf(pg->receipts[i].key_hex, sizeof(pg->receipts[i].key_hex), "%s", khex);
				snprintf(pg->receipts[i].response, sizeof(pg->receipts[i].response), "%s", resp_json);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "WITH item_upd AS")) {
		mock_acct *a = find_acct(pg, params[0]);
		for (size_t i = 0; i < 32; i++) {
			if (pg->inv[i].in_use && strcmp(pg->inv[i].account_id, params[0]) == 0 &&
			    strcmp(pg->inv[i].instance_id, params[1]) == 0 && pg->inv[i].remaining_uses > 0) {
				pg->inv[i].remaining_uses--;
				if (a) {
					if (strstr(sql, "gold_base")) {
						a->gold_base = strtod(params[2], NULL);
						a->gold_k = strtoll(params[3], NULL, 10);
					} else {
						a->diamond_base = strtod(params[2], NULL);
						a->diamond_k = strtoll(params[3], NULL, 10);
					}
				}
				for (size_t r = 0; r < 64; r++) {
					if (!pg->receipts[r].in_use) {
						pg->receipts[r].in_use = true;
						snprintf(pg->receipts[r].account_id, sizeof(pg->receipts[r].account_id), "%s", params[0]);
						snprintf(pg->receipts[r].scope, sizeof(pg->receipts[r].scope), "inventory/consume");
						snprintf(pg->receipts[r].key_hex, sizeof(pg->receipts[r].key_hex), "%s", params[4]);
						snprintf(pg->receipts[r].response, sizeof(pg->receipts[r].response), "%s", params[5]);
						break;
					}
				}
				const char *row[1] = { params[0] };
				pg_add_row(out, 1, row);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "INSERT INTO idempotency_receipts")) {
		const char *scope = "unknown";
		if (strstr(sql, "'skins/upgrade'")) scope = "skins/upgrade";
		else if (strstr(sql, "'gatcha/draw'")) scope = "gatcha/draw";
		else if (strstr(sql, "'stats/endless'")) scope = "stats/endless";
		else if (strstr(sql, "'inventory/open'")) scope = "inventory/open";
		for (size_t i = 0; i < 64; i++) {
			if (!pg->receipts[i].in_use) {
				pg->receipts[i].in_use = true;
				snprintf(pg->receipts[i].account_id, sizeof(pg->receipts[i].account_id), "%s", params[0]);
				snprintf(pg->receipts[i].scope, sizeof(pg->receipts[i].scope), "%s", scope);
				snprintf(pg->receipts[i].key_hex, sizeof(pg->receipts[i].key_hex), "%s", params[1]);
				snprintf(pg->receipts[i].response, sizeof(pg->receipts[i].response), "%s", params[2]);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "SELECT item_id, remaining_uses FROM inventory_items")) {
		for (size_t i = 0; i < 32; i++) {
			if (pg->inv[i].in_use && strcmp(pg->inv[i].account_id, params[0]) == 0 &&
			    strcmp(pg->inv[i].instance_id, params[1]) == 0) {
				char b[16];
				snprintf(b, sizeof(b), "%d", pg->inv[i].remaining_uses);
				const char *row[2] = { pg->inv[i].item_id, b };
				pg_add_row(out, 2, row);
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "SELECT item_id, instance_id, remaining_uses FROM inventory_items")) {
		for (size_t i = 0; i < 32; i++) {
			if (pg->inv[i].in_use && strcmp(pg->inv[i].account_id, params[0]) == 0 && pg->inv[i].remaining_uses > 0) {
				char b[16];
				snprintf(b, sizeof(b), "%d", pg->inv[i].remaining_uses);
				const char *row[3] = { pg->inv[i].item_id, pg->inv[i].instance_id, b };
				pg_add_row(out, 3, row);
			}
		}
		return 0;
	}

	if (strstr(sql, "SELECT endless_best, chest_progress FROM progress")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			char b0[16], b1[16];
			snprintf(b0, sizeof(b0), "%d", a->endless_best);
			snprintf(b1, sizeof(b1), "%d", a->chest_progress);
			const char *row[2] = { b0, b1 };
			pg_add_row(out, 2, row);
		}
		return 0;
	}

	if (strstr(sql, "UPDATE progress SET endless_best = $2::int, chest_progress = (chest_progress + 1) % 5")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			a->endless_best = atoi(params[1]);
			a->chest_progress = (a->chest_progress + 1) % 5;
			char b[16];
			snprintf(b, sizeof(b), "%d", a->chest_progress);
			const char *row[1] = { b };
			pg_add_row(out, 1, row);
		}
		return 0;
	}

	if (strstr(sql, "INSERT INTO inventory_items")) {
		for (size_t i = 0; i < 32; i++) {
			if (!pg->inv[i].in_use) {
				pg->inv[i].in_use = true;
				snprintf(pg->inv[i].account_id, sizeof(pg->inv[i].account_id), "%s", params[0]);
				snprintf(pg->inv[i].instance_id, sizeof(pg->inv[i].instance_id), "%s", params[1]);
				snprintf(pg->inv[i].item_id, sizeof(pg->inv[i].item_id), "chest_0");
				pg->inv[i].remaining_uses = 1;
				break;
			}
		}
		return 0;
	}

	if (strstr(sql, "UPDATE progress SET slot_machine_level = GREATEST")) {
		mock_acct *a = find_acct(pg, params[0]);
		if (a) {
			int lvl = atoi(params[1]);
			if (lvl > a->slot_machine_level) a->slot_machine_level = lvl;
			char b[16];
			snprintf(b, sizeof(b), "%d", a->slot_machine_level);
			const char *row[1] = { b };
			pg_add_row(out, 1, row);
		}
		return 0;
	}

	if (strstr(sql, "WITH ranked AS")) {
		bool is_endless = strstr(sql, "p.endless_best") != NULL;
		bool is_slot = strstr(sql, "p.slot_machine_level") != NULL;
		int class_filter = params[0] ? atoi(params[0]) : -1;
		int lim = atoi(params[2]);
		int off = atoi(params[3]);
		// Collect eligible accounts
		mock_acct *list[8];
		size_t cnt = 0;
		for (size_t i = 0; i < 8; i++) {
			if (!pg->accts[i].in_use || pg->accts[i].disabled) continue;
			int sc = is_endless ? pg->accts[i].endless_best
			         : (is_slot ? pg->accts[i].slot_machine_level : pg->accts[i].cleared_level);
			if (sc <= 0) continue;
			if (class_filter >= 0 && pg->accts[i].player_rank != class_filter) continue;
			list[cnt++] = &pg->accts[i];
		}
		// Sort DESC by score, ASC by id
		for (size_t i = 0; i < cnt; i++) {
			for (size_t j = i + 1; j < cnt; j++) {
				int si = is_endless ? list[i]->endless_best : (is_slot ? list[i]->slot_machine_level : list[i]->cleared_level);
				int sj = is_endless ? list[j]->endless_best : (is_slot ? list[j]->slot_machine_level : list[j]->cleared_level);
				if (sj > si || (sj == si && strcmp(list[j]->id, list[i]->id) < 0)) {
					mock_acct *tmp = list[i];
					list[i] = list[j];
					list[j] = tmp;
				}
			}
		}
		size_t emitted = 0;
		for (size_t i = 0; i < cnt; i++) {
			if (params[1] && strcmp(list[i]->id, params[1]) != 0) continue;
			if (!params[1] && (int)i < off) continue;
			if (emitted >= (size_t)lim) break;
			int sc = is_endless ? list[i]->endless_best : (is_slot ? list[i]->slot_machine_level : list[i]->cleared_level);
			char sb[16], pb[24];
			snprintf(sb, sizeof(sb), "%d", sc);
			snprintf(pb, sizeof(pb), "%zu", i + 1);
			const char *row[4] = { list[i]->id, list[i]->display_name, sb, pb };
			pg_add_row(out, 4, row);
			emitted++;
		}
		return 0;
	}

	return 0;
}

static const fg_pg_pool_ops MOCK_PG_OPS = {
	.exec_params = mock_pg_exec,
};

typedef struct fake_clock {
	uint64_t ms;
	int64_t sec;
} fake_clock;

static uint64_t clk_ms(void *ud) { return ((fake_clock *)ud)->ms; }
static int64_t clk_sec(void *ud) { return ((fake_clock *)ud)->sec; }

static void http_call(fg_ctx *ctx, const char *method, const char *path, const char *query,
                      const char *bearer, const char *body_json, fg_http_resp *resp) {
	fg_http_header hdrs[2];
	size_t hcnt = 0;
	hdrs[hcnt++] = (fg_http_header){ "Content-Type", "application/json" };
	char auth_val[1200];
	if (bearer && *bearer) {
		snprintf(auth_val, sizeof(auth_val), "Bearer %s", bearer);
		hdrs[hcnt++] = (fg_http_header){ "Authorization", auth_val };
	}
	fg_http_req req = {
		.method = method,
		.path = path,
		.query = query ? query : "",
		.host = "fg.fracit.al",
		.client_ip = "203.0.113.55",
		.headers = hdrs,
		.header_count = hcnt,
		.body = (const uint8_t *)body_json,
		.body_len = body_json ? strlen(body_json) : 0,
	};
	fg_http_resp_init(resp);
	CHECK_EQ(fg_on_http(ctx, &req, resp), 1);
}

// ---- Unit tests ------------------------------------------------------------------------------

static void test_argon2id_and_validation(void) {
	char norm[32];
	CHECK_EQ(fg_username_normalize("  Vida_01 ", norm), 0);
	CHECK_STR(norm, "vida_01");
	CHECK_EQ(fg_username_normalize("ab", norm), -1);
	CHECK_EQ(fg_username_normalize("admin", norm), -2);
	CHECK_EQ(fg_username_normalize("bad-name", norm), -1);

	char err[128];
	CHECK(fg_password_validate("short", err, sizeof(err)) != 0, "short rejected");
	CHECK(fg_password_validate("password123", err, sizeof(err)) != 0, "common rejected");
	CHECK(fg_password_validate("bad\npass1234", err, sizeof(err)) != 0, "control rejected");
	CHECK_EQ(fg_password_validate("correct horse battery", err, sizeof(err)), 0);

	// Verify RFC 9106 / Go-compatible PHC string
	fg_argon2_params fast = { .time = 1, .memory_kib = 8192, .threads = 1, .key_len = 32, .salt_len = 16 };
	char phc[256];
	CHECK_EQ(fg_argon2id_hash("correct horse battery", &fast, phc, sizeof(phc)), 0);
	CHECK(strncmp(phc, "$argon2id$v=19$m=8192,t=1,p=1$", 30) == 0, "PHC header");

	bool rehash = false;
	CHECK_EQ(fg_argon2id_verify("correct horse battery", phc, &fast, &rehash), 0);
	CHECK(!rehash, "no rehash when params match");
	CHECK(fg_argon2id_verify("wrong horse battery", phc, &fast, &rehash) != 0, "wrong password rejected");

	fg_argon2_params stronger = { .time = 2, .memory_kib = 16384, .threads = 1, .key_len = 32, .salt_len = 16 };
	CHECK_EQ(fg_argon2id_verify("correct horse battery", phc, &stronger, &rehash), 0);
	CHECK(rehash, "rehash flagged when stored params are weaker");
}

static void test_infinicoin_and_gatcha_cost(void) {
	fg_bignum a = { 900.0, 0 };
	fg_bignum b = { 200.0, 0 };
	fg_bignum sum = fg_bignum_add(a, b);
	CHECK_EQ(sum.k_power, 1);
	CHECK(fabs(sum.base - 1.1) < 1e-9, "carry to k_power=1");

	fg_bignum diff;
	CHECK_EQ(fg_bignum_sub(sum, (fg_bignum){ 100.0, 0 }, &diff), 0);
	CHECK_EQ(diff.k_power, 1);
	CHECK(fabs(diff.base - 1.0) < 1e-9, "1100 - 100 = 1000");

	CHECK(fg_bignum_sub((fg_bignum){ 5.0, 0 }, (fg_bignum){ 6.0, 0 }, &diff) != 0, "insufficient");

	fg_bignum c2 = fg_gatcha_cost_for_owned(2);
	CHECK_EQ(c2.k_power, 0);
	CHECK(fabs(c2.base - 1.69) < 1e-9, "1.3^2 = 1.69");
}

static fg_ctx *make_test_ctx(mock_redis *rm, mock_pg *pm, fake_clock *clk, bool passkeys) {
	setenv("FG_ARGON2_TIME", "1", 1);
	setenv("FG_ARGON2_MEMORY_KIB", "8192", 1);
	setenv("FG_ARGON2_THREADS", "1", 1);
	if (passkeys) {
		setenv("FG_PASSKEYS_ENABLED", "true", 1);
		setenv("FG_PASSKEY_RP_ID", "pages.eli.gift", 1);
		setenv("FG_PASSKEY_RP_DISPLAY_NAME", "Flying Gorilla", 1);
		setenv("FG_PASSKEY_RP_ORIGINS", "https://pages.eli.gift", 1);
	} else {
		unsetenv("FG_PASSKEYS_ENABLED");
	}
	fg_redis_client *rc = fg_redis_client_wrap(rm, &MOCK_REDIS_OPS, 0);
	fg_pg_pool *pg = fg_pg_pool_wrap(pm, &MOCK_PG_OPS, 0);

	fg_config cfg;
	fg_config_defaults(&cfg);
	cfg.allow_dev_defaults = 1;
	cfg.rate_per_minute = 10000;
	snprintf(cfg.loot_config_path, sizeof(cfg.loot_config_path), "%s/config/loot-replacement-v1.json", FG_SOURCE_DIR);
	fg_host_env env = { .redis = rc, .pg = pg, .now_ms = clk_ms, .wall_sec = clk_sec, .clock_ud = clk };
	char err[256] = "";
	fg_ctx *ctx = fg_new(&cfg, &env, err, sizeof(err));
	CHECK(ctx != NULL, "fg_new: %s", err);
	return ctx;
}

static void free_test_ctx(fg_ctx *ctx) {
	fg_redis_client *rc = ctx->env.redis;
	fg_pg_pool *pg = ctx->env.pg;
	fg_free(ctx);
	fg_redis_client_free(rc);
	fg_pg_pool_free(pg);
}

static void test_accounts_auth_lifecycle(void) {
	mock_redis rm;
	mock_pg pm;
	memset(&rm, 0, sizeof(rm));
	memset(&pm, 0, sizeof(pm));
	fake_clock clk = { .ms = 100000, .sec = 1765000000 };
	fg_ctx *ctx = make_test_ctx(&rm, &pm, &clk, false);

	const char *dev1 = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
	const char *dev2 = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

	fg_http_resp resp;
	char body[512];
	snprintf(body, sizeof(body), "{\"device_key\":\"%s\",\"display_name\":\"Vida\"}", dev1);
	http_call(ctx, "POST", "/v2/accounts/anonymous", "", NULL, body, &resp);
	CHECK_EQ(resp.status, 200);
	const char *acct_raw = NULL, *tok_raw = NULL;
	size_t acct_len = 0, tok_len = 0;
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "account", &acct_raw, &acct_len), 0);
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "tokens", &tok_raw, &tok_len), 0);
	char acct_id[64] = "", access[512] = "", refresh[128] = "", sess_id[64] = "";
	CHECK_EQ(fg_json_get_string(acct_raw, acct_len, "id", acct_id, sizeof(acct_id)), 0);
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "access_token", access, sizeof(access)), 0);
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "refresh_token", refresh, sizeof(refresh)), 0);
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "session_id", sess_id, sizeof(sess_id)), 0);
	fg_http_resp_free(&resp);

	// Claim anonymous account
	http_call(ctx, "POST", "/v2/account/claim", "", access,
	          "{\"username\":\"vida_gorilla\",\"password\":\"correct horse battery\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"is_anonymous\":false") != NULL, "claimed");
	fg_http_resp_free(&resp);

	// Second claim fails with already_claimed
	http_call(ctx, "POST", "/v2/account/claim", "", access,
	          "{\"username\":\"other_name\",\"password\":\"correct horse battery\"}", &resp);
	CHECK_EQ(resp.status, 409);
	CHECK(strstr((const char *)resp.body, "already_claimed") != NULL, "already_claimed");
	fg_http_resp_free(&resp);

	// Login with claimed credentials
	http_call(ctx, "POST", "/v2/auth/login", "", NULL,
	          "{\"username\":\"VIDA_GORILLA\",\"password\":\"correct horse battery\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "tokens", &tok_raw, &tok_len), 0);
	char access2[512] = "", refresh2[128] = "", sess2[64] = "";
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "access_token", access2, sizeof(access2)), 0);
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "refresh_token", refresh2, sizeof(refresh2)), 0);
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "session_id", sess2, sizeof(sess2)), 0);
	fg_http_resp_free(&resp);

	// Bad login
	http_call(ctx, "POST", "/v2/auth/login", "", NULL,
	          "{\"username\":\"vida_gorilla\",\"password\":\"wrong password\"}", &resp);
	CHECK_EQ(resp.status, 401);
	fg_http_resp_free(&resp);

	// Update username & link device
	http_call(ctx, "PATCH", "/v2/account/username", "", access2, "{\"username\":\"vida_new\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "vida_new") != NULL, "username updated");
	fg_http_resp_free(&resp);

	snprintf(body, sizeof(body), "{\"device_key\":\"%s\"}", dev2);
	http_call(ctx, "POST", "/v2/account/link-device", "", access2, body, &resp);
	CHECK_EQ(resp.status, 200);
	fg_http_resp_free(&resp);

	// Sessions list & single session revoke
	http_call(ctx, "GET", "/v2/account/sessions", "", access2, NULL, &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, sess_id) != NULL, "lists session 1");
	CHECK(strstr((const char *)resp.body, sess2) != NULL, "lists session 2");
	fg_http_resp_free(&resp);

	char del_path[128];
	snprintf(del_path, sizeof(del_path), "/v2/account/sessions/%s", sess_id);
	http_call(ctx, "DELETE", del_path, "", access2, NULL, &resp);
	CHECK_EQ(resp.status, 200);
	fg_http_resp_free(&resp);

	// Refresh rotation & replay detection
	snprintf(body, sizeof(body), "{\"refresh_token\":\"%s\"}", refresh2);
	http_call(ctx, "POST", "/v2/auth/refresh", "", NULL, body, &resp);
	CHECK_EQ(resp.status, 200);
	fg_http_resp_free(&resp);

	http_call(ctx, "POST", "/v2/auth/refresh", "", NULL, body, &resp);
	CHECK_EQ(resp.status, 401);
	CHECK(strstr((const char *)resp.body, "refresh_token_reused") != NULL, "replay detected");
	fg_http_resp_free(&resp);

	// Revoked session's access token is now rejected
	http_call(ctx, "GET", "/v2/account", "", access2, NULL, &resp);
	CHECK_EQ(resp.status, 401);
	fg_http_resp_free(&resp);

	// Login again with updated username to continue
	http_call(ctx, "POST", "/v2/auth/login", "", NULL,
	          "{\"username\":\"vida_new\",\"password\":\"correct horse battery\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "tokens", &tok_raw, &tok_len), 0);
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "access_token", access2, sizeof(access2)), 0);
	fg_http_resp_free(&resp);

	// Password change
	http_call(ctx, "POST", "/v2/account/password", "", access2,
	          "{\"current_password\":\"correct horse battery\",\"new_password\":\"another secure pass\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "tokens", &tok_raw, &tok_len), 0);
	char access3[512] = "";
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "access_token", access3, sizeof(access3)), 0);
	fg_http_resp_free(&resp);

	// Delete account
	http_call(ctx, "DELETE", "/v2/account", "", access3, NULL, &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"deleted\":true") != NULL, "account deleted");
	fg_http_resp_free(&resp);

	free_test_ctx(ctx);
}

#if defined(FG_HAVE_OPENSSL) && FG_HAVE_OPENSSL
static void test_passkeys_p256_ceremonies(void) {
	mock_redis rm;
	mock_pg pm;
	memset(&rm, 0, sizeof(rm));
	memset(&pm, 0, sizeof(pm));
	fake_clock clk = { .ms = 100000, .sec = 1765000000 };
	fg_ctx *ctx = make_test_ctx(&rm, &pm, &clk, true);

	fg_http_resp resp;
	http_call(ctx, "POST", "/v2/accounts/anonymous", "", NULL, "{\"display_name\":\"PKUser\"}", &resp);
	CHECK_EQ(resp.status, 200);
	const char *acct_raw = NULL, *tok_raw = NULL;
	size_t acct_len = 0, tok_len = 0;
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "account", &acct_raw, &acct_len), 0);
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "tokens", &tok_raw, &tok_len), 0);
	char acct_id[64] = "", access[512] = "";
	CHECK_EQ(fg_json_get_string(acct_raw, acct_len, "id", acct_id, sizeof(acct_id)), 0);
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "access_token", access, sizeof(access)), 0);
	fg_http_resp_free(&resp);

	// Generate P-256 ECDSA keypair
	EVP_PKEY *pkey = EVP_EC_gen("P-256");
	CHECK(pkey != NULL, "EC P-256 keygen");
	uint8_t pub_oct[65];
	size_t pub_len = sizeof(pub_oct);
	CHECK_EQ(EVP_PKEY_get_octet_string_param(pkey, "pub", pub_oct, sizeof(pub_oct), &pub_len), 1);
	CHECK_EQ(pub_len, 65);
	CHECK_EQ(pub_oct[0], 0x04);

	// 1. Enrollment begin
	http_call(ctx, "POST", "/v2/account/passkeys/begin", "", access, "{}", &resp);
	CHECK_EQ(resp.status, 200);
	char cer_id[96] = "", chal[128] = "";
	CHECK_EQ(fg_json_get_string((const char *)resp.body, resp.body_len, "ceremony_id", cer_id, sizeof(cer_id)), 0);
	const char *opts_raw = NULL, *pk_raw = NULL;
	size_t opts_len = 0, pk_len = 0;
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "options", &opts_raw, &opts_len), 0);
	CHECK_EQ(fg_json_get_raw(opts_raw, opts_len, "publicKey", &pk_raw, &pk_len), 0);
	CHECK_EQ(fg_json_get_string(pk_raw, pk_len, "challenge", chal, sizeof(chal)), 0);
	fg_http_resp_free(&resp);

	// Build COSE_Key (map of 5 entries: 1:2, 3:-7, -1:1, -2:x(32), -3:y(32))
	uint8_t cose[77];
	size_t ci = 0;
	cose[ci++] = 0xA5;
	cose[ci++] = 0x01; cose[ci++] = 0x02;
	cose[ci++] = 0x03; cose[ci++] = 0x26; // -7
	cose[ci++] = 0x20; cose[ci++] = 0x01; // -1: 1
	cose[ci++] = 0x21; cose[ci++] = 0x58; cose[ci++] = 32; // -2: bstr(32)
	memcpy(cose + ci, pub_oct + 1, 32); ci += 32;
	cose[ci++] = 0x22; cose[ci++] = 0x58; cose[ci++] = 32; // -3: bstr(32)
	memcpy(cose + ci, pub_oct + 33, 32); ci += 32;
	CHECK_EQ(ci, 77);

	uint8_t cred_id[16] = { 1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16 };
	uint8_t auth_data[55 + 16 + 77];
	memset(auth_data, 0, sizeof(auth_data));
	fg_sha256((const uint8_t *)"pages.eli.gift", 14, auth_data);
	auth_data[32] = 0x41; // UP | AT
	auth_data[53] = 0x00; auth_data[54] = 16;
	memcpy(auth_data + 55, cred_id, 16);
	memcpy(auth_data + 55 + 16, cose, 77);

	// Build CBOR attestationObject: {"fmt":"none","authData":bstr(148)}
	uint8_t att_obj[256];
	size_t ai = 0;
	att_obj[ai++] = 0xA2;
	att_obj[ai++] = 0x63; memcpy(att_obj + ai, "fmt", 3); ai += 3;
	att_obj[ai++] = 0x64; memcpy(att_obj + ai, "none", 4); ai += 4;
	att_obj[ai++] = 0x68; memcpy(att_obj + ai, "authData", 8); ai += 8;
	att_obj[ai++] = 0x58; att_obj[ai++] = (uint8_t)sizeof(auth_data);
	memcpy(att_obj + ai, auth_data, sizeof(auth_data)); ai += sizeof(auth_data);

	char cd_create[512];
	snprintf(cd_create, sizeof(cd_create),
	         "{\"type\":\"webauthn.create\",\"challenge\":\"%s\",\"origin\":\"https://pages.eli.gift\"}", chal);
	char cd_b64[1024], att_b64[1024], cid_b64[128];
	fg_b64_url_raw_encode((const uint8_t *)cd_create, strlen(cd_create), cd_b64, sizeof(cd_b64));
	fg_b64_url_raw_encode(att_obj, ai, att_b64, sizeof(att_b64));
	fg_b64_url_raw_encode(cred_id, sizeof(cred_id), cid_b64, sizeof(cid_b64));

	char fin_body[4096];
	snprintf(fin_body, sizeof(fin_body),
	         "{\"ceremony_id\":\"%s\",\"name\":\"My YubiKey\",\"credential\":{\"id\":\"%s\",\"rawId\":\"%s\","
	         "\"type\":\"public-key\",\"response\":{\"clientDataJSON\":\"%s\",\"attestationObject\":\"%s\"}}}",
	         cer_id, cid_b64, cid_b64, cd_b64, att_b64);
	http_call(ctx, "POST", "/v2/account/passkeys/finish", "", access, fin_body, &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"enrolled\":true") != NULL, "passkey enrolled");
	fg_http_resp_free(&resp);

	// 2. List & rename passkey
	http_call(ctx, "GET", "/v2/account/passkeys", "", access, NULL, &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "My YubiKey") != NULL, "passkey listed");
	fg_http_resp_free(&resp);

	char pk_path[160];
	snprintf(pk_path, sizeof(pk_path), "/v2/account/passkeys/%s", cid_b64);
	http_call(ctx, "PATCH", pk_path, "", access, "{\"name\":\"Renamed Key\"}", &resp);
	CHECK_EQ(resp.status, 200);
	fg_http_resp_free(&resp);

	// 3. Assertion login
	http_call(ctx, "POST", "/v2/auth/passkey/begin", "", NULL, "{}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK_EQ(fg_json_get_string((const char *)resp.body, resp.body_len, "ceremony_id", cer_id, sizeof(cer_id)), 0);
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "options", &opts_raw, &opts_len), 0);
	CHECK_EQ(fg_json_get_raw(opts_raw, opts_len, "publicKey", &pk_raw, &pk_len), 0);
	CHECK_EQ(fg_json_get_string(pk_raw, pk_len, "challenge", chal, sizeof(chal)), 0);
	fg_http_resp_free(&resp);

	char cd_get[512];
	snprintf(cd_get, sizeof(cd_get),
	         "{\"type\":\"webauthn.get\",\"challenge\":\"%s\",\"origin\":\"https://pages.eli.gift\"}", chal);
	uint8_t cd_hash[32];
	fg_sha256((const uint8_t *)cd_get, strlen(cd_get), cd_hash);

	uint8_t assert_ad[37];
	memset(assert_ad, 0, sizeof(assert_ad));
	fg_sha256((const uint8_t *)"pages.eli.gift", 14, assert_ad);
	assert_ad[32] = 0x01; // UP
	assert_ad[36] = 1;    // signCount = 1

	uint8_t to_sign[37 + 32];
	memcpy(to_sign, assert_ad, 37);
	memcpy(to_sign + 37, cd_hash, 32);

	uint8_t sig[128];
	size_t sig_len = sizeof(sig);
	EVP_MD_CTX *mctx = EVP_MD_CTX_new();
	CHECK(mctx != NULL, "md ctx");
	CHECK_EQ(EVP_DigestSignInit(mctx, NULL, EVP_sha256(), NULL, pkey), 1);
	CHECK_EQ(EVP_DigestSign(mctx, sig, &sig_len, to_sign, sizeof(to_sign)), 1);
	EVP_MD_CTX_free(mctx);

	char cdg_b64[1024], ad_b64[128], sig_b64[256], uh_b64[128];
	fg_b64_url_raw_encode((const uint8_t *)cd_get, strlen(cd_get), cdg_b64, sizeof(cdg_b64));
	fg_b64_url_raw_encode(assert_ad, sizeof(assert_ad), ad_b64, sizeof(ad_b64));
	fg_b64_url_raw_encode(sig, sig_len, sig_b64, sizeof(sig_b64));
	fg_b64_url_raw_encode((const uint8_t *)acct_id, strlen(acct_id), uh_b64, sizeof(uh_b64));

	snprintf(fin_body, sizeof(fin_body),
	         "{\"ceremony_id\":\"%s\",\"credential\":{\"id\":\"%s\",\"rawId\":\"%s\",\"type\":\"public-key\","
	         "\"response\":{\"clientDataJSON\":\"%s\",\"authenticatorData\":\"%s\",\"signature\":\"%s\",\"userHandle\":\"%s\"}}}",
	         cer_id, cid_b64, cid_b64, cdg_b64, ad_b64, sig_b64, uh_b64);
	http_call(ctx, "POST", "/v2/auth/passkey", "", NULL, fin_body, &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"access_token\"") != NULL, "passkey login issued tokens");
	fg_http_resp_free(&resp);

	// 4. Delete passkey
	http_call(ctx, "DELETE", pk_path, "", access, NULL, &resp);
	CHECK_EQ(resp.status, 200);
	fg_http_resp_free(&resp);

	EVP_PKEY_free(pkey);
	free_test_ctx(ctx);
}
#endif

static void test_economy_skins_slot_stats_leaderboard_and_ws(void) {
	mock_redis rm;
	mock_pg pm;
	memset(&rm, 0, sizeof(rm));
	memset(&pm, 0, sizeof(pm));
	fake_clock clk = { .ms = 100000, .sec = 1765000000 };
	fg_ctx *ctx = make_test_ctx(&rm, &pm, &clk, false);

	fg_http_resp resp;
	http_call(ctx, "POST", "/v2/accounts/anonymous", "", NULL, "{\"display_name\":\"EcoKong\"}", &resp);
	CHECK_EQ(resp.status, 200);
	const char *acct_raw = NULL, *tok_raw = NULL;
	size_t acct_len = 0, tok_len = 0;
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "account", &acct_raw, &acct_len), 0);
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "tokens", &tok_raw, &tok_len), 0);
	char acct_id[64] = "", access[512] = "";
	CHECK_EQ(fg_json_get_string(acct_raw, acct_len, "id", acct_id, sizeof(acct_id)), 0);
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "access_token", access, sizeof(access)), 0);
	fg_http_resp_free(&resp);

	// Seed diamonds=100, candy=5 on gorilla 0, gold_x2 in inventory
	mock_acct *a = find_acct(&pm, acct_id);
	CHECK(a != NULL, "acct present");
	a->diamond_base = 100.0;
	a->cleared_level = 20;
	a->player_rank = 2;
	grant_skin(&pm, acct_id, "gorilla", 0, 2, 4);
	pm.inv[0].in_use = true;
	snprintf(pm.inv[0].account_id, sizeof(pm.inv[0].account_id), "%.36s", acct_id);
	snprintf(pm.inv[0].instance_id, sizeof(pm.inv[0].instance_id), "card-gold-x2");
	snprintf(pm.inv[0].item_id, sizeof(pm.inv[0].item_id), "gold_x2");
	pm.inv[0].remaining_uses = 1;

	// 1. /v2/skins returns {"skins": ...} with dynamic gatcha_cost
	http_call(ctx, "GET", "/v2/skins", "", access, NULL, &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"skins\":{") != NULL, "skins wrapper");
	// 3 gorillas owned (0, 6 from level 20, 42) -> 1.3^3 = 2.197
	CHECK(strstr((const char *)resp.body, "2.197") != NULL, "dynamic gatcha_cost 1.3^3");
	fg_http_resp_free(&resp);

	// 2. /v2/skins/select + /v2/skins/claim + /v2/skins/upgrade
	http_call(ctx, "POST", "/v2/skins/select", "", access, "{\"kind\":\"gorilla\",\"item_id\":6}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"selected_skin_id\":6") != NULL, "selected skin 6");
	fg_http_resp_free(&resp);

	http_call(ctx, "POST", "/v2/skins/select", "", access, "{\"kind\":\"gorilla\",\"item_id\":99}", &resp);
	CHECK_EQ(resp.status, 409);
	CHECK(strstr((const char *)resp.body, "skin_not_owned") != NULL, "unowned rejected");
	fg_http_resp_free(&resp);

	http_call(ctx, "POST", "/v2/skins/claim", "", access,
	          "{\"kind\":\"gorilla\",\"item_id\":1,\"source\":\"rewarded_ad\",\"value\":0}", &resp);
	CHECK_EQ(resp.status, 200);
	fg_http_resp_free(&resp);

	http_call(ctx, "POST", "/v2/skins/upgrade", "", access,
	          "{\"item_id\":0,\"idempotency_key\":\"upg-key-0001\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"old_level\":2") != NULL, "upgrade ok");
	fg_http_resp_free(&resp);

	// Replay same upgrade key
	http_call(ctx, "POST", "/v2/skins/upgrade", "", access,
	          "{\"item_id\":0,\"idempotency_key\":\"upg-key-0001\"}", &resp);
	CHECK_EQ(resp.status, 200);
	fg_http_resp_free(&resp);

	// Insufficient candy on second upgrade
	http_call(ctx, "POST", "/v2/skins/upgrade", "", access,
	          "{\"item_id\":0,\"idempotency_key\":\"upg-key-0002\"}", &resp);
	CHECK_EQ(resp.status, 409);
	CHECK(strstr((const char *)resp.body, "insufficient_candy") != NULL, "insufficient candy");
	fg_http_resp_free(&resp);

	// 3. /v2/gatcha/draw + idempotency
	http_call(ctx, "POST", "/v2/gatcha/draw", "", access,
	          "{\"count\":2,\"idempotency_key\":\"draw-key-0001\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"results\":[") != NULL, "gatcha results");
	fg_http_resp_free(&resp);

	http_call(ctx, "POST", "/v2/gatcha/draw", "", access,
	          "{\"count\":3,\"idempotency_key\":\"draw-key-0001\"}", &resp);
	CHECK_EQ(resp.status, 409);
	CHECK(strstr((const char *)resp.body, "idempotency_conflict") != NULL, "gatcha conflict");
	fg_http_resp_free(&resp);

	// 4. /v2/wallet/consume, /v2/wallet/banana-value, /v2/runs/bananas, /v2/inventory/consume
	http_call(ctx, "POST", "/v2/wallet/consume", "", access,
	          "{\"currency\":\"gold\",\"base\":11,\"k_power\":0,\"idempotency_key\":\"wal-deb-0001\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(fabs(a->gold_base - 90.0) < 1e-6, "gold 101 - 11 = 90");
	fg_http_resp_free(&resp);

	http_call(ctx, "POST", "/v2/inventory/consume", "", access,
	          "{\"instance_id\":\"card-gold-x2\",\"idempotency_key\":\"inv-cons-0001\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(fabs(a->gold_base - 180.0) < 1e-6, "gold doubled to 180");
	fg_http_resp_free(&resp);

	http_call(ctx, "POST", "/v2/wallet/banana-value", "", access,
	          "{\"value\":{\"base\":2,\"k_power\":0},\"idempotency_key\":\"ban-val-0001\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(fabs(a->banana_base - 3.0) < 1e-6, "banana value 1 + 2 = 3");
	fg_http_resp_free(&resp);

	http_call(ctx, "POST", "/v2/runs/bananas", "", access,
	          "{\"bananas\":10,\"idempotency_key\":\"run-ban-0001\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(fabs(a->gold_base - 210.0) < 1e-6, "gold 180 + 30 = 210");
	fg_http_resp_free(&resp);

	// 5. /v2/slot/spin & /v2/slot/chest
	http_call(ctx, "POST", "/v2/slot/spin", "", access,
	          "{\"grade\":0,\"idempotency_key\":\"slot-spin-0001\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"reels\":[") != NULL, "slot spin reels");
	fg_http_resp_free(&resp);

	http_call(ctx, "POST", "/v2/slot/chest", "", access,
	          "{\"rarity\":1,\"idempotency_key\":\"slot-chest-0001\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"rarity\":1") != NULL, "slot chest rarity");
	fg_http_resp_free(&resp);

	// 6. /v2/socket/stats/endless (5 advances grant chest_0) & /v2/socket/stats/slot
	for (int i = 1; i <= 5; i++) {
		char b[128];
		snprintf(b, sizeof(b), "{\"score\":%d,\"idempotency_key\":\"endless-k-%04d\"}", i * 100, i);
		http_call(ctx, "POST", "/v2/socket/stats/endless", "", access, b, &resp);
		CHECK_EQ(resp.status, 200);
		if (i == 5) {
			CHECK(strstr((const char *)resp.body, "\"item_id\":\"chest_0\"") != NULL, "5th advances grants chest");
		}
		fg_http_resp_free(&resp);
	}
	http_call(ctx, "POST", "/v2/socket/stats/slot", "", access,
	          "{\"level\":7,\"idempotency_key\":\"slot-stat-0001\"}", &resp);
	CHECK_EQ(resp.status, 200);
	CHECK_EQ(a->slot_machine_level, 7);
	fg_http_resp_free(&resp);

	// 7. /v2/leaderboard & /v2/leaderboard/me
	http_call(ctx, "GET", "/v2/leaderboard", "mode=endless&class=2&limit=10&offset=0", NULL, NULL, &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"score\":500") != NULL, "endless board has 500");
	CHECK(strstr((const char *)resp.body, "\"position\":1") != NULL, "1-based position");
	fg_http_resp_free(&resp);

	http_call(ctx, "GET", "/v2/leaderboard", "mode=level&class=2", NULL, NULL, &resp);
	CHECK_EQ(resp.status, 400);
	CHECK(strstr((const char *)resp.body, "invalid_board") != NULL, "class invalid on level mode");
	fg_http_resp_free(&resp);

	http_call(ctx, "GET", "/v2/leaderboard/me", "mode=slot", access, NULL, &resp);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"score\":7") != NULL, "my slot rank");
	fg_http_resp_free(&resp);

	free_test_ctx(ctx);
}

typedef struct ws_cap {
	uint8_t buf[65536];
	size_t len;
	int count;
} ws_cap;

static int cap_send(fg_ws_conn *c, enum fg_ws_opcode op, const uint8_t *data, size_t len) {
	(void)op;
	ws_cap *cap = (ws_cap *)c->transport_ud;
	cap->count++;
	size_t n = len < sizeof(cap->buf) - 1 ? len : sizeof(cap->buf) - 1;
	if (n > 0 && data) memcpy(cap->buf, data, n);
	cap->buf[n] = '\0';
	cap->len = n;
	return 0;
}

static void cap_close(fg_ws_conn *c, uint16_t code, const char *reason) {
	(void)c; (void)code; (void)reason;
}

static void ws_send_v2(fg_ctx *ctx, fg_ws_conn *conn, ws_cap *cap, uint32_t seq, const char *json_cmd) {
	uint8_t frame[4096];
	size_t flen = 0;
	CHECK_EQ(fg_ws_encode_binary_frame(FG_WS_BIN_COMMAND, seq, (const uint8_t *)json_cmd,
	                                   strlen(json_cmd), frame, sizeof(frame), &flen), 0);
	fg_ws_frame f = { .opcode = FG_WS_BINARY, .data = frame, .len = flen };
	int prev = cap->count;
	CHECK_EQ(fg_on_ws(ctx, conn, &f), 1);
	CHECK_EQ(cap->count, prev + 1);
}

static void test_ws_full_route_dispatch(void) {
	mock_redis rm;
	mock_pg pm;
	memset(&rm, 0, sizeof(rm));
	memset(&pm, 0, sizeof(pm));
	fake_clock clk = { .ms = 100000, .sec = 1765000000 };
	fg_ctx *ctx = make_test_ctx(&rm, &pm, &clk, false);

	fg_http_resp resp;
	http_call(ctx, "POST", "/v2/accounts/anonymous", "", NULL, "{\"display_name\":\"WSKong\"}", &resp);
	CHECK_EQ(resp.status, 200);
	const char *acct_raw = NULL, *tok_raw = NULL;
	size_t acct_len = 0, tok_len = 0;
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "account", &acct_raw, &acct_len), 0);
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "tokens", &tok_raw, &tok_len), 0);
	char acct_id[64] = "", access[512] = "", sess_id[64] = "";
	CHECK_EQ(fg_json_get_string(acct_raw, acct_len, "id", acct_id, sizeof(acct_id)), 0);
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "access_token", access, sizeof(access)), 0);
	CHECK_EQ(fg_json_get_string(tok_raw, tok_len, "session_id", sess_id, sizeof(sess_id)), 0);
	fg_http_resp_free(&resp);

	mock_acct *a = find_acct(&pm, acct_id);
	a->endless_best = 777;
	a->player_rank = 3;

	ws_cap cap;
	memset(&cap, 0, sizeof(cap));
	fg_ws_conn conn = {
		.conn_id = 7,
		.path = "/fg/socket",
		.query = "",
		.client_ip = "203.0.113.55",
		.bearer_token = access,
		.send = cap_send,
		.close = cap_close,
		.transport_ud = &cap,
	};
	fg_ws_frame f_open = { .opcode = FG_WS_OPEN };
	CHECK_EQ(fg_on_ws(ctx, &conn, &f_open), 1);

	ws_send_v2(ctx, &conn, &cap, 1, "{\"op\":\"stats.slot\",\"body\":{\"level\":5,\"idempotency_key\":\"ws-slot-0001\"}}");
	uint32_t rseq = 0;
	uint8_t rkind = 0;
	const uint8_t *rpl = NULL;
	size_t rplen = 0;
	CHECK_EQ(fg_ws_decode_binary_frame(cap.buf, cap.len, &rseq, &rkind, &rpl, &rplen), 0);
	CHECK(strstr((const char *)rpl, "\"ok\":true") != NULL, "ws stats.slot ok");

	ws_send_v2(ctx, &conn, &cap, 2, "{\"op\":\"leaderboard.get\",\"body\":{\"mode\":\"endless\",\"class\":3,\"limit\":5,\"offset\":0}}");
	CHECK_EQ(fg_ws_decode_binary_frame(cap.buf, cap.len, &rseq, &rkind, &rpl, &rplen), 0);
	CHECK(strstr((const char *)rpl, "\"score\":777") != NULL, "ws leaderboard.get honored query json");

	ws_send_v2(ctx, &conn, &cap, 3, "{\"op\":\"wallet.banana_value\",\"body\":{\"value\":{\"base\":1.5,\"k_power\":0},\"idempotency_key\":\"ws-bval-0001\"}}");
	CHECK_EQ(fg_ws_decode_binary_frame(cap.buf, cap.len, &rseq, &rkind, &rpl, &rplen), 0);
	CHECK(strstr((const char *)rpl, "\"ok\":true") != NULL, "ws wallet.banana_value ok");

	ws_send_v2(ctx, &conn, &cap, 4, "{\"op\":\"slot.chest\",\"body\":{\"rarity\":0,\"idempotency_key\":\"ws-chst-0001\"}}");
	CHECK_EQ(fg_ws_decode_binary_frame(cap.buf, cap.len, &rseq, &rkind, &rpl, &rplen), 0);
	CHECK(strstr((const char *)rpl, "\"ok\":true") != NULL, "ws slot.chest ok");

	char rev_cmd[256];
	snprintf(rev_cmd, sizeof(rev_cmd),
	         "{\"op\":\"account.session.revoke\",\"body\":{\"session_id\":\"%s\"}}", sess_id);
	ws_send_v2(ctx, &conn, &cap, 5, rev_cmd);
	CHECK_EQ(fg_ws_decode_binary_frame(cap.buf, cap.len, &rseq, &rkind, &rpl, &rplen), 0);
	CHECK(strstr((const char *)rpl, "\"signed_out\":1") != NULL, "ws dynamic account.session.revoke ok");

	fg_ws_frame f_close = { .opcode = FG_WS_CLOSE };
	CHECK_EQ(fg_on_ws(ctx, &conn, &f_close), 1);
	free_test_ctx(ctx);
}

int main(void) {
	RUN_CASE(test_argon2id_and_validation);
	RUN_CASE(test_infinicoin_and_gatcha_cost);
	RUN_CASE(test_accounts_auth_lifecycle);
#if defined(FG_HAVE_OPENSSL) && FG_HAVE_OPENSSL
	RUN_CASE(test_passkeys_p256_ceremonies);
#endif
	RUN_CASE(test_economy_skins_slot_stats_leaderboard_and_ws);
	RUN_CASE(test_ws_full_route_dispatch);
	CHECK(g_checks > 0, "no checks ran");
	printf("All parity checks passed (%d assertions)\n", g_checks);
	return 0;
}
