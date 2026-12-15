/*
 * src/c/fg_api.c - Hardened Flying Gorilla C11 HTTP API router, off-lock SIGHUP reload,
 * GorillaEye run endpoints with segment receipts & immunity persistence, and borrowed
 * holyWisp Redis/Postgres pool integration.
 */
#include "internal.h"

#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <strings.h>
#include <time.h>

// ---- Response helpers ------------------------------------------------------------------------

void fg_http_resp_init(fg_http_resp *resp) {
	if (!resp) return;
	resp->status = 200;
	snprintf(resp->content_type, sizeof(resp->content_type), "application/json; charset=utf-8");
	resp->extra_header_count = 0;
	resp->body = NULL;
	resp->body_len = 0;
	resp->body_cap = 0;
}

void fg_http_resp_free(fg_http_resp *resp) {
	if (!resp) return;
	free(resp->body);
	resp->body = NULL;
	resp->body_len = 0;
	resp->body_cap = 0;
}

static int has_crlf(const char *s) {
	for (const char *p = s; *p; p++) {
		if (*p == '\r' || *p == '\n') return 1;
	}
	return 0;
}

int fg_http_resp_add_header(fg_http_resp *resp, const char *name, const char *value) {
	if (!resp || !name || !value || resp->extra_header_count >= FG_MAX_HEADERS) return -1;
	if (has_crlf(name) || has_crlf(value)) return -1;
	int n = snprintf(resp->extra_headers[resp->extra_header_count],
	                 sizeof(resp->extra_headers[0]), "%s: %s", name, value);
	if (n <= 0 || (size_t)n >= sizeof(resp->extra_headers[0])) return -1;
	resp->extra_header_count++;
	return 0;
}

int fg_http_resp_set_body(fg_http_resp *resp, const void *data, size_t len) {
	if (!resp || (!data && len > 0)) return -1;
	if (len > resp->body_cap) {
		uint8_t *nb = realloc(resp->body, len + 1);
		if (!nb) return -1;
		resp->body = nb;
		resp->body_cap = len;
	}
	if (len > 0) memcpy(resp->body, data, len);
	if (resp->body) resp->body[len] = '\0';
	resp->body_len = len;
	return 0;
}

int fg_http_resp_set_json(fg_http_resp *resp, int status, const char *json) {
	if (!resp || !json) return -1;
	resp->status = status;
	snprintf(resp->content_type, sizeof(resp->content_type), "application/json; charset=utf-8");
	return fg_http_resp_set_body(resp, json, strlen(json));
}

static int write_err(fg_http_resp *resp, int status, const char *code, const char *msg) {
	char esc_code[64], esc_msg[256];
	fg_json_escape(code ? code : "unavailable", esc_code, sizeof(esc_code));
	fg_json_escape(msg ? msg : "error", esc_msg, sizeof(esc_msg));
	char buf[512];
	snprintf(buf, sizeof(buf), "{\"error\":{\"code\":\"%s\",\"message\":\"%s\"}}", esc_code, esc_msg);
	if (status == 401) fg_http_resp_add_header(resp, "WWW-Authenticate", "Bearer");
	return fg_http_resp_set_json(resp, status, buf);
}

// ---- Clock helpers ---------------------------------------------------------------------------

uint64_t fg_now_ms(const fg_ctx *ctx) {
	if (ctx && ctx->env.now_ms) return ctx->env.now_ms(ctx->env.clock_ud);
	struct timespec ts;
	clock_gettime(CLOCK_MONOTONIC, &ts);
	return (uint64_t)ts.tv_sec * 1000u + (uint64_t)(ts.tv_nsec / 1000000L);
}

int64_t fg_wall_sec(const fg_ctx *ctx) {
	if (ctx && ctx->env.wall_sec) return ctx->env.wall_sec(ctx->env.clock_ud);
	return (int64_t)time(NULL);
}

// ---- Configuration (fail-closed secrets unless dev=1 / FG_DEV_MODE=1) ------------------------

static const char DEV_TOKEN_SECRET[] =
	"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
static const char DEV_RUN_SECRET[] =
	"flyinggorilla-dev-run-secret-at-least-32-bytes";

void fg_config_defaults(fg_config *cfg) {
	if (!cfg) return;
	memset(cfg, 0, sizeof(*cfg));
	cfg->rate_per_minute = 120;
	cfg->rate_capacity = 4096;
	cfg->access_ttl_sec = 900;
	cfg->refresh_ttl_sec = 90 * 86400;
	cfg->run_ttl_sec = 3600;
	cfg->expose_product_http = 1;
	cfg->allow_dev_defaults = 0;
	cfg->sim_tolerance = 0.02f;
}

void fg_config_from_env(fg_config *cfg) {
	if (!cfg) return;
	const char *v = getenv("FG_TOKEN_SECRET");
	if (v && *v) snprintf(cfg->token_secret_hex, sizeof(cfg->token_secret_hex), "%s", v);
	v = getenv("FG_RUN_SECRET");
	if (v && *v) snprintf(cfg->run_secret, sizeof(cfg->run_secret), "%s", v);
	v = getenv("FG_SIM_CONFIG");
	if (v && *v) snprintf(cfg->sim_config_path, sizeof(cfg->sim_config_path), "%s", v);
	v = getenv("FG_LOOT_CONFIG");
	if (v && *v) snprintf(cfg->loot_config_path, sizeof(cfg->loot_config_path), "%s", v);
	v = getenv("FG_BANNED_IPS");
	if (v) snprintf(cfg->banned_ips_csv, sizeof(cfg->banned_ips_csv), "%s", v);
	v = getenv("FG_RATE_PER_MINUTE");
	if (v && *v) {
		int n = atoi(v);
		if (n >= 1 && n <= 100000) cfg->rate_per_minute = n;
	}
	v = getenv("FG_RATE_CAPACITY");
	if (v && *v) {
		int n = atoi(v);
		if (n >= 16 && n <= 100000) cfg->rate_capacity = n;
	}
	v = getenv("FG_EXPOSE_HTTP");
	if (v && *v) cfg->expose_product_http = (strcmp(v, "0") != 0);
	v = getenv("FG_DEV_MODE");
	if (v && *v) cfg->allow_dev_defaults = (strcmp(v, "0") != 0);
}

void fg_config_apply_arg(fg_config *cfg, const char *arg) {
	if (!cfg || !arg || !*arg) return;
	const char *p = arg;
	while (*p) {
		while (*p == ' ' || *p == '\t' || *p == ';') p++;
		if (!*p) break;
		const char *end = p;
		while (*end && *end != ' ' && *end != '\t' && *end != ';') end++;
		size_t tok_len = (size_t)(end - p);
		const char *eq = memchr(p, '=', tok_len);
		if (eq) {
			size_t klen = (size_t)(eq - p);
			const char *val = eq + 1;
			size_t vlen = (size_t)(end - val);
			char vbuf[512];
			if (vlen < sizeof(vbuf)) {
				memcpy(vbuf, val, vlen);
				vbuf[vlen] = '\0';
				if (klen == 10 && memcmp(p, "sim_config", 10) == 0) {
					snprintf(cfg->sim_config_path, sizeof(cfg->sim_config_path), "%s", vbuf);
				} else if (klen == 11 && memcmp(p, "loot_config", 11) == 0) {
					snprintf(cfg->loot_config_path, sizeof(cfg->loot_config_path), "%s", vbuf);
				} else if (klen == 12 && memcmp(p, "token_secret", 12) == 0 && vlen < sizeof(cfg->token_secret_hex)) {
					memcpy(cfg->token_secret_hex, val, vlen);
					cfg->token_secret_hex[vlen] = '\0';
				} else if (klen == 10 && memcmp(p, "run_secret", 10) == 0 && vlen < sizeof(cfg->run_secret)) {
					memcpy(cfg->run_secret, val, vlen);
					cfg->run_secret[vlen] = '\0';
				} else if (klen == 10 && memcmp(p, "banned_ips", 10) == 0) {
					snprintf(cfg->banned_ips_csv, sizeof(cfg->banned_ips_csv), "%s", vbuf);
				} else if (klen == 15 && memcmp(p, "rate_per_minute", 15) == 0) {
					int n = atoi(vbuf);
					if (n >= 1) cfg->rate_per_minute = n;
				} else if (klen == 13 && memcmp(p, "rate_capacity", 13) == 0) {
					int n = atoi(vbuf);
					if (n >= 16) cfg->rate_capacity = n;
				} else if (klen == 11 && memcmp(p, "expose_http", 11) == 0) {
					cfg->expose_product_http = (strcmp(vbuf, "0") != 0);
				} else if (klen == 3 && memcmp(p, "dev", 3) == 0) {
					cfg->allow_dev_defaults = (strcmp(vbuf, "0") != 0);
				}
			}
		}
		p = end;
	}
}

// ---- Off-lock config preparation & atomic swap -----------------------------------------------

typedef struct prepared_config {
	fg_config cfg;
	fg_token_mgr tokens;
	fg_sim_config *sim;
	fg_loot_config *loot;
	size_t run_secret_len;
} prepared_config;

static int prepare_config(const fg_config *in_cfg, prepared_config *out, char *err, size_t err_cap) {
	memset(out, 0, sizeof(*out));
	out->cfg = *in_cfg;

	if (!out->cfg.token_secret_hex[0]) {
		if (!out->cfg.allow_dev_defaults) {
			if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: FG_TOKEN_SECRET is required");
			return -1;
		}
		snprintf(out->cfg.token_secret_hex, sizeof(out->cfg.token_secret_hex), "%s", DEV_TOKEN_SECRET);
	}
	if (!out->cfg.run_secret[0]) {
		if (!out->cfg.allow_dev_defaults) {
			if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: FG_RUN_SECRET is required");
			return -1;
		}
		snprintf(out->cfg.run_secret, sizeof(out->cfg.run_secret), "%s", DEV_RUN_SECRET);
	}
	out->run_secret_len = strlen(out->cfg.run_secret);
	if (out->run_secret_len < 32) {
		if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: run_secret must be at least 32 bytes");
		return -1;
	}
	if (fg_token_mgr_init(&out->tokens, out->cfg.token_secret_hex,
	                      out->cfg.access_ttl_sec, out->cfg.refresh_ttl_sec) != 0) {
		if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: invalid token_secret");
		return -1;
	}

	out->sim = calloc(1, sizeof(*out->sim));
	out->loot = calloc(1, sizeof(*out->loot));
	if (!out->sim || !out->loot) {
		free(out->sim);
		free(out->loot);
		if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: out of memory");
		return -1;
	}
	if (out->cfg.sim_config_path[0]) {
		if (fg_sim_config_load_file(out->cfg.sim_config_path, out->sim) != 0) {
			free(out->sim);
			free(out->loot);
			if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: failed to load sim_config");
			return -1;
		}
	} else {
		fg_sim_config_default_minimal(out->sim);
	}
	if (out->cfg.loot_config_path[0]) {
		if (fg_loot_load_file(out->cfg.loot_config_path, out->loot) != 0) {
			free(out->sim);
			free(out->loot);
			if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: failed to load loot_config");
			return -1;
		}
	}
	return 0;
}

static void install_prepared_locked(fg_ctx *ctx, prepared_config *prep) {
	free(ctx->sim);
	free(ctx->loot);
	ctx->cfg = prep->cfg;
	ctx->tokens = prep->tokens;
	ctx->sim = prep->sim;
	ctx->loot = prep->loot;
	ctx->run_secret_len = prep->run_secret_len;
	memcpy(ctx->run_secret, prep->cfg.run_secret, prep->run_secret_len);
}

fg_ctx *fg_new(const fg_config *cfg, const fg_host_env *env, char *err, size_t err_cap) {
	fg_config local_cfg;
	if (cfg) local_cfg = *cfg;
	else fg_config_defaults(&local_cfg);

	prepared_config prep;
	if (prepare_config(&local_cfg, &prep, err, err_cap) != 0) return NULL;

	fg_ctx *ctx = calloc(1, sizeof(*ctx));
	if (!ctx) {
		free(prep.sim);
		free(prep.loot);
		if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: out of memory");
		return NULL;
	}
	if (pthread_rwlock_init(&ctx->cfg_lock, NULL) != 0 ||
	    pthread_mutex_init(&ctx->run_mu, NULL) != 0 ||
	    pthread_mutex_init(&ctx->ws_mu, NULL) != 0 ||
	    fg_rate_limiter_init(&ctx->limiter, prep.cfg.rate_per_minute, prep.cfg.rate_capacity) != 0) {
		free(prep.sim);
		free(prep.loot);
		free(ctx);
		if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: init sync/limiter failed");
		return NULL;
	}
	if (env) ctx->env = *env;
	install_prepared_locked(ctx, &prep);
	fg_rate_limiter_reconfigure(&ctx->limiter, ctx->cfg.rate_per_minute, ctx->cfg.rate_capacity,
	                            ctx->cfg.banned_ips_csv);
	return ctx;
}

void fg_free(fg_ctx *ctx) {
	if (!ctx) return;
	// Never destroy borrowed env.redis or env.pg here.
	free(ctx->sim);
	free(ctx->loot);
	fg_rate_limiter_free(&ctx->limiter);
	pthread_mutex_destroy(&ctx->ws_mu);
	pthread_mutex_destroy(&ctx->run_mu);
	pthread_rwlock_destroy(&ctx->cfg_lock);
	free(ctx);
}

// Not async-signal-safe: must be invoked from holyWisp's deferred SIGHUP event loop handler.
int fg_reload(fg_ctx *ctx, const char *arg_override, char *err, size_t err_cap) {
	if (!ctx) return -1;
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_config next = ctx->cfg;
	pthread_rwlock_unlock(&ctx->cfg_lock);

	fg_config_from_env(&next);
	if (arg_override && *arg_override) fg_config_apply_arg(&next, arg_override);

	// Perform all file I/O and validation BEFORE taking cfg_lock wrlock.
	prepared_config prep;
	if (prepare_config(&next, &prep, err, err_cap) != 0) return -1;

	pthread_rwlock_wrlock(&ctx->cfg_lock);
	install_prepared_locked(ctx, &prep);
	pthread_rwlock_unlock(&ctx->cfg_lock);

	fg_rate_limiter_reconfigure(&ctx->limiter, next.rate_per_minute, next.rate_capacity, next.banned_ips_csv);
	atomic_fetch_add_explicit(&ctx->reloads, 1, memory_order_relaxed);
	return 0;
}

void fg_get_telemetry(fg_ctx *ctx, fg_telemetry *out) {
	if (!ctx || !out) return;
	out->http_requests = atomic_load_explicit(&ctx->http_requests, memory_order_relaxed);
	out->ws_commands = atomic_load_explicit(&ctx->ws_commands, memory_order_relaxed);
	out->rate_limited = atomic_load_explicit(&ctx->rate_limited, memory_order_relaxed);
	out->banned_rejects = atomic_load_explicit(&ctx->banned_rejects, memory_order_relaxed);
	out->runs_started = atomic_load_explicit(&ctx->runs_started, memory_order_relaxed);
	out->segments_accepted = atomic_load_explicit(&ctx->segments_accepted, memory_order_relaxed);
	out->segments_rejected = atomic_load_explicit(&ctx->segments_rejected, memory_order_relaxed);
	out->reloads = atomic_load_explicit(&ctx->reloads, memory_order_relaxed);
}

// ---- Request helpers -------------------------------------------------------------------------

static const char *get_header(const fg_http_req *req, const char *name) {
	if (!req || !req->headers || !name) return NULL;
	for (size_t i = 0; i < req->header_count; i++) {
		if (req->headers[i].name && strcasecmp(req->headers[i].name, name) == 0) {
			return req->headers[i].value;
		}
	}
	return NULL;
}

static int require_bearer(fg_ctx *ctx, const fg_http_req *req, fg_principal *out) {
	const char *auth = get_header(req, "Authorization");
	if (!auth || strncmp(auth, "Bearer ", 7) != 0) return -1;
	// Copy ~96-byte token_mgr under rdlock, then unlock BEFORE blocking Redis I/O.
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_token_mgr tm = ctx->tokens;
	pthread_rwlock_unlock(&ctx->cfg_lock);
	return fg_token_verify_access(&tm, auth + 7, fg_wall_sec(ctx), ctx->env.redis, out);
}

static const char *strip_mount_prefix(const char *path) {
	if (!path) return "";
	if (strncmp(path, "/fg/api/", 8) == 0) return path + 7;
	if (strcmp(path, "/fg/api") == 0) return "/";
	return path;
}

static const char RECONSTRUCTED_CONFIG_JSON[] =
	"[{\"key\":\"GameMachineType\",\"value\":\"1\"},"
	"{\"key\":\"Survey\",\"value\":\"true\"},"
	"{\"key\":\"AdFrequency\",\"value\":\"2.5\"},"
	"{\"key\":\"AdScoreDivide\",\"value\":\"100\"},"
	"{\"key\":\"LevelModeSpeed0\",\"value\":\"25\"},"
	"{\"key\":\"LevelModeSpeed10\",\"value\":\"30\"},"
	"{\"key\":\"LevelModeSpeed20\",\"value\":\"25\"},"
	"{\"key\":\"LevelModeSpeed30\",\"value\":\"30\"},"
	"{\"key\":\"LevelModeSpeed40\",\"value\":\"40\"},"
	"{\"key\":\"LevelModeSpeed50\",\"value\":\"60\"},"
	"{\"key\":\"EndlessModeStartSpeed\",\"value\":\"25\"},"
	"{\"key\":\"EndlessModeStartSpeedUp\",\"value\":\"0.8\"},"
	"{\"key\":\"EndlessModeSpeedUp\",\"value\":\"0.8\"},"
	"{\"key\":\"EndlessModeObstacleInterval\",\"value\":\"14\"},"
	"{\"key\":\"LevelModeObstacleInterval\",\"value\":\"14\"},"
	"{\"key\":\"SlotPayoutMultiplierBase\",\"value\":\"0.95\"}]";

typedef struct fg_player_snapshot {
	char display_name[64];
	char username[64];
	bool is_anonymous;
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
} fg_player_snapshot;

static int fg_device_key_digest_hex(const char *dkey, char hex_out[65]) {
	if (!dkey) return -1;
	size_t len = strlen(dkey);
	if (len != 64) return -1;
	char msg[82] = "fg-api/device/v1:";
	for (size_t i = 0; i < 64; i++) {
		char c = dkey[i];
		if (c >= 'A' && c <= 'F') c = (char)(c - 'A' + 'a');
		if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return -1;
		msg[17 + i] = c;
	}
	msg[81] = '\0';
	uint8_t dig[32];
	fg_sha256((const uint8_t *)msg, 81, dig);
	fg_hex_encode(dig, 32, hex_out);
	return 0;
}

static void fg_random_gorilla_name(char *out, size_t cap) {
	uint8_t rb[4] = {0};
	(void)fg_random_bytes(rb, sizeof(rb));
	uint32_t v = ((uint32_t)rb[0] << 24) | ((uint32_t)rb[1] << 16) | ((uint32_t)rb[2] << 8) | rb[3];
	snprintf(out, cap, "Gorilla%u", 1000u + (v % 9000u));
}

static void fg_load_snapshot(fg_ctx *ctx, const char *acct_id, bool is_anon_hint, fg_player_snapshot *snap) {
	memset(snap, 0, sizeof(*snap));
	snprintf(snap->display_name, sizeof(snap->display_name), "Gorilla");
	snap->is_anonymous = is_anon_hint;
	snap->gold_base = 101.0;

	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) return;

	const char *params[1] = { acct_id };
	fg_pg_result ar;
	memset(&ar, 0, sizeof(ar));
	if (ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
	        "SELECT COALESCE(display_name,'Gorilla'), COALESCE(username::text,''), is_anonymous FROM accounts WHERE id = $1",
	        1, params, &ar) == 0 &&
	    ar.row_count > 0 && ar.rows[0].col_count >= 3) {
		if (ar.rows[0].cols[0] && ar.rows[0].cols[0][0]) {
			snprintf(snap->display_name, sizeof(snap->display_name), "%s", ar.rows[0].cols[0]);
		}
		if (ar.rows[0].cols[1]) snprintf(snap->username, sizeof(snap->username), "%s", ar.rows[0].cols[1]);
		if (ar.rows[0].cols[2]) snap->is_anonymous = (ar.rows[0].cols[2][0] == 't' || ar.rows[0].cols[2][0] == '1');
	}
	fg_pg_result_free(&ar);

	fg_pg_result pr_res;
	memset(&pr_res, 0, sizeof(pr_res));
	if (ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
	        "SELECT cleared_level, endless_best, slot_machine_level, player_rank, chest_progress, "
	        "gold_base, gold_k_power, diamond_base, diamond_k_power, banana_base, banana_k_power, "
	        "selected_skin_id, selected_wing_id FROM progress WHERE account_id = $1",
	        1, params, &pr_res) == 0 &&
	    pr_res.row_count > 0) {
		if (pr_res.rows[0].col_count > 0 && pr_res.rows[0].cols[0]) snap->cleared_level = atoi(pr_res.rows[0].cols[0]);
		if (pr_res.rows[0].col_count >= 13) {
			if (pr_res.rows[0].cols[1]) snap->endless_best = atoi(pr_res.rows[0].cols[1]);
			if (pr_res.rows[0].cols[2]) snap->slot_machine_level = atoi(pr_res.rows[0].cols[2]);
			if (pr_res.rows[0].cols[3]) snap->player_rank = atoi(pr_res.rows[0].cols[3]);
			if (pr_res.rows[0].cols[4]) snap->chest_progress = atoi(pr_res.rows[0].cols[4]);
			if (pr_res.rows[0].cols[5]) snap->gold_base = strtod(pr_res.rows[0].cols[5], NULL);
			if (pr_res.rows[0].cols[6]) snap->gold_k = strtoll(pr_res.rows[0].cols[6], NULL, 10);
			if (pr_res.rows[0].cols[7]) snap->diamond_base = strtod(pr_res.rows[0].cols[7], NULL);
			if (pr_res.rows[0].cols[8]) snap->diamond_k = strtoll(pr_res.rows[0].cols[8], NULL, 10);
			if (pr_res.rows[0].cols[9]) snap->banana_base = strtod(pr_res.rows[0].cols[9], NULL);
			if (pr_res.rows[0].cols[10]) snap->banana_k = strtoll(pr_res.rows[0].cols[10], NULL, 10);
			if (pr_res.rows[0].cols[11]) snap->selected_skin_id = atoi(pr_res.rows[0].cols[11]);
			if (pr_res.rows[0].cols[12]) snap->selected_wing_id = atoi(pr_res.rows[0].cols[12]);
		}
	}
	fg_pg_result_free(&pr_res);
}

static void fg_append_skins_json(fg_ctx *ctx, const char *acct_id, int sel_skin, int sel_wing, char *out,
                                 size_t out_cap) {
	size_t pos = (size_t)snprintf(out, out_cap,
	                              "{\"selected_skin_id\":%d,\"selected_wing_id\":%d,"
	                              "\"gatcha_cost\":{\"base\":100,\"k_power\":0},\"owned\":[",
	                              sel_skin, sel_wing);
	if (pos >= out_cap) return;
	if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params) {
		fg_pg_result sr;
		memset(&sr, 0, sizeof(sr));
		const char *params[1] = { acct_id };
		if (ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
		        "SELECT kind, item_id, level, candy FROM skin_ownership WHERE account_id = $1 ORDER BY kind ASC, item_id ASC",
		        1, params, &sr) == 0) {
			for (size_t i = 0; i < sr.row_count; i++) {
				if (sr.rows[i].col_count < 4) continue;
				char esc_kind[32];
				fg_json_escape(sr.rows[i].cols[0] ? sr.rows[i].cols[0] : "gorilla", esc_kind, sizeof(esc_kind));
				int item_id = sr.rows[i].cols[1] ? atoi(sr.rows[i].cols[1]) : 0;
				int lvl = sr.rows[i].cols[2] ? atoi(sr.rows[i].cols[2]) : 1;
				int candy = sr.rows[i].cols[3] ? atoi(sr.rows[i].cols[3]) : 0;
				size_t avail = out_cap - pos;
				if (avail <= 4) break;
				int w = snprintf(out + pos, avail - 3,
				                 "%s{\"kind\":\"%s\",\"item_id\":%d,\"level\":%d,\"candy\":%d}",
				                 i > 0 ? "," : "", esc_kind, item_id, lvl, candy);
				if (w < 0 || (size_t)w >= avail - 3) {
					out[pos] = '\0';
					break;
				}
				pos += (size_t)w;
			}
		}
		fg_pg_result_free(&sr);
	}
	snprintf(out + pos, out_cap - pos, "]}");
}

static int fg_emit_account_response(fg_http_resp *resp, const char *acct_id, const char *display_name,
                                    const char *username, bool is_anon, const char *created_at,
                                    const char *access_tok, const char *refresh_plain, int expires_in,
                                    const char *sess_id, bool created, const char *cip) {
	char esc_name[128], esc_user[128], esc_cat[64], esc_ip[128];
	fg_json_escape(display_name && *display_name ? display_name : "Gorilla", esc_name, sizeof(esc_name));
	fg_json_escape(username ? username : "", esc_user, sizeof(esc_user));
	fg_json_escape(created_at && *created_at ? created_at : "2026-01-01T00:00:00Z", esc_cat, sizeof(esc_cat));
	fg_json_escape(cip && *cip ? cip : "", esc_ip, sizeof(esc_ip));

	char out[3072];
	int n = snprintf(out, sizeof(out),
	                 "{\"account\":{\"id\":\"%s\",\"display_name\":\"%s\",\"username\":\"%s\","
	                 "\"is_anonymous\":%s,\"created_at\":\"%s\"},"
	                 "\"tokens\":{\"access_token\":\"%s\",\"refresh_token\":\"%s\","
	                 "\"expires_in\":%d,\"session_id\":\"%s\"},"
	                 "\"created\":%s,\"client_ip\":\"%s\"}",
	                 acct_id, esc_name, esc_user, is_anon ? "true" : "false", esc_cat,
	                 access_tok, refresh_plain, expires_in, sess_id,
	                 created ? "true" : "false", esc_ip);
	if (n <= 0 || (size_t)n >= sizeof(out)) {
		return write_err(resp, 500, "unavailable", "Account response overflow");
	}
	return fg_http_resp_set_json(resp, 200, out);
}

// ---- Run endpoints (GorillaEye) --------------------------------------------------------------

static size_t parse_float_array(const char *arr, size_t len, float *out, size_t max_out) {
	size_t cnt = 0, pos = 0;
	while (pos < len && arr[pos] != '[') pos++;
	if (pos >= len) return 0;
	pos++;
	while (pos < len && cnt < max_out) {
		while (pos < len && (arr[pos] == ' ' || arr[pos] == '\t' || arr[pos] == ',' ||
		                     arr[pos] == '\r' || arr[pos] == '\n')) pos++;
		if (pos >= len || arr[pos] == ']') break;
		size_t start = pos;
		while (pos < len && arr[pos] != ',' && arr[pos] != ']' && arr[pos] != ' ' && arr[pos] != '\t') pos++;
		size_t flen = pos - start;
		if (flen > 0 && flen < 32) {
			char tmp[32];
			memcpy(tmp, arr + start, flen);
			tmp[flen] = '\0';
			char *end = NULL;
			double d = strtod(tmp, &end);
			if (end && *end == '\0' && isfinite(d)) out[cnt++] = (float)d;
		}
	}
	return cnt;
}

static int handle_run_start(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	const char *body = req->body ? (const char *)req->body : "";
	char mode[32] = "";
	int64_t level_num = 0;
	if (fg_json_get_string(body, req->body_len, "mode", mode, sizeof(mode)) != 0 ||
	    fg_json_get_int64(body, req->body_len, "level", &level_num) != 0) {
		return write_err(resp, 400, "invalid_json", "mode and level are required");
	}
	if (strcmp(mode, "level") != 0) {
		return write_err(resp, 400, "unsupported_mode", "Only level mode is validated right now");
	}
	if (level_num < 1 || level_num > 1000000) {
		return write_err(resp, 400, "invalid_level", "level must be between 1 and 1000000");
	}

	// Fail-closed progression check: default cleared_level is 0, never level_num - 1.
	int cleared_level = 0;
	if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params) {
		fg_pg_result pg_res;
		memset(&pg_res, 0, sizeof(pg_res));
		const char *params[1] = { pr->account_id };
		int qrc = ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
		        "SELECT cleared_level FROM progress WHERE account_id = $1", 1, params, &pg_res);
		if (qrc != 0) {
			fg_pg_result_free(&pg_res);
			return write_err(resp, 503, "unavailable", "Could not verify player progression");
		}
		if (pg_res.row_count > 0 && pg_res.rows[0].col_count > 0 && pg_res.rows[0].cols[0]) {
			cleared_level = atoi(pg_res.rows[0].cols[0]);
		}
		fg_pg_result_free(&pg_res);
	}
	if ((int)level_num != cleared_level + 1) {
		return write_err(resp, 409, "invalid_progression", "Only the next uncleared level can start a ranked run");
	}

	char run_id[37];
	if (fg_uuid_v4(run_id) != 0) {
		return write_err(resp, 503, "unavailable", "Could not start a run; retry");
	}

	char seed_key[128];
	snprintf(seed_key, sizeof(seed_key), "%s:%d", pr->account_id, (int)level_num);

	pthread_rwlock_rdlock(&ctx->cfg_lock);
	uint64_t seed = fg_rand_seed(ctx->run_secret, ctx->run_secret_len, "level", seed_key);
	fg_sim_level level;
	if (fg_sim_generate_level(ctx->sim, seed, (int)level_num, &level) != 0) {
		pthread_rwlock_unlock(&ctx->cfg_lock);
		return write_err(resp, 500, "level_unavailable", "Level configuration is not usable");
	}
	int tick_rate = ctx->sim->tick_rate;
	int segment_ticks = tick_rate * 5;
	int max_ticks = fg_sim_max_ticks(ctx->sim, &level);
	int max_segments = max_ticks / segment_ticks + 1;
	int run_ttl = ctx->cfg.run_ttl_sec > 0 ? ctx->cfg.run_ttl_sec : 3600;
	fg_sim_state start_st = fg_sim_new_state(ctx->sim, &level);
	char hash_hex[65];
	memcpy(hash_hex, ctx->sim->hash_hex, sizeof(hash_hex));
	pthread_rwlock_unlock(&ctx->cfg_lock);

	int64_t now_sec = fg_wall_sec(ctx);
	uint64_t now_ms = fg_now_ms(ctx);
	int64_t exp_sec = now_sec + (int64_t)run_ttl;

	if (ctx->env.redis && ctx->env.redis->ops && ctx->env.redis->ops->set) {
		char esc_ip[128];
		fg_json_escape(req->client_ip ? req->client_ip : "", esc_ip, sizeof(esc_ip));
		char rkey[128];
		snprintf(rkey, sizeof(rkey), "fg:run:%s:state", run_id);
		char rval[1024];
		int rn = snprintf(rval, sizeof(rval),
		                  "{\"run_id\":\"%s\",\"account_id\":\"%s\",\"mode\":\"level\",\"level\":%d,"
		                  "\"seed\":\"%llu\",\"tick_rate\":%d,\"segment_ticks\":%d,\"max_ticks\":%d,"
		                  "\"max_segments\":%d,\"next_segment\":0,\"tick\":0,\"pos_x\":%.6f,"
		                  "\"pos_z\":%.6f,\"speed\":%.6f,\"score\":0,\"bananas\":0,\"diamonds\":0,"
		                  "\"banana_coef_sum\":0,\"immunities\":0,\"immunity_until_tick\":0,"
		                  "\"invincible\":false,\"alive\":true,\"cleared\":false,"
		                  "\"issued_at_unix\":%lld,\"issued_at_ms\":%llu,\"expires_at_unix\":%lld,"
		                  "\"config_hash\":\"%s\",\"client_ip\":\"%s\"}",
		                  run_id, pr->account_id, (int)level_num, (unsigned long long)seed,
		                  tick_rate, segment_ticks, max_ticks, max_segments,
		                  (double)start_st.pos_x, (double)start_st.pos_z, (double)start_st.speed,
		                  (long long)now_sec, (unsigned long long)now_ms, (long long)exp_sec,
		                  hash_hex, esc_ip);
		if (rn <= 0 || (size_t)rn >= sizeof(rval) ||
		    ctx->env.redis->ops->set(ctx->env.redis->impl, rkey, rval, (size_t)rn,
		                             (uint64_t)run_ttl * 1000u) != 0) {
			return write_err(resp, 503, "unavailable", "Could not persist run state");
		}
	}

	atomic_fetch_add_explicit(&ctx->runs_started, 1, memory_order_relaxed);

	char out[512];
	snprintf(out, sizeof(out),
	         "{\"run_id\":\"%s\",\"seed\":\"%llu\",\"mode\":\"level\",\"level\":%d,"
	         "\"tick_rate\":%d,\"segment_ticks\":%d,\"max_ticks\":%d,\"max_segments\":%d,"
	         "\"issued_at\":%lld,\"expires_at\":%lld}",
	         run_id, (unsigned long long)seed, (int)level_num,
	         tick_rate, segment_ticks, max_ticks, max_segments,
	         (long long)now_sec, (long long)exp_sec);
	return fg_http_resp_set_json(resp, 200, out);
}

static int handle_run_segment(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                              const fg_principal *pr, const char *run_id) {
	if (!fg_valid_id(run_id, 63)) {
		return write_err(resp, 400, "invalid_request", "Invalid run_id");
	}
	const char *body = req->body ? (const char *)req->body : "";
	int64_t seg_idx = -1;
	char inputs_enc[4096] = "";
	const char *cs_raw = NULL;
	size_t cs_len = 0;
	bool is_final = false;
	if (fg_json_get_int64(body, req->body_len, "index", &seg_idx) != 0 || seg_idx < 0 || seg_idx > 100000 ||
	    fg_json_get_string(body, req->body_len, "inputs", inputs_enc, sizeof(inputs_enc)) != 0 ||
	    fg_json_get_raw(body, req->body_len, "client_state", &cs_raw, &cs_len) != 0) {
		return write_err(resp, 400, "invalid_json", "index, inputs, and client_state are required");
	}
	fg_json_get_bool(body, req->body_len, "final", &is_final);

	float banana_picks[256];
	size_t banana_pick_count = 0;
	const char *bp_raw = NULL;
	size_t bp_len = 0;
	if (fg_json_get_raw(body, req->body_len, "banana_picks", &bp_raw, &bp_len) == 0) {
		banana_pick_count = parse_float_array(bp_raw, bp_len, banana_picks, 256);
	}

	if (!ctx->env.redis || !ctx->env.redis->ops || !ctx->env.redis->ops->get) {
		return write_err(resp, 503, "unavailable", "Run cache unavailable");
	}

	// Compute body hash for idempotent segment retries.
	uint8_t bhash[32];
	fg_sha256(req->body ? req->body : (const uint8_t *)"", req->body_len, bhash);
	char bhash_hex[65];
	fg_hex_encode(bhash, 32, bhash_hex);

	pthread_mutex_lock(&ctx->run_mu);

	// Check segment receipt first (idempotent retry or conflict).
	char seg_key[160];
	snprintf(seg_key, sizeof(seg_key), "fg:run:%s:seg:%lld", run_id, (long long)seg_idx);
	char *rcpt = NULL;
	size_t rcpt_len = 0;
	int rcpt_rc = ctx->env.redis->ops->get(ctx->env.redis->impl, seg_key, &rcpt, &rcpt_len);
	if (rcpt_rc == 1 && rcpt) {
		char prev_hash[65] = "";
		const char *prev_resp = NULL;
		size_t prev_resp_len = 0;
		if (fg_json_get_string(rcpt, rcpt_len, "body_hash", prev_hash, sizeof(prev_hash)) == 0 &&
		    fg_json_get_raw(rcpt, rcpt_len, "response", &prev_resp, &prev_resp_len) == 0) {
			if (strcmp(prev_hash, bhash_hex) != 0) {
				free(rcpt);
				pthread_mutex_unlock(&ctx->run_mu);
				return write_err(resp, 409, FG_GE_REASON_CONFLICT,
				                 "This segment index was already submitted with different inputs");
			}
			char replay_buf[1024];
			size_t cp = prev_resp_len < sizeof(replay_buf) - 1 ? prev_resp_len : sizeof(replay_buf) - 1;
			memcpy(replay_buf, prev_resp, cp);
			replay_buf[cp] = '\0';
			free(rcpt);
			pthread_mutex_unlock(&ctx->run_mu);
			return fg_http_resp_set_json(resp, 200, replay_buf);
		}
		free(rcpt);
	} else {
		free(rcpt);
	}

	char rkey[128];
	snprintf(rkey, sizeof(rkey), "fg:run:%s:state", run_id);
	char *rraw = NULL;
	size_t rlen = 0;
	int grc = ctx->env.redis->ops->get(ctx->env.redis->impl, rkey, &rraw, &rlen);
	if (grc <= 0 || !rraw) {
		free(rraw);
		pthread_mutex_unlock(&ctx->run_mu);
		return write_err(resp, 409, FG_GE_REASON_STATE_LOST, "This run's in-flight state expired; start a new run");
	}

	char owner[64] = "";
	fg_json_get_string(rraw, rlen, "account_id", owner, sizeof(owner));
	if (strcmp(owner, pr->account_id) != 0) {
		free(rraw);
		pthread_mutex_unlock(&ctx->run_mu);
		return write_err(resp, 404, "run_not_found", "Run not found");
	}

	int64_t level_num = 0, tick_rate = 0, segment_ticks = 0, max_ticks = 0, max_segments = 0;
	int64_t next_seg = 0, st_tick = 0, issued_at = 0, issued_ms = 0, expires_at = 0;
	int64_t st_ban = 0, st_dia = 0, st_imm = 0, st_imm_until = 0;
	double st_x = 0, st_z = 0, st_spd = 0, st_scr = 0, st_bcoef = 0;
	bool st_alive = true, st_cleared = false, st_inv = false;
	char seed_str[32] = "0";
	char saved_hash[65] = "";

	fg_json_get_int64(rraw, rlen, "level", &level_num);
	fg_json_get_string(rraw, rlen, "seed", seed_str, sizeof(seed_str));
	fg_json_get_int64(rraw, rlen, "tick_rate", &tick_rate);
	fg_json_get_int64(rraw, rlen, "segment_ticks", &segment_ticks);
	fg_json_get_int64(rraw, rlen, "max_ticks", &max_ticks);
	fg_json_get_int64(rraw, rlen, "max_segments", &max_segments);
	fg_json_get_int64(rraw, rlen, "next_segment", &next_seg);
	fg_json_get_int64(rraw, rlen, "tick", &st_tick);
	fg_json_get_double(rraw, rlen, "pos_x", &st_x);
	fg_json_get_double(rraw, rlen, "pos_z", &st_z);
	fg_json_get_double(rraw, rlen, "speed", &st_spd);
	fg_json_get_double(rraw, rlen, "score", &st_scr);
	fg_json_get_double(rraw, rlen, "banana_coef_sum", &st_bcoef);
	fg_json_get_int64(rraw, rlen, "bananas", &st_ban);
	fg_json_get_int64(rraw, rlen, "diamonds", &st_dia);
	fg_json_get_int64(rraw, rlen, "immunities", &st_imm);
	fg_json_get_int64(rraw, rlen, "immunity_until_tick", &st_imm_until);
	fg_json_get_bool(rraw, rlen, "invincible", &st_inv);
	fg_json_get_bool(rraw, rlen, "alive", &st_alive);
	fg_json_get_bool(rraw, rlen, "cleared", &st_cleared);
	fg_json_get_int64(rraw, rlen, "issued_at_unix", &issued_at);
	fg_json_get_int64(rraw, rlen, "issued_at_ms", &issued_ms);
	fg_json_get_int64(rraw, rlen, "expires_at_unix", &expires_at);
	fg_json_get_string(rraw, rlen, "config_hash", saved_hash, sizeof(saved_hash));
	free(rraw);

	if (tick_rate <= 0 || segment_ticks <= 0 || segment_ticks > 2048 || max_ticks <= 0) {
		pthread_mutex_unlock(&ctx->run_mu);
		return write_err(resp, 409, FG_GE_REASON_STATE_LOST, "Corrupted run state");
	}
	if (seg_idx != next_seg) {
		pthread_mutex_unlock(&ctx->run_mu);
		return write_err(resp, 409, FG_GE_REASON_OUT_OF_ORDER, "Segment index out of order");
	}

	int8_t decoded_inputs[2048];
	size_t input_count = 0;
	if (inputs_enc[0] != '\0') {
		if (fg_ge_decode_inputs(inputs_enc, strlen(inputs_enc), (int)segment_ticks,
		                        decoded_inputs, sizeof(decoded_inputs), &input_count) != 0) {
			pthread_mutex_unlock(&ctx->run_mu);
			return write_err(resp, 400, FG_GE_REASON_BAD_INPUTS, "Could not decode input segment");
		}
	}

	// Require valid finite client_state fields and bound integer counts against overflow.
	fg_sim_state client_st;
	memset(&client_st, 0, sizeof(client_st));
	int64_t ct = -1, cb = 0, cd = 0;
	double cx = 0, cz = 0, cspd = 0;
	if (fg_json_get_int64(cs_raw, cs_len, "tick", &ct) != 0 ||
	    fg_json_get_double(cs_raw, cs_len, "pos_x", &cx) != 0 ||
	    fg_json_get_double(cs_raw, cs_len, "pos_z", &cz) != 0 ||
	    fg_json_get_double(cs_raw, cs_len, "speed", &cspd) != 0 ||
	    fg_json_get_bool(cs_raw, cs_len, "alive", &client_st.alive) != 0 ||
	    fg_json_get_bool(cs_raw, cs_len, "cleared", &client_st.cleared) != 0) {
		pthread_mutex_unlock(&ctx->run_mu);
		return write_err(resp, 400, "invalid_json", "Incomplete or non-finite client_state");
	}
	fg_json_get_int64(cs_raw, cs_len, "bananas", &cb);
	fg_json_get_int64(cs_raw, cs_len, "diamonds", &cd);
	if (ct < 0 || ct > 1000000 || cb < 0 || cb > 1000000 || cd < 0 || cd > 1000000) {
		pthread_mutex_unlock(&ctx->run_mu);
		return write_err(resp, 400, FG_GE_REASON_REWARD_MISMATCH, "client_state counters out of range");
	}
	client_st.tick = (int)ct;
	client_st.pos_x = (float)cx;
	client_st.pos_z = (float)cz;
	client_st.speed = (float)cspd;
	client_st.bananas = (int)cb;
	client_st.diamonds = (int)cd;

	uint64_t seed = strtoull(seed_str, NULL, 10);
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	char cur_hash[65];
	memcpy(cur_hash, ctx->sim->hash_hex, sizeof(cur_hash));
	if (!saved_hash[0] || strcmp(saved_hash, cur_hash) != 0) {
		pthread_rwlock_unlock(&ctx->cfg_lock);
		if (ctx->env.redis->ops->del) ctx->env.redis->ops->del(ctx->env.redis->impl, rkey);
		pthread_mutex_unlock(&ctx->run_mu);
		return write_err(resp, 409, FG_GE_REASON_CONFIG_CHANGED, "The gameplay configuration changed; start a new run");
	}
	fg_sim_level level;
	if (fg_sim_generate_level(ctx->sim, seed, (int)level_num, &level) != 0) {
		pthread_rwlock_unlock(&ctx->cfg_lock);
		pthread_mutex_unlock(&ctx->run_mu);
		return write_err(resp, 500, "level_unavailable", "Level configuration is not usable");
	}
	fg_ge_validator val = {
		.config = ctx->sim,
		.limits = { .max_change_rate = 0.5f, .min_hold_ticks = 1 },
		.min_pacing_ratio = 0.7f,
		.tolerance = ctx->cfg.sim_tolerance,
	};
	fg_ge_run run = {
		.level = (int)level_num,
		.seed = seed,
		.tick_rate = (int)tick_rate,
		.segment_ticks = (int)segment_ticks,
		.max_ticks = (int)max_ticks,
		.max_segments = (int)max_segments,
		.expires_at_sec = expires_at,
	};
	fg_sim_state prior = {
		.tick = (int)st_tick,
		.pos_x = (float)st_x,
		.pos_z = (float)st_z,
		.speed = (float)st_spd,
		.score = (float)st_scr,
		.bananas = (int)st_ban,
		.diamonds = (int)st_dia,
		.alive = st_alive,
		.cleared = st_cleared,
		.invincible = st_inv,
		.immunities = (int)st_imm,
		.immunity_until_tick = (int)st_imm_until,
	};
	fg_ge_segment seg = {
		.index = (int)seg_idx,
		.inputs = decoded_inputs,
		.input_count = input_count,
		.client_state = client_st,
		.final = is_final,
		.banana_picks = banana_pick_count > 0 ? banana_picks : NULL,
		.banana_pick_count = banana_pick_count,
	};
	int64_t now_sec = fg_wall_sec(ctx);
	uint64_t now_ms = fg_now_ms(ctx);
	int64_t run_age_ms = (issued_ms > 0 && now_ms >= (uint64_t)issued_ms)
	                     ? (int64_t)(now_ms - (uint64_t)issued_ms)
	                     : ((now_sec - issued_at) * 1000);
	if (run_age_ms < 0) run_age_ms = 0;
	fg_ge_verdict verdict = fg_ge_validate(&val, &run, &level, prior, &seg, run_age_ms, now_sec);
	pthread_rwlock_unlock(&ctx->cfg_lock);

	uint64_t rem_ttl_ms = (expires_at > now_sec) ? (uint64_t)(expires_at - now_sec) * 1000u : 60000u;

	if (!verdict.accepted) {
		atomic_fetch_add_explicit(&ctx->segments_rejected, 1, memory_order_relaxed);
		if (ctx->env.redis->ops->del) ctx->env.redis->ops->del(ctx->env.redis->impl, rkey);
		char out[512];
		snprintf(out, sizeof(out),
		         "{\"accepted\":false,\"reason\":\"%s\",\"settled\":true,\"next_segment\":%d}",
		         verdict.reason ? verdict.reason : "rejected", verdict.next_segment);
		pthread_mutex_unlock(&ctx->run_mu);
		return fg_http_resp_set_json(resp, 200, out);
	}

	atomic_fetch_add_explicit(&ctx->segments_accepted, 1, memory_order_relaxed);

	if (verdict.settled) {
		if (verdict.server_state.cleared && ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params) {
			fg_pg_result pg_res;
			memset(&pg_res, 0, sizeof(pg_res));
			char lvl_str[16];
			snprintf(lvl_str, sizeof(lvl_str), "%d", (int)level_num);
			const char *params[2] = { lvl_str, pr->account_id };
			int urc = ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
			    "UPDATE progress SET cleared_level = GREATEST(cleared_level, $1::int), updated_at = now() WHERE account_id = $2",
			    2, params, &pg_res);
			fg_pg_result_free(&pg_res);
			if (urc != 0) {
				pthread_mutex_unlock(&ctx->run_mu);
				return write_err(resp, 503, "unavailable", "Could not settle run progress; retry");
			}
		}
		if (ctx->env.redis->ops->del) ctx->env.redis->ops->del(ctx->env.redis->impl, rkey);
	} else if (ctx->env.redis->ops->set) {
		double new_bcoef = st_bcoef + (double)verdict.banana_coef_gain;
		char rval[1024];
		int rn = snprintf(rval, sizeof(rval),
		                  "{\"run_id\":\"%s\",\"account_id\":\"%s\",\"mode\":\"level\",\"level\":%d,"
		                  "\"seed\":\"%llu\",\"tick_rate\":%d,\"segment_ticks\":%d,\"max_ticks\":%d,"
		                  "\"max_segments\":%d,\"next_segment\":%d,\"tick\":%d,\"pos_x\":%.6f,"
		                  "\"pos_z\":%.6f,\"speed\":%.6f,\"score\":%.6f,\"bananas\":%d,\"diamonds\":%d,"
		                  "\"banana_coef_sum\":%.6f,\"immunities\":%d,\"immunity_until_tick\":%d,"
		                  "\"invincible\":%s,\"alive\":%s,\"cleared\":%s,"
		                  "\"issued_at_unix\":%lld,\"issued_at_ms\":%lld,\"expires_at_unix\":%lld,"
		                  "\"config_hash\":\"%s\"}",
		                  run_id, pr->account_id, (int)level_num, (unsigned long long)seed,
		                  (int)tick_rate, (int)segment_ticks, (int)max_ticks, (int)max_segments,
		                  verdict.next_segment, verdict.server_state.tick,
		                  (double)verdict.server_state.pos_x, (double)verdict.server_state.pos_z,
		                  (double)verdict.server_state.speed, (double)verdict.server_state.score,
		                  verdict.server_state.bananas, verdict.server_state.diamonds,
		                  new_bcoef, verdict.server_state.immunities,
		                  verdict.server_state.immunity_until_tick,
		                  verdict.server_state.invincible ? "true" : "false",
		                  verdict.server_state.alive ? "true" : "false",
		                  verdict.server_state.cleared ? "true" : "false",
		                  (long long)issued_at, (long long)issued_ms, (long long)expires_at, cur_hash);
		if (rn <= 0 || (size_t)rn >= sizeof(rval) ||
		    ctx->env.redis->ops->set(ctx->env.redis->impl, rkey, rval, (size_t)rn, rem_ttl_ms) != 0) {
			pthread_mutex_unlock(&ctx->run_mu);
			return write_err(resp, 503, "unavailable", "Could not advance run state; retry");
		}
	}

	char out[512];
	snprintf(out, sizeof(out),
	         "{\"accepted\":true,\"settled\":%s,\"next_segment\":%d,\"cleared\":%s,\"tick\":%d}",
	         verdict.settled ? "true" : "false", verdict.next_segment,
	         verdict.server_state.cleared ? "true" : "false", verdict.server_state.tick);

	if (ctx->env.redis->ops->set) {
		char rec[768];
		int rn = snprintf(rec, sizeof(rec), "{\"body_hash\":\"%s\",\"response\":%s}", bhash_hex, out);
		if (rn > 0 && (size_t)rn < sizeof(rec)) {
			ctx->env.redis->ops->set(ctx->env.redis->impl, seg_key, rec, (size_t)rn, rem_ttl_ms);
		}
	}
	pthread_mutex_unlock(&ctx->run_mu);
	return fg_http_resp_set_json(resp, 200, out);
}

// ---- Main HTTP dispatcher --------------------------------------------------------------------

int fg_on_http_internal(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                        bool from_socket, const fg_principal *pre_verified) {
	if (!ctx || !req || !resp || !req->method || !req->path) return -1;

	const char *path = strip_mount_prefix(req->path);
	fg_http_resp_add_header(resp, "Cache-Control", "no-store");
	fg_http_resp_add_header(resp, "X-Content-Type-Options", "nosniff");

	if (!from_socket) {
		atomic_fetch_add_explicit(&ctx->http_requests, 1, memory_order_relaxed);
	}

	if (strcmp(path, "/healthz") == 0 || strcmp(path, "/readyz") == 0) {
		if (strcmp(req->method, "GET") != 0) {
			fg_http_resp_add_header(resp, "Allow", "GET");
			write_err(resp, 405, "method_not_allowed", "Method not allowed");
			return 1;
		}
		if (strcmp(path, "/readyz") == 0 && ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params) {
			uint64_t now = fg_now_ms(ctx);
			uint64_t last = atomic_load_explicit(&ctx->ready_checked_ms, memory_order_acquire);
			int ok = atomic_load_explicit(&ctx->ready_ok, memory_order_relaxed);
			if (last == 0 || now < last || (now - last) >= 1000u) {
				fg_pg_result r;
				memset(&r, 0, sizeof(r));
				int rc = ctx->env.pg->ops->exec_params(ctx->env.pg->impl, "SELECT 1", 0, NULL, &r);
				fg_pg_result_free(&r);
				ok = (rc == 0) ? 1 : 0;
				atomic_store_explicit(&ctx->ready_ok, ok, memory_order_relaxed);
				atomic_store_explicit(&ctx->ready_checked_ms, now ? now : 1u, memory_order_release);
			}
			if (!ok) {
				write_err(resp, 503, "unavailable", "Database not ready");
				return 1;
			}
		}
		fg_http_resp_set_json(resp, 200, "{\"status\":\"ok\"}");
		return 1;
	}

	// Enforce IP ban and rate limit using holyWisp's verified req->client_ip (never X-Real-IP).
	const char *cip = (req->client_ip && *req->client_ip) ? req->client_ip : "unknown";
	if (fg_rate_limiter_is_banned(&ctx->limiter, cip)) {
		atomic_fetch_add_explicit(&ctx->banned_rejects, 1, memory_order_relaxed);
		write_err(resp, 403, "ip_banned", "Client IP is banned");
		return 1;
	}
	if (!fg_rate_limiter_allow(&ctx->limiter, cip, fg_now_ms(ctx))) {
		atomic_fetch_add_explicit(&ctx->rate_limited, 1, memory_order_relaxed);
		fg_http_resp_add_header(resp, "Retry-After", "60");
		write_err(resp, 429, "rate_limited", "Request rate exceeded; retry later");
		return 1;
	}

	if (!from_socket) {
		pthread_rwlock_rdlock(&ctx->cfg_lock);
		int expose = ctx->cfg.expose_product_http;
		pthread_rwlock_unlock(&ctx->cfg_lock);
		if (!expose) {
			write_err(resp, 404, "not_found", "Route not found");
			return 1;
		}
	}

	if (strcmp(path, "/v1/config") == 0) {
		if (strcmp(req->method, "GET") != 0) {
			fg_http_resp_add_header(resp, "Allow", "GET");
			write_err(resp, 405, "method_not_allowed", "Method not allowed");
			return 1;
		}
		char buf[1536];
		snprintf(buf, sizeof(buf), "{\"values\":%s,\"source\":\"reconstructed_defaults\"}", RECONSTRUCTED_CONFIG_JSON);
		fg_http_resp_set_json(resp, 200, buf);
		return 1;
	}
	if (strcmp(path, "/v1/title-data") == 0) {
		if (strcmp(req->method, "GET") != 0) {
			fg_http_resp_add_header(resp, "Allow", "GET");
			write_err(resp, 405, "method_not_allowed", "Method not allowed");
			return 1;
		}
		char buf[1536];
		snprintf(buf, sizeof(buf),
		         "{\"source\":\"reconstructed_shipped_defaults\",\"config\":%s,"
		         "\"reset_policy\":\"all_time\",\"rewards_status\":\"original_rules_unavailable\"}",
		         RECONSTRUCTED_CONFIG_JSON);
		fg_http_resp_set_json(resp, 200, buf);
		return 1;
	}
	if (strcmp(path, "/v1/catalog") == 0) {
		write_err(resp, 503, "catalog_unavailable", "Original catalog and purchase definitions are unavailable");
		return 1;
	}

	if (strcmp(path, "/v2/accounts/anonymous") == 0) {
		if (strcmp(req->method, "POST") != 0) {
			fg_http_resp_add_header(resp, "Allow", "POST");
			write_err(resp, 405, "method_not_allowed", "Method not allowed");
			return 1;
		}
		char dname[64] = "";
		char dev_key[128] = "";
		if (req->body && req->body_len > 0) {
			fg_json_get_string((const char *)req->body, req->body_len, "display_name", dname, sizeof(dname));
			fg_json_get_string((const char *)req->body, req->body_len, "device_key", dev_key, sizeof(dev_key));
		}
		char dev_dig_hex[65] = "";
		bool has_dev = (fg_device_key_digest_hex(dev_key, dev_dig_hex) == 0);

		char acct_id[37] = "";
		char sess_id[37] = "";
		char username[64] = "";
		char created_at[64] = "2026-01-01T00:00:00Z";
		bool is_anon = true;
		bool created = true;

		if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params && has_dev) {
			fg_pg_result lr;
			memset(&lr, 0, sizeof(lr));
			const char *lp[1] = { dev_dig_hex };
			if (ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
			        "SELECT a.id::text, COALESCE(a.display_name,'Gorilla'), COALESCE(a.username::text,''), "
			        "a.is_anonymous, to_char(a.created_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"') "
			        "FROM device_credentials d JOIN accounts a ON a.id = d.account_id "
			        "WHERE d.credential_hash = decode($1, 'hex') AND a.disabled_at IS NULL LIMIT 1",
			        1, lp, &lr) == 0 &&
			    lr.row_count > 0 && lr.rows[0].col_count >= 5 && lr.rows[0].cols[0]) {
				snprintf(acct_id, sizeof(acct_id), "%s", lr.rows[0].cols[0]);
				if (lr.rows[0].cols[1] && lr.rows[0].cols[1][0]) {
					snprintf(dname, sizeof(dname), "%s", lr.rows[0].cols[1]);
				}
				if (lr.rows[0].cols[2]) snprintf(username, sizeof(username), "%s", lr.rows[0].cols[2]);
				if (lr.rows[0].cols[3]) is_anon = (lr.rows[0].cols[3][0] == 't' || lr.rows[0].cols[3][0] == '1');
				if (lr.rows[0].cols[4] && lr.rows[0].cols[4][0]) {
					snprintf(created_at, sizeof(created_at), "%s", lr.rows[0].cols[4]);
				}
				created = false;
			}
			fg_pg_result_free(&lr);
			if (!created) {
				fg_pg_result tr;
				memset(&tr, 0, sizeof(tr));
				(void)ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
				    "UPDATE device_credentials SET last_seen_at = now() WHERE credential_hash = decode($1, 'hex')",
				    1, lp, &tr);
				fg_pg_result_free(&tr);
			}
		}

		if (created) {
			if (!dname[0]) fg_random_gorilla_name(dname, sizeof(dname));
			if (fg_uuid_v4(acct_id) != 0) {
				write_err(resp, 503, "unavailable", "Could not allocate account identity");
				return 1;
			}
		}
		if (fg_uuid_v4(sess_id) != 0) {
			write_err(resp, 503, "unavailable", "Could not allocate session identity");
			return 1;
		}
		char refresh_plain[64];
		uint8_t refresh_dig[32], ip_dig[32];
		char refresh_hex[65], ip_hex[65];
		if (fg_token_new_refresh(refresh_plain, sizeof(refresh_plain), refresh_dig) != 0) {
			write_err(resp, 503, "unavailable", "Could not mint refresh token");
			return 1;
		}
		fg_ip_digest(cip, ip_dig);
		fg_hex_encode(refresh_dig, 32, refresh_hex);
		fg_hex_encode(ip_dig, 32, ip_hex);

		if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params) {
			if (created) {
				fg_pg_result r;
				memset(&r, 0, sizeof(r));
				const char *p1[2] = { acct_id, dname };
				int irc = ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
				    "INSERT INTO accounts (id, display_name, is_anonymous) VALUES ($1, $2, true) ON CONFLICT DO NOTHING",
				    2, p1, &r);
				fg_pg_result_free(&r);
				if (irc != 0) {
					write_err(resp, 503, "unavailable", "Could not create account");
					return 1;
				}
				const char *ap[1] = { acct_id };
				memset(&r, 0, sizeof(r));
				(void)ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
				    "INSERT INTO progress (account_id, gold_base) VALUES ($1, 101) ON CONFLICT DO NOTHING",
				    1, ap, &r);
				fg_pg_result_free(&r);
				memset(&r, 0, sizeof(r));
				(void)ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
				    "INSERT INTO skin_ownership (account_id, kind, item_id, level) "
				    "VALUES ($1, 'gorilla', 0, 1), ($1, 'wing', 0, 1) "
				    "ON CONFLICT (account_id, kind, item_id) DO NOTHING",
				    1, ap, &r);
				fg_pg_result_free(&r);
				memset(&r, 0, sizeof(r));
				(void)ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
				    "INSERT INTO account_grants (account_id, grant_key) VALUES ($1, 'title_start') ON CONFLICT DO NOTHING",
				    1, ap, &r);
				fg_pg_result_free(&r);
				if (has_dev) {
					memset(&r, 0, sizeof(r));
					const char *dp[2] = { acct_id, dev_dig_hex };
					(void)ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
					    "INSERT INTO device_credentials (account_id, credential_hash) "
					    "VALUES ($1, decode($2, 'hex')) ON CONFLICT DO NOTHING",
					    2, dp, &r);
					fg_pg_result_free(&r);
				}
			}
			fg_pg_result sr;
			memset(&sr, 0, sizeof(sr));
			const char *sp[4] = { sess_id, acct_id, refresh_hex, ip_hex };
			(void)ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
			    "INSERT INTO sessions (id, account_id, family_id, refresh_token_hash, expires_at, ip_hash) "
			    "VALUES ($1, $2, $1, decode($3, 'hex'), now() + interval '90 days', decode($4, 'hex')) "
			    "ON CONFLICT DO NOTHING",
			    4, sp, &sr);
			fg_pg_result_free(&sr);
		}

		fg_principal pr;
		memset(&pr, 0, sizeof(pr));
		snprintf(pr.account_id, sizeof(pr.account_id), "%s", acct_id);
		snprintf(pr.session_id, sizeof(pr.session_id), "%s", sess_id);
		pr.is_anonymous = is_anon;

		char access_tok[1024];
		int64_t exp_sec = 0;
		pthread_rwlock_rdlock(&ctx->cfg_lock);
		fg_token_mgr tm = ctx->tokens;
		pthread_rwlock_unlock(&ctx->cfg_lock);
		if (fg_token_mint_access(&tm, &pr, fg_wall_sec(ctx), access_tok, sizeof(access_tok), &exp_sec) != 0) {
			write_err(resp, 500, "unavailable", "Could not mint access token");
			return 1;
		}
		fg_emit_account_response(resp, acct_id, dname, username, is_anon, created_at,
		                         access_tok, refresh_plain, tm.access_ttl_sec, sess_id, created, cip);
		return 1;
	}

	if (strcmp(path, "/v2/auth/refresh") == 0) {
		if (strcmp(req->method, "POST") != 0) {
			fg_http_resp_add_header(resp, "Allow", "POST");
			write_err(resp, 405, "method_not_allowed", "Method not allowed");
			return 1;
		}
		char old_refresh[256] = "";
		if (!req->body || fg_json_get_string((const char *)req->body, req->body_len,
		                                     "refresh_token", old_refresh, sizeof(old_refresh)) != 0 ||
		    !old_refresh[0]) {
			write_err(resp, 400, "invalid_request", "refresh_token is required");
			return 1;
		}
		if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
			write_err(resp, 503, "unavailable", "Database unavailable");
			return 1;
		}
		uint8_t old_dig[32], new_dig[32], ip_dig[32];
		char old_hex[65], new_plain[64], new_hex[65], ip_hex[65];
		fg_token_refresh_digest(old_refresh, old_dig);
		fg_hex_encode(old_dig, 32, old_hex);
		if (fg_token_new_refresh(new_plain, sizeof(new_plain), new_dig) != 0) {
			write_err(resp, 503, "unavailable", "Could not mint refresh token");
			return 1;
		}
		fg_ip_digest(cip, ip_dig);
		fg_hex_encode(new_dig, 32, new_hex);
		fg_hex_encode(ip_dig, 32, ip_hex);

		fg_pg_result r;
		memset(&r, 0, sizeof(r));
		const char *rp[3] = { new_hex, ip_hex, old_hex };
		int qrc = ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
		    "UPDATE sessions s SET refresh_token_hash = decode($1, 'hex'), ip_hash = decode($2, 'hex'), "
		    "expires_at = now() + interval '90 days' "
		    "FROM accounts a WHERE s.account_id = a.id AND s.refresh_token_hash = decode($3, 'hex') "
		    "AND s.revoked_at IS NULL AND s.expires_at > now() AND a.disabled_at IS NULL "
		    "RETURNING s.id::text, a.id::text, COALESCE(a.display_name,'Gorilla'), COALESCE(a.username::text,''), "
		    "a.is_anonymous, to_char(a.created_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"')",
		    3, rp, &r);
		if (qrc != 0) {
			fg_pg_result_free(&r);
			write_err(resp, 503, "unavailable", "Refresh lookup failed");
			return 1;
		}
		if (r.row_count == 0 || r.rows[0].col_count < 6) {
			fg_pg_result_free(&r);
			write_err(resp, 401, "invalid_refresh_token", "Refresh token is invalid or expired");
			return 1;
		}
		char sess_id[37] = "", acct_id[37] = "", dname[64] = "Gorilla", username[64] = "", created_at[64] = "";
		if (r.rows[0].cols[0]) snprintf(sess_id, sizeof(sess_id), "%s", r.rows[0].cols[0]);
		if (r.rows[0].cols[1]) snprintf(acct_id, sizeof(acct_id), "%s", r.rows[0].cols[1]);
		if (r.rows[0].cols[2] && r.rows[0].cols[2][0]) snprintf(dname, sizeof(dname), "%s", r.rows[0].cols[2]);
		if (r.rows[0].cols[3]) snprintf(username, sizeof(username), "%s", r.rows[0].cols[3]);
		bool is_anon = r.rows[0].cols[4] ? (r.rows[0].cols[4][0] == 't' || r.rows[0].cols[4][0] == '1') : true;
		if (r.rows[0].cols[5]) snprintf(created_at, sizeof(created_at), "%s", r.rows[0].cols[5]);
		fg_pg_result_free(&r);

		fg_principal pr;
		memset(&pr, 0, sizeof(pr));
		snprintf(pr.account_id, sizeof(pr.account_id), "%s", acct_id);
		snprintf(pr.session_id, sizeof(pr.session_id), "%s", sess_id);
		pr.is_anonymous = is_anon;

		char access_tok[1024];
		int64_t exp_sec = 0;
		pthread_rwlock_rdlock(&ctx->cfg_lock);
		fg_token_mgr tm = ctx->tokens;
		pthread_rwlock_unlock(&ctx->cfg_lock);
		if (fg_token_mint_access(&tm, &pr, fg_wall_sec(ctx), access_tok, sizeof(access_tok), &exp_sec) != 0) {
			write_err(resp, 500, "unavailable", "Could not mint access token");
			return 1;
		}
		fg_emit_account_response(resp, acct_id, dname, username, is_anon, created_at,
		                         access_tok, new_plain, tm.access_ttl_sec, sess_id, false, cip);
		return 1;
	}

	if (strcmp(path, "/v2/leaderboard") == 0) {
		if (strcmp(req->method, "GET") != 0) {
			fg_http_resp_add_header(resp, "Allow", "GET");
			write_err(resp, 405, "method_not_allowed", "Method not allowed");
			return 1;
		}
		char out[4096];
		size_t pos = (size_t)snprintf(out, sizeof(out), "{\"board\":\"LevelMode\",\"entries\":[");
		if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params) {
			fg_pg_result r;
			memset(&r, 0, sizeof(r));
			if (ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
			        "SELECT p.account_id, a.display_name, p.cleared_level "
			        "FROM progress p JOIN accounts a ON a.id = p.account_id "
			        "WHERE a.disabled_at IS NULL AND p.cleared_level > 0 "
			        "ORDER BY p.cleared_level DESC, p.account_id ASC LIMIT 100",
			        0, NULL, &r) == 0) {
				for (size_t i = 0; i < r.row_count; i++) {
					if (r.rows[i].col_count < 3) continue;
					char esc_id[128], esc_name[128];
					fg_json_escape(r.rows[i].cols[0] ? r.rows[i].cols[0] : "", esc_id, sizeof(esc_id));
					fg_json_escape(r.rows[i].cols[1] ? r.rows[i].cols[1] : "", esc_name, sizeof(esc_name));
					long long sc = r.rows[i].cols[2] ? strtoll(r.rows[i].cols[2], NULL, 10) : 0;
					size_t avail = sizeof(out) - pos;
					if (avail <= 4) break;
					int w = snprintf(out + pos, avail - 3,
					                 "%s{\"player_id\":\"%s\",\"display_name\":\"%s\",\"score\":%lld,\"position\":%zu}",
					                 i > 0 ? "," : "", esc_id, esc_name, sc, i);
					if (w < 0 || (size_t)w >= avail - 3) {
						out[pos] = '\0';
						break;
					}
					pos += (size_t)w;
				}
			}
			fg_pg_result_free(&r);
		}
		snprintf(out + pos, sizeof(out) - pos, "]}");
		fg_http_resp_set_json(resp, 200, out);
		return 1;
	}

	if (strncmp(path, "/v2/", 4) != 0) return 0;

	fg_principal pr;
	if (pre_verified && pre_verified->account_id[0]) {
		pr = *pre_verified;
	} else if (require_bearer(ctx, req, &pr) != 0) {
		write_err(resp, 401, "unauthorized", "Access token is invalid, expired, or signed out");
		return 1;
	}

	if (strcmp(path, "/v2/auth/logout") == 0) {
		pthread_rwlock_rdlock(&ctx->cfg_lock);
		int ttl = ctx->tokens.access_ttl_sec;
		pthread_rwlock_unlock(&ctx->cfg_lock);
		if (fg_session_revoke(ctx->env.redis, pr.session_id, ttl) != 0) {
			write_err(resp, 503, "unavailable", "Could not revoke session");
			return 1;
		}
		fg_http_resp_set_json(resp, 200, "{\"signed_out\":true}");
		return 1;
	}

	if (strcmp(path, "/v2/auth/logout-all") == 0) {
		pthread_rwlock_rdlock(&ctx->cfg_lock);
		int ttl = ctx->tokens.access_ttl_sec;
		pthread_rwlock_unlock(&ctx->cfg_lock);
		if (fg_account_revoke_all(ctx->env.redis, pr.account_id, fg_wall_sec(ctx), ttl) != 0) {
			write_err(resp, 503, "unavailable", "Could not revoke account sessions");
			return 1;
		}
		fg_http_resp_set_json(resp, 200, "{\"signed_out_all\":true}");
		return 1;
	}

	if (strcmp(path, "/v2/me") == 0 || strcmp(path, "/v2/account") == 0) {
		if (strcmp(req->method, "PATCH") == 0 && strcmp(path, "/v2/account") == 0) {
			char new_name[64] = "";
			if (!req->body || fg_json_get_string((const char *)req->body, req->body_len,
			                                     "display_name", new_name, sizeof(new_name)) != 0 ||
			    strlen(new_name) < 1 || strlen(new_name) > 32) {
				write_err(resp, 400, "invalid_display_name", "display_name must be 1 to 32 characters");
				return 1;
			}
			if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params) {
				fg_pg_result r;
				memset(&r, 0, sizeof(r));
				const char *p[2] = { new_name, pr.account_id };
				int urc = ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
				    "UPDATE accounts SET display_name = $1, updated_at = now() WHERE id = $2", 2, p, &r);
				fg_pg_result_free(&r);
				if (urc != 0) {
					write_err(resp, 503, "unavailable", "Could not update display_name");
					return 1;
				}
			}
			char esc[128], out[256];
			fg_json_escape(new_name, esc, sizeof(esc));
			snprintf(out, sizeof(out), "{\"account\":{\"id\":\"%s\",\"display_name\":\"%s\"}}", pr.account_id, esc);
			fg_http_resp_set_json(resp, 200, out);
			return 1;
		}
		fg_player_snapshot snap;
		fg_load_snapshot(ctx, pr.account_id, pr.is_anonymous, &snap);
		char esc_name[128];
		fg_json_escape(snap.display_name, esc_name, sizeof(esc_name));

		if (strcmp(path, "/v2/account") == 0) {
			char esc_user[128], out[512];
			fg_json_escape(snap.username, esc_user, sizeof(esc_user));
			snprintf(out, sizeof(out),
			         "{\"account\":{\"id\":\"%s\",\"display_name\":\"%s\",\"username\":\"%s\",\"is_anonymous\":%s}}",
			         pr.account_id, esc_name, esc_user, snap.is_anonymous ? "true" : "false");
			fg_http_resp_set_json(resp, 200, out);
			return 1;
		}

		char skins_json[2048];
		fg_append_skins_json(ctx, pr.account_id, snap.selected_skin_id, snap.selected_wing_id,
		                     skins_json, sizeof(skins_json));
		char out[4096];
		snprintf(out, sizeof(out),
		         "{\"player\":{\"id\":\"%s\",\"display_name\":\"%s\",\"cleared_level\":%d,"
		         "\"player_rank\":%d,\"endless_best\":%d,\"slot_machine_level\":%d,\"chest_progress\":%d},"
		         "\"wallet\":{\"gold\":{\"base\":%.17g,\"k_power\":%lld},"
		         "\"diamond\":{\"base\":%.17g,\"k_power\":%lld},"
		         "\"banana\":{\"base\":%.17g,\"k_power\":%lld}},"
		         "\"skins\":%s,\"active_run\":false}",
		         pr.account_id, esc_name, snap.cleared_level, snap.player_rank, snap.endless_best,
		         snap.slot_machine_level, snap.chest_progress, snap.gold_base, snap.gold_k,
		         snap.diamond_base, snap.diamond_k, snap.banana_base, snap.banana_k, skins_json);
		fg_http_resp_set_json(resp, 200, out);
		return 1;
	}

	if (strcmp(path, "/v2/wallet") == 0) {
		fg_player_snapshot snap;
		fg_load_snapshot(ctx, pr.account_id, pr.is_anonymous, &snap);
		char out[512];
		snprintf(out, sizeof(out),
		         "{\"gold\":{\"base\":%.17g,\"k_power\":%lld},"
		         "\"diamond\":{\"base\":%.17g,\"k_power\":%lld},"
		         "\"banana\":{\"base\":%.17g,\"k_power\":%lld}}",
		         snap.gold_base, snap.gold_k, snap.diamond_base, snap.diamond_k,
		         snap.banana_base, snap.banana_k);
		fg_http_resp_set_json(resp, 200, out);
		return 1;
	}
	if (strcmp(path, "/v2/inventory") == 0) {
		fg_http_resp_set_json(resp, 200, "{\"inventory\":[]}");
		return 1;
	}
	if (strcmp(path, "/v2/skins") == 0) {
		fg_player_snapshot snap;
		fg_load_snapshot(ctx, pr.account_id, pr.is_anonymous, &snap);
		char skins_json[2048];
		fg_append_skins_json(ctx, pr.account_id, snap.selected_skin_id, snap.selected_wing_id,
		                     skins_json, sizeof(skins_json));
		fg_http_resp_set_json(resp, 200, skins_json);
		return 1;
	}
	if (strcmp(path, "/v2/leaderboard/me") == 0) {
		char out[256];
		snprintf(out, sizeof(out), "{\"player_id\":\"%s\",\"score\":0,\"position\":0}", pr.account_id);
		fg_http_resp_set_json(resp, 200, out);
		return 1;
	}

	if (strcmp(path, "/v2/inventory/open") == 0) {
		if (strcmp(req->method, "POST") != 0) {
			fg_http_resp_add_header(resp, "Allow", "POST");
			write_err(resp, 405, "method_not_allowed", "Method not allowed");
			return 1;
		}
		const char *body = req->body ? (const char *)req->body : "";
		char cid[64] = "";
		char idem[160] = "";
		if (fg_json_get_string(body, req->body_len, "instance_id", cid, sizeof(cid)) != 0 ||
		    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0 ||
		    !fg_loot_valid_id(cid) || strlen(idem) < 8 || strlen(idem) > 128) {
			write_err(resp, 400, "invalid_request",
			          "instance_id and an idempotency_key of 8-128 characters are required");
			return 1;
		}

		pthread_rwlock_rdlock(&ctx->cfg_lock);
		if (!ctx->loot || !ctx->loot->loaded) {
			pthread_rwlock_unlock(&ctx->cfg_lock);
			write_err(resp, 503, "loot_unavailable", "Chest opening is temporarily unavailable");
			return 1;
		}
		const fg_loot_table *tbl = fg_loot_find_table(ctx->loot, cid);
		if (!tbl) {
			pthread_rwlock_unlock(&ctx->cfg_lock);
			write_err(resp, 409, "not_a_container", "That item cannot be opened");
			return 1;
		}
		uint8_t rbytes[8];
		if (fg_random_bytes(rbytes, sizeof(rbytes)) != 0) {
			pthread_rwlock_unlock(&ctx->cfg_lock);
			write_err(resp, 503, "unavailable", "CSPRNG unavailable");
			return 1;
		}
		uint64_t rv = 0;
		memcpy(&rv, rbytes, sizeof(rv));
		const fg_loot_reward *rw = fg_loot_draw(tbl, rv);
		if (!rw) {
			pthread_rwlock_unlock(&ctx->cfg_lock);
			write_err(resp, 503, "loot_unavailable", "No reward available");
			return 1;
		}
		char rev[128], cont[64], reward_id[64];
		int reward_qty = rw->quantity;
		snprintf(rev, sizeof(rev), "%s", ctx->loot->revision);
		snprintf(cont, sizeof(cont), "%s", tbl->container_id);
		snprintf(reward_id, sizeof(reward_id), "%s", rw->item_id);
		pthread_rwlock_unlock(&ctx->cfg_lock);

		// Verify & decrement owned chest in Postgres when PG is attached.
		if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params) {
			fg_pg_result r;
			memset(&r, 0, sizeof(r));
			const char *p[2] = { pr.account_id, cid };
			int qrc = ctx->env.pg->ops->exec_params(ctx->env.pg->impl,
			    "UPDATE inventory_items SET remaining_uses = remaining_uses - 1 "
			    "WHERE account_id = $1 AND instance_id = $2 AND remaining_uses > 0 RETURNING remaining_uses",
			    2, p, &r);
			size_t rows = r.row_count;
			fg_pg_result_free(&r);
			if (qrc != 0) {
				write_err(resp, 503, "unavailable", "Inventory update failed");
				return 1;
			}
			if (rows == 0) {
				write_err(resp, 409, "item_not_owned", "You do not own an openable copy of that item");
				return 1;
			}
		}

		char out[512];
		snprintf(out, sizeof(out),
		         "{\"revision\":\"%s\",\"container\":\"%s\",\"granted_items\":[{\"item_id\":\"%s\",\"quantity\":%d}]}",
		         rev, cont, reward_id, reward_qty);
		fg_http_resp_set_json(resp, 200, out);
		return 1;
	}

	if (strcmp(path, "/v2/runs/start") == 0) {
		if (strcmp(req->method, "POST") != 0) {
			fg_http_resp_add_header(resp, "Allow", "POST");
			write_err(resp, 405, "method_not_allowed", "Method not allowed");
			return 1;
		}
		handle_run_start(ctx, req, resp, &pr);
		return 1;
	}

	if (strncmp(path, "/v2/runs/", 9) == 0) {
		const char *rest = path + 9;
		const char *slash = strchr(rest, '/');
		if (slash && strcmp(slash, "/segments") == 0 && (size_t)(slash - rest) < 64) {
			if (strcmp(req->method, "POST") != 0) {
				fg_http_resp_add_header(resp, "Allow", "POST");
				write_err(resp, 405, "method_not_allowed", "Method not allowed");
				return 1;
			}
			char run_id[64];
			size_t rlen = (size_t)(slash - rest);
			memcpy(run_id, rest, rlen);
			run_id[rlen] = '\0';
			handle_run_segment(ctx, req, resp, &pr, run_id);
			return 1;
		}
	}

	write_err(resp, 404, "not_found", "Route not found");
	return 1;
}

int fg_on_http(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp) {
	return fg_on_http_internal(ctx, req, resp, false, NULL);
}
