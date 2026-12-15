/*
 * tests/c/test_auth_loot_rate.c - Unit tests for access/refresh tokens, fail-closed loot
 * tables, and per-IP rate limiting + IP bans.
 */
#include "internal.h"
#include "test.h"

#include <stdio.h>

typedef struct mem_redis {
	char key[128];
	char val[128];
	int has_val;
} mem_redis;

static int mr_get(void *impl, const char *key, char **val_out, size_t *len_out) {
	mem_redis *m = (mem_redis *)impl;
	if (m->has_val && strcmp(m->key, key) == 0) {
		*val_out = strdup(m->val);
		if (len_out) *len_out = strlen(*val_out);
		return 1;
	}
	*val_out = NULL;
	if (len_out) *len_out = 0;
	return 0;
}

static int mr_set(void *impl, const char *key, const void *val, size_t len, uint64_t ttl_ms) {
	mem_redis *m = (mem_redis *)impl;
	(void)ttl_ms;
	snprintf(m->key, sizeof(m->key), "%s", key);
	size_t n = len < sizeof(m->val) - 1 ? len : sizeof(m->val) - 1;
	memcpy(m->val, val, n);
	m->val[n] = '\0';
	m->has_val = 1;
	return 0;
}

static const fg_redis_ops MR_OPS = {
	.get = mr_get,
	.set = mr_set,
};

static void test_tokens_and_revocation(void) {
	fg_token_mgr tm;
	const char *hex = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
	CHECK_EQ(fg_token_mgr_init(&tm, hex, 900, 86400), 0);

	fg_principal in = { .account_id = "acct-1", .session_id = "sess-1", .is_anonymous = true };
	char tok[512];
	int64_t exp = 0;
	CHECK_EQ(fg_token_mint_access(&tm, &in, 1000, tok, sizeof(tok), &exp), 0);
	CHECK_EQ(exp, 1900);

	mem_redis mr;
	memset(&mr, 0, sizeof(mr));
	fg_redis_client *rc = fg_redis_client_wrap(&mr, &MR_OPS, 0);

	fg_principal out;
	CHECK_EQ(fg_token_verify_access(&tm, tok, 1500, rc, &out), 0);
	CHECK_STR(out.account_id, "acct-1");
	CHECK_STR(out.session_id, "sess-1");

	// Expired
	CHECK_EQ(fg_token_verify_access(&tm, tok, 1900, rc, &out), -2);

	// Revoked in Redis
	CHECK_EQ(fg_session_revoke(rc, "sess-1", 900), 0);
	CHECK_EQ(fg_token_verify_access(&tm, tok, 1500, rc, &out), -3);

	fg_redis_client_free(rc);
}

static void test_loot_config_and_draw(void) {
	char path[512];
	snprintf(path, sizeof(path), "%s/config/loot-replacement-v1.json", FG_SOURCE_DIR);
	fg_loot_config lc;
	CHECK_EQ(fg_loot_load_file(path, &lc), 0);
	CHECK(lc.loaded, "loot loaded");
	CHECK_STR(lc.revision, "replacement-2026-09-08-v1");

	const fg_loot_table *tbl = fg_loot_find_table(&lc, "chest_0");
	CHECK(tbl != NULL, "chest_0 table");
	CHECK_EQ(tbl->total_weight, 100);
	const fg_loot_reward *r1 = fg_loot_draw(tbl, 10);
	const fg_loot_reward *r2 = fg_loot_draw(tbl, 85);
	CHECK_STR(r1->item_id, "gold_x2");
	CHECK_STR(r2->item_id, "diamond_x2");
}

static void test_rate_limit_and_bans(void) {
	fg_rate_limiter rl;
	CHECK_EQ(fg_rate_limiter_init(&rl, 2, 16), 0);
	fg_rate_limiter_reconfigure(&rl, 2, 16, "198.51.100.9, 203.0.113.7");

	CHECK_EQ(fg_rate_limiter_is_banned(&rl, "198.51.100.9"), 1);
	CHECK_EQ(fg_rate_limiter_is_banned(&rl, "203.0.113.7"), 1);
	CHECK_EQ(fg_rate_limiter_is_banned(&rl, "192.0.2.1"), 0);

	CHECK_EQ(fg_rate_limiter_allow(&rl, "192.0.2.1", 1000), 1);
	CHECK_EQ(fg_rate_limiter_allow(&rl, "192.0.2.1", 1001), 1);
	CHECK_EQ(fg_rate_limiter_allow(&rl, "192.0.2.1", 1002), 0);
	// Next minute resets
	CHECK_EQ(fg_rate_limiter_allow(&rl, "192.0.2.1", 62000), 1);

	fg_rate_limiter_free(&rl);
}

int main(void) {
	RUN_CASE(test_tokens_and_revocation);
	RUN_CASE(test_loot_config_and_draw);
	RUN_CASE(test_rate_limit_and_bans);
	CHECK(g_checks > 0, "no checks ran");
	return 0;
}
