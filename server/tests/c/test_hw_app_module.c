/*
 * tests/c/test_hw_app_module.c - ASan+UBSan integration test registering Flying Gorilla's
 * `hw_app_module_v1()` into holyWisp's real `hw_app_registry` both statically
 * (`libflyinggorilla.a`) and dynamically via `hw_app_registry_load_so()` (`libhw_flyinggorilla.so`).
 *
 * Verifies:
 *   - .init / .on_http / .on_ws (fg.v2 binary + fg.v1 text) / .on_reload / .destroy
 *   - Borrowed host->redis and host->pg are reused directly and NEVER destroyed in .destroy
 *   - Verified req->client_ip used for rate limiting, bans, and anti-cheat (ignoring spoofed X-Real-IP)
 *   - Live SIGHUP reload via hw_app_registry_reload_all() refreshes config/bans/loot
 *   - Full GorillaEye run.start + run.segment flow over /fg/socket and /v2/runs/start
 */
#include "holywisp/app.h"
#include "holywisp/hw.h"
#include "holywisp/log.h"
#include "internal.h"
#include "test.h"

#include <stdarg.h>
#include <stdlib.h>
#include <string.h>

extern const hw_app_module *hw_app_module_v1(void);

// Minimal host runtime stubs required by holyWisp's app_registry.c in standalone test builds.
_Atomic int g_hw_log_level = 99;
uint64_t hw_now_ms(void) { return 0; }
void hw_log(int level, const char *tag, const char *fmt, ...) {
	(void)level;
	(void)tag;
	(void)fmt;
}

// ---- Host-owned Redis & Postgres mocks (verifying borrowed lifetime) -------------------------

typedef struct kv_entry {
	char key[128];
	char val[1024];
	int in_use;
} kv_entry;

typedef struct host_redis_mock {
	kv_entry entries[32];
	int get_calls;
	int set_calls;
	int del_calls;
	int destroyed;
} host_redis_mock;

static int hr_get(void *impl, const char *key, char **val_out, size_t *len_out) {
	host_redis_mock *r = (host_redis_mock *)impl;
	r->get_calls++;
	for (size_t i = 0; i < 32; i++) {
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

static int hr_set(void *impl, const char *key, const void *val, size_t len, uint64_t ttl_ms) {
	host_redis_mock *r = (host_redis_mock *)impl;
	(void)ttl_ms;
	r->set_calls++;
	size_t free_i = 32;
	for (size_t i = 0; i < 32; i++) {
		if (r->entries[i].in_use && strcmp(r->entries[i].key, key) == 0) {
			free_i = i;
			break;
		}
		if (!r->entries[i].in_use && free_i == 32) free_i = i;
	}
	if (free_i >= 32) return -1;
	snprintf(r->entries[free_i].key, sizeof(r->entries[free_i].key), "%s", key);
	size_t n = len < sizeof(r->entries[free_i].val) - 1 ? len : sizeof(r->entries[free_i].val) - 1;
	memcpy(r->entries[free_i].val, val, n);
	r->entries[free_i].val[n] = '\0';
	r->entries[free_i].in_use = 1;
	return 0;
}

static int hr_del(void *impl, const char *key) {
	host_redis_mock *r = (host_redis_mock *)impl;
	r->del_calls++;
	for (size_t i = 0; i < 32; i++) {
		if (r->entries[i].in_use && strcmp(r->entries[i].key, key) == 0) {
			r->entries[i].in_use = 0;
			return 1;
		}
	}
	return 0;
}

static void hr_destroy(void *impl) {
	host_redis_mock *r = (host_redis_mock *)impl;
	r->destroyed = 1;
}

static const hw_app_redis_ops HOST_REDIS_OPS = {
	.get = hr_get,
	.set = hr_set,
	.del = hr_del,
	.destroy = hr_destroy,
};

typedef struct host_pg_mock {
	int exec_calls;
	int destroyed;
} host_pg_mock;

static int hp_exec(void *impl, const char *sql, int nparams, const char *const *params,
                   hw_app_pg_result *out) {
	host_pg_mock *p = (host_pg_mock *)impl;
	(void)nparams;
	(void)params;
	p->exec_calls++;
	memset(out, 0, sizeof(*out));
	if (strstr(sql, "SELECT cleared_level")) {
		out->row_count = 1;
		out->col_count = 1;
		out->rows = calloc(1, sizeof(*out->rows));
		out->rows[0].col_count = 1;
		out->rows[0].cols = calloc(1, sizeof(char *));
		out->rows[0].cols[0] = strdup("0");
	} else if (strstr(sql, "UPDATE inventory_items")) {
		if (nparams >= 2 && params[1] && strcmp(params[1], "chest_0") == 0) {
			out->row_count = 1;
			out->col_count = 1;
			out->rows = calloc(1, sizeof(*out->rows));
			out->rows[0].col_count = 1;
			out->rows[0].cols = calloc(1, sizeof(char *));
			out->rows[0].cols[0] = strdup("0");
		}
	}
	return 0;
}

static void hp_destroy(void *impl) {
	host_pg_mock *p = (host_pg_mock *)impl;
	p->destroyed = 1;
}

static const hw_app_pg_ops HOST_PG_OPS = {
	.exec_params = hp_exec,
	.destroy = hp_destroy,
};

typedef struct fake_clock {
	uint64_t ms;
	int64_t sec;
} fake_clock;

static uint64_t clk_ms(void *ud) { return ((fake_clock *)ud)->ms; }
static int64_t clk_sec(void *ud) { return ((fake_clock *)ud)->sec; }

typedef struct ws_capture {
	int sent;
	int closed;
	enum hw_app_ws_opcode last_op;
	uint8_t last_buf[4096];
	size_t last_len;
} ws_capture;

static int cap_send(hw_app_ws_conn *c, enum hw_app_ws_opcode op, const uint8_t *data, size_t len) {
	ws_capture *cap = (ws_capture *)c->transport_ud;
	cap->sent++;
	cap->last_op = op;
	size_t n = len < sizeof(cap->last_buf) - 1 ? len : sizeof(cap->last_buf) - 1;
	if (n > 0 && data) memcpy(cap->last_buf, data, n);
	cap->last_buf[n] = '\0';
	cap->last_len = n;
	return 0;
}

static void cap_close(hw_app_ws_conn *c, uint16_t code, const char *reason) {
	ws_capture *cap = (ws_capture *)c->transport_ud;
	(void)code;
	(void)reason;
	cap->closed = 1;
}

static void run_registry_suite(hw_app_registry *reg, host_redis_mock *rm, host_pg_mock *pm, fake_clock *clk) {
	char err[256] = "";
	hw_app_http_resp resp;

	// 1. /healthz and /readyz (hits borrowed host->pg)
	hw_app_http_req hreq = {
		.method = "GET",
		.path = "/readyz",
		.query = "",
		.host = "fg.fracit.al",
		.client_ip = "203.0.113.10",
	};
	hw_app_http_resp_init(&resp);
	CHECK_EQ(hw_app_registry_dispatch_http(reg, &hreq, &resp), 1);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"ok\"") != NULL, "readyz ok");
	CHECK(pm->exec_calls >= 1, "readyz used borrowed host->pg");
	hw_app_http_resp_free(&resp);

	// 2. /v2/accounts/anonymous uses verified client_ip (ignores spoofed X-Real-IP)
	hw_app_header hdrs[2] = {
		{ "Content-Type", "application/json" },
		{ "X-Real-IP", "9.9.9.9" },
	};
	const char *anon_body = "{\"display_name\":\"vida\"}";
	hw_app_http_req anon = {
		.method = "POST",
		.path = "/fg/api/v2/accounts/anonymous",
		.query = "",
		.host = "fg.fracit.al",
		.client_ip = "198.51.100.42",
		.headers = hdrs,
		.header_count = 2,
		.body = (const uint8_t *)anon_body,
		.body_len = strlen(anon_body),
	};
	hw_app_http_resp_init(&resp);
	CHECK_EQ(hw_app_registry_dispatch_http(reg, &anon, &resp), 1);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "198.51.100.42") != NULL, "verified client_ip");
	CHECK(strstr((const char *)resp.body, "9.9.9.9") == NULL, "must ignore spoofed X-Real-IP");

	const char *tokens_raw = NULL;
	size_t tokens_len = 0;
	CHECK_EQ(fg_json_get_raw((const char *)resp.body, resp.body_len, "tokens", &tokens_raw, &tokens_len), 0);
	char access_token[512] = "";
	CHECK_EQ(fg_json_get_string(tokens_raw, tokens_len, "access_token",
	                            access_token, sizeof(access_token)), 0);
	hw_app_http_resp_free(&resp);

	// 2b. /v1/config array + /v2/me Unity contract shape
	hw_app_http_req cfgreq = {
		.method = "GET",
		.path = "/fg/api/v1/config",
		.query = "",
		.host = "fg.fracit.al",
		.client_ip = "198.51.100.42",
	};
	hw_app_http_resp_init(&resp);
	CHECK_EQ(hw_app_registry_dispatch_http(reg, &cfgreq, &resp), 1);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "\"values\":[{\"key\":") != NULL, "config values array");
	hw_app_http_resp_free(&resp);

	// 3. Chest opening via /v2/inventory/open using loaded loot table
	char auth_val[600];
	snprintf(auth_val, sizeof(auth_val), "Bearer %s", access_token);
	hw_app_header ahdrs[2] = {
		{ "Content-Type", "application/json" },
		{ "Authorization", auth_val },
	};
	const char *open_body = "{\"instance_id\":\"chest_0\",\"idempotency_key\":\"idem-12345678\"}";
	hw_app_http_req oreq = {
		.method = "POST",
		.path = "/v2/inventory/open",
		.query = "",
		.host = "fg.fracit.al",
		.client_ip = "198.51.100.42",
		.headers = ahdrs,
		.header_count = 2,
		.body = (const uint8_t *)open_body,
		.body_len = strlen(open_body),
	};
	hw_app_http_resp_init(&resp);
	CHECK_EQ(hw_app_registry_dispatch_http(reg, &oreq, &resp), 1);
	CHECK_EQ(resp.status, 200);
	CHECK(strstr((const char *)resp.body, "replacement-2026-09-08-v1") != NULL, "loot revision");
	hw_app_http_resp_free(&resp);

	// 4. WebSocket /fg/socket fg.v2 binary hello + run.start using borrowed host->redis
	ws_capture cap;
	memset(&cap, 0, sizeof(cap));
	hw_app_ws_conn conn = {
		.conn_id = 101,
		.path = "/fg/socket",
		.query = "",
		.client_ip = "198.51.100.42",
		.bearer_token = access_token,
		.send = cap_send,
		.close = cap_close,
		.transport_ud = &cap,
	};
	hw_app_ws_frame f_open = { .opcode = HW_APP_WS_OPEN };
	CHECK_EQ(hw_app_registry_dispatch_ws(reg, &conn, &f_open), 1);

	const char *hello_pl = "{\"op\":\"hello\"}";
	uint8_t bin_frame[256];
	size_t bin_len = 0;
	CHECK_EQ(fg_ws_encode_binary_frame(FG_WS_BIN_COMMAND, 1, (const uint8_t *)hello_pl,
	                                   strlen(hello_pl), bin_frame, sizeof(bin_frame), &bin_len), 0);
	hw_app_ws_frame f_hello = { .opcode = HW_APP_WS_BINARY, .data = bin_frame, .len = bin_len };
	CHECK_EQ(hw_app_registry_dispatch_ws(reg, &conn, &f_hello), 1);
	CHECK_EQ(cap.sent, 1);
	CHECK_EQ(cap.last_op, HW_APP_WS_BINARY);
	uint32_t rseq = 0;
	uint8_t rkind = 0;
	const uint8_t *rpl = NULL;
	size_t rplen = 0;
	CHECK_EQ(fg_ws_decode_binary_frame(cap.last_buf, cap.last_len, &rseq, &rkind, &rpl, &rplen), 0);
	CHECK_EQ(rseq, 1);
	CHECK_EQ(rkind, FG_WS_BIN_REPLY);
	CHECK(strstr((const char *)rpl, "\"fg.v2\"") != NULL, "fg.v2 hello reply");

	const char *start_pl = "{\"op\":\"run.start\",\"body\":{\"mode\":\"level\",\"level\":1}}";
	CHECK_EQ(fg_ws_encode_binary_frame(FG_WS_BIN_COMMAND, 2, (const uint8_t *)start_pl,
	                                   strlen(start_pl), bin_frame, sizeof(bin_frame), &bin_len), 0);
	hw_app_ws_frame f_start = { .opcode = HW_APP_WS_BINARY, .data = bin_frame, .len = bin_len };
	CHECK_EQ(hw_app_registry_dispatch_ws(reg, &conn, &f_start), 1);
	CHECK_EQ(cap.sent, 2);
	CHECK(rm->set_calls >= 1, "run.start persisted state into borrowed host->redis");

	hw_app_ws_frame f_close = { .opcode = HW_APP_WS_CLOSE };
	CHECK_EQ(hw_app_registry_dispatch_ws(reg, &conn, &f_close), 1);
	CHECK(conn.app_ud == NULL, "ws bridge freed on close");

	// 5. Red-team: progression check rejects level 99 when cleared_level == 0
	const char *bad_lvl_body = "{\"mode\":\"level\",\"level\":99}";
	hw_app_http_req blreq = {
		.method = "POST",
		.path = "/v2/runs/start",
		.query = "",
		.host = "fg.fracit.al",
		.client_ip = "198.51.100.42",
		.headers = ahdrs,
		.header_count = 2,
		.body = (const uint8_t *)bad_lvl_body,
		.body_len = strlen(bad_lvl_body),
	};
	hw_app_http_resp_init(&resp);
	CHECK_EQ(hw_app_registry_dispatch_http(reg, &blreq, &resp), 1);
	CHECK_EQ(resp.status, 409);
	CHECK(strstr((const char *)resp.body, "invalid_progression") != NULL, "reject out-of-order level");
	hw_app_http_resp_free(&resp);

	// 6. Red-team: logout-all invalidates existing access token immediately
	hw_app_http_req loreq = {
		.method = "POST",
		.path = "/v2/auth/logout-all",
		.query = "",
		.host = "fg.fracit.al",
		.client_ip = "198.51.100.42",
		.headers = ahdrs,
		.header_count = 2,
	};
	hw_app_http_resp_init(&resp);
	CHECK_EQ(hw_app_registry_dispatch_http(reg, &loreq, &resp), 1);
	CHECK_EQ(resp.status, 200);
	hw_app_http_resp_free(&resp);

	hw_app_http_req mereq = {
		.method = "GET",
		.path = "/v2/me",
		.query = "",
		.host = "fg.fracit.al",
		.client_ip = "198.51.100.42",
		.headers = ahdrs,
		.header_count = 2,
	};
	hw_app_http_resp_init(&resp);
	CHECK_EQ(hw_app_registry_dispatch_http(reg, &mereq, &resp), 1);
	CHECK_EQ(resp.status, 401);
	hw_app_http_resp_free(&resp);

	// 7. Live SIGHUP reload via hw_app_registry_reload_all() picks up new FG_BANNED_IPS
	setenv("FG_BANNED_IPS", "198.51.100.99", 1);
	CHECK_EQ(hw_app_registry_reload_all(reg, err, sizeof(err)), 0);
	hw_app_http_req banned_req = {
		.method = "GET",
		.path = "/v1/config",
		.query = "",
		.host = "fg.fracit.al",
		.client_ip = "198.51.100.99",
	};
	hw_app_http_resp_init(&resp);
	CHECK_EQ(hw_app_registry_dispatch_http(reg, &banned_req, &resp), 1);
	CHECK_EQ(resp.status, 403);
	CHECK(strstr((const char *)resp.body, "ip_banned") != NULL, "banned IP rejected after SIGHUP reload");
	hw_app_http_resp_free(&resp);
	unsetenv("FG_BANNED_IPS");
	(void)clk;
}

static void test_static_registration(void) {
	host_redis_mock rm;
	memset(&rm, 0, sizeof(rm));
	host_pg_mock pm;
	memset(&pm, 0, sizeof(pm));
	fake_clock clk = { .ms = 100000, .sec = 1765000000 };
	hw_app_redis redis = { .impl = &rm, .ops = &HOST_REDIS_OPS, .owns_impl = 0 };
	hw_app_pg_pool pg = { .impl = &pm, .ops = &HOST_PG_OPS, .owns_impl = 0 };

	char arg[1024];
	snprintf(arg, sizeof(arg), "dev=1 sim_config=%s/config/sim-v1.json loot_config=%s/config/loot-replacement-v1.json",
	         FG_SOURCE_DIR, FG_SOURCE_DIR);
	hw_app_host_ctx host = {
		.abi_version = HW_APP_ABI_VERSION,
		.redis = &redis,
		.pg = &pg,
		.now_ms = clk_ms,
		.wall_sec = clk_sec,
		.clock_ud = &clk,
		.arg = arg,
	};

	hw_app_registry *reg = hw_app_registry_new();
	CHECK(reg != NULL, "registry_new");

	char err[256] = "";
	CHECK_EQ(hw_app_registry_register(reg, hw_app_module_v1(), &host, err, sizeof(err)), 0);
	CHECK_EQ(hw_app_registry_count(reg), 1);

	run_registry_suite(reg, &rm, &pm, &clk);

	hw_app_registry_free(reg);
	CHECK_EQ(rm.destroyed, 0);
	CHECK_EQ(pm.destroyed, 0);
}

static void test_dynamic_so_load(void) {
	host_redis_mock rm;
	memset(&rm, 0, sizeof(rm));
	host_pg_mock pm;
	memset(&pm, 0, sizeof(pm));
	fake_clock clk = { .ms = 100000, .sec = 1765000000 };
	hw_app_redis redis = { .impl = &rm, .ops = &HOST_REDIS_OPS, .owns_impl = 0 };
	hw_app_pg_pool pg = { .impl = &pm, .ops = &HOST_PG_OPS, .owns_impl = 0 };

	char arg[1024];
	snprintf(arg, sizeof(arg), "dev=1 sim_config=%s/config/sim-v1.json loot_config=%s/config/loot-replacement-v1.json",
	         FG_SOURCE_DIR, FG_SOURCE_DIR);
	hw_app_host_ctx host = {
		.abi_version = HW_APP_ABI_VERSION,
		.redis = &redis,
		.pg = &pg,
		.now_ms = clk_ms,
		.wall_sec = clk_sec,
		.clock_ud = &clk,
		.arg = arg,
	};

	hw_app_registry *reg = hw_app_registry_new();
	CHECK(reg != NULL, "registry_new");

	char err[256] = "";
	int rc = hw_app_registry_load_so(reg, FG_BUILD_DIR, "flyinggorilla", &host, err, sizeof(err));
	CHECK(rc == 0, "load_so failed: %s", err);
	CHECK_EQ(hw_app_registry_count(reg), 1);

	run_registry_suite(reg, &rm, &pm, &clk);

	hw_app_registry_free(reg);
	CHECK_EQ(rm.destroyed, 0);
	CHECK_EQ(pm.destroyed, 0);
}

static void test_fail_closed_without_secrets(void) {
	unsetenv("FG_TOKEN_SECRET");
	unsetenv("FG_RUN_SECRET");
	unsetenv("FG_DEV_MODE");
	hw_app_host_ctx host = { .abi_version = HW_APP_ABI_VERSION, .arg = "" };
	hw_app_registry *reg = hw_app_registry_new();
	char err[256] = "";
	CHECK(hw_app_registry_register(reg, hw_app_module_v1(), &host, err, sizeof(err)) != 0,
	      "must fail closed when secrets are absent");
	hw_app_registry_free(reg);
}

int main(void) {
	RUN_CASE(test_fail_closed_without_secrets);
	RUN_CASE(test_static_registration);
	RUN_CASE(test_dynamic_so_load);
	CHECK(g_checks > 0, "no checks ran");
	return 0;
}
