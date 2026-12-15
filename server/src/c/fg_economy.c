/*
 * src/c/fg_economy.c - InfiniCoin arithmetic, wallet, inventory, skins/gatcha,
 * slot machine, endless/slot stats, and leaderboard endpoints.
 */
#include "internal.h"

#include <errno.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// ---- InfiniCoin arithmetic (mirrors server/internal/economy/store.go) ------------------------

bool fg_bignum_valid(fg_bignum v) {
	return isfinite(v.base) && v.base > 0.0 && v.base < 1000.0 && v.k_power >= 0;
}

fg_bignum fg_bignum_normalize(fg_bignum v) {
	if (!isfinite(v.base) || v.base <= 0.0) {
		return (fg_bignum){ 0.0, 0 };
	}
	while (v.base >= 1000.0) {
		v.base /= 1000.0;
		v.k_power++;
	}
	while (v.base < 1.0 && v.k_power > 0) {
		v.base *= 1000.0;
		v.k_power--;
	}
	return v;
}

static double scale_down(double val, long long powers) {
	if (powers > 4) return 0.0;
	if (powers <= 0) return val;
	return val / pow(1000.0, (double)powers);
}

int fg_bignum_cmp(fg_bignum l, fg_bignum r) {
	if (l.k_power < r.k_power) return -1;
	if (l.k_power > r.k_power) return 1;
	if (l.base < r.base) return -1;
	if (l.base > r.base) return 1;
	return 0;
}

fg_bignum fg_bignum_add(fg_bignum l, fg_bignum r) {
	if (l.k_power < r.k_power) {
		fg_bignum tmp = l;
		l = r;
		r = tmp;
	}
	return fg_bignum_normalize((fg_bignum){
		.base = l.base + scale_down(r.base, l.k_power - r.k_power),
		.k_power = l.k_power,
	});
}

int fg_bignum_sub(fg_bignum l, fg_bignum r, fg_bignum *out) {
	if (fg_bignum_cmp(l, r) < 0) return -1;
	if (l.k_power - r.k_power > 4) {
		*out = l;
		return 0;
	}
	*out = fg_bignum_normalize((fg_bignum){
		.base = l.base - scale_down(r.base, l.k_power - r.k_power),
		.k_power = l.k_power,
	});
	return 0;
}

fg_bignum fg_bignum_scale(fg_bignum v, double factor) {
	double val = v.base * factor * pow(1000.0, (double)v.k_power);
	return fg_bignum_normalize((fg_bignum){ val, 0 });
}

fg_bignum fg_gatcha_cost_for_owned(int owned_gorillas) {
	if (owned_gorillas < 0) owned_gorillas = 0;
	double val = pow(1.3, (double)owned_gorillas);
	return fg_bignum_normalize((fg_bignum){ val, 0 });
}

void fg_append_wallet_sb(const fg_wallet *w, fg_strbuf *sb) {
	fg_sb_appendf(sb,
	              "{\"gold\":{\"base\":%.17g,\"k_power\":%lld},"
	              "\"diamond\":{\"base\":%.17g,\"k_power\":%lld},"
	              "\"banana\":{\"base\":%.17g,\"k_power\":%lld}}",
	              w->gold.base, w->gold.k_power,
	              w->diamond.base, w->diamond.k_power,
	              w->banana.base, w->banana.k_power);
}

void fg_idempotency_key_hash_hex(const char *key, char hex_out[65]) {
	uint8_t dig[32];
	fg_sha256((const uint8_t *)(key ? key : ""), key ? strlen(key) : 0, dig);
	fg_hex_encode(dig, 32, hex_out);
}

static bool valid_idem_key(const char *key) {
	if (!key) return false;
	size_t n = strlen(key);
	return n >= 8 && n <= 128;
}

static int random_uniform(uint64_t bound, uint64_t *out) {
	if (bound == 0) return -1;
	uint64_t limit = UINT64_MAX - (UINT64_MAX % bound);
	for (;;) {
		uint8_t rb[8];
		if (fg_random_bytes(rb, sizeof(rb)) != 0) return -1;
		uint64_t v = 0;
		memcpy(&v, rb, sizeof(v));
		if (v < limit) {
			*out = v % bound;
			return 0;
		}
	}
}

static bool pg_has_table_support(fg_ctx *ctx) {
	return ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params;
}

static int read_receipt(fg_ctx *ctx, const char *acct_id, const char *scope,
                        const char *key_hex, char **out_json) {
	*out_json = NULL;
	if (!pg_has_table_support(ctx)) return 0;
	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[3] = { acct_id, scope, key_hex };
	int qrc = fg_pg_exec(ctx,
	    "SELECT response::text FROM idempotency_receipts "
	    "WHERE account_id = $1 AND scope = $2 AND key_hash = decode($3, 'hex') LIMIT 1",
	    3, p, &r);
	if (qrc != 0) {
		fg_pg_result_free(&r);
		return -1;
	}
	int found = 0;
	if (r.row_count > 0 && r.rows[0].col_count > 0 && r.rows[0].cols[0]) {
		*out_json = strdup(r.rows[0].cols[0]);
		found = *out_json ? 1 : -1;
	}
	fg_pg_result_free(&r);
	return found;
}

static int replay_raw_json(fg_http_resp *resp, const char *raw, size_t len) {
	char *copy = malloc(len + 1);
	if (!copy) return fg_write_err(resp, 500, "unavailable", "Out of memory");
	memcpy(copy, raw, len);
	copy[len] = '\0';
	fg_http_resp_set_json(resp, 200, copy);
	free(copy);
	return 1;
}

static int load_wallet_from_pg(fg_ctx *ctx, const char *acct_id, fg_wallet *w, int *jackpot_out) {
	memset(w, 0, sizeof(*w));
	w->gold.base = 101.0;
	w->diamond.base = 5.0;
	w->banana.base = 1.0;
	if (jackpot_out) *jackpot_out = 0;
	if (!pg_has_table_support(ctx)) return 0;

	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[1] = { acct_id };
	int qrc = fg_pg_exec(ctx,
	    "SELECT gold_base, gold_k_power, diamond_base, diamond_k_power, "
	    "banana_base, banana_k_power, slot_jackpot_remaining "
	    "FROM progress WHERE account_id = $1",
	    1, p, &r);
	if (qrc != 0) {
		fg_pg_result_free(&r);
		return -1;
	}
	if (r.row_count == 0 || r.rows[0].col_count < 6) {
		fg_pg_result_free(&r);
		return -2;
	}
	if (r.rows[0].cols[0]) w->gold.base = strtod(r.rows[0].cols[0], NULL);
	if (r.rows[0].cols[1]) w->gold.k_power = strtoll(r.rows[0].cols[1], NULL, 10);
	if (r.rows[0].cols[2]) w->diamond.base = strtod(r.rows[0].cols[2], NULL);
	if (r.rows[0].cols[3]) w->diamond.k_power = strtoll(r.rows[0].cols[3], NULL, 10);
	if (r.rows[0].cols[4]) w->banana.base = strtod(r.rows[0].cols[4], NULL);
	if (r.rows[0].cols[5]) w->banana.k_power = strtoll(r.rows[0].cols[5], NULL, 10);
	if (jackpot_out && r.rows[0].col_count >= 7 && r.rows[0].cols[6]) {
		*jackpot_out = atoi(r.rows[0].cols[6]);
	}
	fg_pg_result_free(&r);
	return 0;
}

static void reconcile_progress_entitlements(fg_ctx *ctx, const char *acct_id) {
	if (!pg_has_table_support(ctx)) return;
	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[1] = { acct_id };
	(void)fg_pg_exec(ctx,
	    "INSERT INTO skin_ownership (account_id, kind, item_id, level) "
	    "SELECT p.account_id, c.kind, c.item_id, 1 "
	    "FROM progress p CROSS JOIN skin_catalog c "
	    "WHERE p.account_id = $1 AND c.kind = 'gorilla' AND ("
	    "  c.get_way = 4 OR "
	    "  (c.get_way = 2 AND c.require_value <= p.cleared_level + 1) OR "
	    "  (c.get_way = 3 AND c.require_value <= p.endless_best)"
	    ") "
	    "ON CONFLICT (account_id, kind, item_id) DO UPDATE "
	    "SET level = GREATEST(skin_ownership.level, 1), updated_at = now() "
	    "WHERE skin_ownership.level < 1",
	    1, p, &r);
	fg_pg_result_free(&r);
}

void fg_append_skins_sb(fg_ctx *ctx, const char *acct_id, int sel_skin, int sel_wing, fg_strbuf *sb) {
	reconcile_progress_entitlements(ctx, acct_id);

	int owned_gorillas = 0;
	fg_pg_result sr;
	memset(&sr, 0, sizeof(sr));
	if (pg_has_table_support(ctx)) {
		const char *params[1] = { acct_id };
		if (fg_pg_exec(ctx,
		        "SELECT kind, item_id, level, candy FROM skin_ownership "
		        "WHERE account_id = $1 AND level > 0 ORDER BY kind ASC, item_id ASC",
		        1, params, &sr) == 0) {
			for (size_t i = 0; i < sr.row_count; i++) {
				if (sr.rows[i].col_count >= 1 && sr.rows[i].cols[0] &&
				    strcmp(sr.rows[i].cols[0], "gorilla") == 0) {
					owned_gorillas++;
				}
			}
		}
	}

	fg_bignum cost = fg_gatcha_cost_for_owned(owned_gorillas);
	fg_sb_appendf(sb,
	              "{\"selected_skin_id\":%d,\"selected_wing_id\":%d,"
	              "\"gatcha_cost\":{\"base\":%.17g,\"k_power\":%lld},\"owned\":[",
	              sel_skin, sel_wing, cost.base, cost.k_power);

	bool first = true;
	for (size_t i = 0; i < sr.row_count; i++) {
		if (sr.rows[i].col_count < 4) continue;
		const char *kind = sr.rows[i].cols[0] ? sr.rows[i].cols[0] : "gorilla";
		int item_id = sr.rows[i].cols[1] ? atoi(sr.rows[i].cols[1]) : 0;
		int lvl = sr.rows[i].cols[2] ? atoi(sr.rows[i].cols[2]) : 1;
		int candy = sr.rows[i].cols[3] ? atoi(sr.rows[i].cols[3]) : 0;
		if (!first) fg_sb_append(sb, ",");
		first = false;
		fg_sb_append(sb, "{\"kind\":");
		fg_sb_append_json_str(sb, kind);
		fg_sb_appendf(sb, ",\"item_id\":%d,\"level\":%d,\"candy\":%d}", item_id, lvl, candy);
	}
	fg_pg_result_free(&sr);
	fg_sb_append(sb, "]}");
}

static int build_skins_state_from_pg(fg_ctx *ctx, const char *acct_id, fg_strbuf *sb) {
	int sel_skin = 0, sel_wing = 0;
	if (pg_has_table_support(ctx)) {
		fg_pg_result r;
		memset(&r, 0, sizeof(r));
		const char *p[1] = { acct_id };
		if (fg_pg_exec(ctx,
		        "SELECT selected_skin_id, selected_wing_id FROM progress WHERE account_id = $1",
		        1, p, &r) == 0 && r.row_count > 0 && r.rows[0].col_count >= 2) {
			if (r.rows[0].cols[0]) sel_skin = atoi(r.rows[0].cols[0]);
			if (r.rows[0].cols[1]) sel_wing = atoi(r.rows[0].cols[1]);
		}
		fg_pg_result_free(&r);
	}
	fg_append_skins_sb(ctx, acct_id, sel_skin, sel_wing, sb);
	return sb->oom ? -1 : 0;
}

// ---- Query & Leaderboard ---------------------------------------------------------------------

typedef struct lb_query {
	char mode[32];
	bool has_class;
	int class_val;
	int limit;
	int offset;
} lb_query;

static int hex_val_q(char c) {
	if (c >= '0' && c <= '9') return c - '0';
	if (c >= 'a' && c <= 'f') return c - 'a' + 10;
	if (c >= 'A' && c <= 'F') return c - 'A' + 10;
	return -1;
}

static void url_decode_q(const char *in, size_t len, char *out, size_t cap) {
	size_t j = 0;
	for (size_t i = 0; i < len && j + 1 < cap; i++) {
		if (in[i] == '+') {
			out[j++] = ' ';
		} else if (in[i] == '%' && i + 2 < len) {
			int hi = hex_val_q(in[i + 1]);
			int lo = hex_val_q(in[i + 2]);
			if (hi >= 0 && lo >= 0) {
				out[j++] = (char)((hi << 4) | lo);
				i += 2;
				continue;
			}
			out[j++] = in[i];
		} else {
			out[j++] = in[i];
		}
	}
	out[j] = '\0';
}

static int parse_strict_int(const char *s, int *out) {
	if (!s || !*s) return -1;
	char *end = NULL;
	errno = 0;
	long v = strtol(s, &end, 10);
	if (errno != 0 || !end || *end != '\0' || v < INT32_MIN || v > INT32_MAX) return -1;
	*out = (int)v;
	return 0;
}

static int parse_lb_query(const char *q, lb_query *out, fg_http_resp *resp) {
	memset(out, 0, sizeof(*out));
	out->limit = 100;
	out->offset = 0;
	bool seen_mode = false, seen_class = false, seen_limit = false, seen_offset = false;

	if (q && *q) {
		const char *p = q;
		while (*p) {
			const char *amp = strchr(p, '&');
			size_t plen = amp ? (size_t)(amp - p) : strlen(p);
			if (plen > 0) {
				const char *eq = memchr(p, '=', plen);
				size_t klen = eq ? (size_t)(eq - p) : plen;
				const char *vptr = eq ? (eq + 1) : "";
				size_t vlen = eq ? (size_t)(p + plen - (eq + 1)) : 0;
				char key[32], val[64];
				url_decode_q(p, klen, key, sizeof(key));
				url_decode_q(vptr, vlen, val, sizeof(val));

				if (strcmp(key, "mode") == 0) {
					if (seen_mode) {
						fg_write_err(resp, 400, "invalid_pagination", "Use a single limit and offset");
						return -1;
					}
					seen_mode = true;
					snprintf(out->mode, sizeof(out->mode), "%.31s", val);
				} else if (strcmp(key, "class") == 0) {
					if (seen_class) {
						fg_write_err(resp, 400, "invalid_pagination", "Use a single limit and offset");
						return -1;
					}
					seen_class = true;
					out->has_class = true;
					if (parse_strict_int(val, &out->class_val) != 0) {
						fg_write_err(resp, 400, "invalid_board", "Invalid class");
						return -1;
					}
				} else if (strcmp(key, "limit") == 0) {
					if (seen_limit || parse_strict_int(val, &out->limit) != 0) {
						fg_write_err(resp, 400, "invalid_pagination", "limit must be 1 to 100; offset must be nonnegative");
						return -1;
					}
					seen_limit = true;
				} else if (strcmp(key, "offset") == 0) {
					if (seen_offset || parse_strict_int(val, &out->offset) != 0) {
						fg_write_err(resp, 400, "invalid_pagination", "limit must be 1 to 100; offset must be nonnegative");
						return -1;
					}
					seen_offset = true;
				} else {
					fg_write_err(resp, 400, "invalid_pagination", "Use a single limit and offset");
					return -1;
				}
			}
			if (!amp) break;
			p = amp + 1;
		}
	}

	if (out->limit < 1 || out->limit > 100 || out->offset < 0) {
		fg_write_err(resp, 400, "invalid_pagination", "limit must be 1 to 100; offset must be nonnegative");
		return -1;
	}
	if (out->mode[0] == '\0' || strcmp(out->mode, "level") == 0) {
		snprintf(out->mode, sizeof(out->mode), "level");
		if (out->has_class) {
			fg_write_err(resp, 400, "invalid_board", "mode must be level, endless, or slot; class is only valid for endless");
			return -1;
		}
	} else if (strcmp(out->mode, "endless") == 0) {
		if (out->has_class && (out->class_val < 0 || out->class_val > 100)) {
			fg_write_err(resp, 400, "invalid_board", "mode must be level, endless, or slot; class is only valid for endless");
			return -1;
		}
	} else if (strcmp(out->mode, "slot") == 0) {
		if (out->has_class) {
			fg_write_err(resp, 400, "invalid_board", "mode must be level, endless, or slot; class is only valid for endless");
			return -1;
		}
	} else {
		fg_write_err(resp, 400, "invalid_board", "mode must be level, endless, or slot; class is only valid for endless");
		return -1;
	}
	return 0;
}

static int query_leaderboard(fg_ctx *ctx, const lb_query *lq, const char *account_id,
                             fg_pg_result *out_res) {
	memset(out_res, 0, sizeof(*out_res));
	if (!pg_has_table_support(ctx)) return 0;

	const char *col = "p.cleared_level";
	if (strcmp(lq->mode, "endless") == 0) col = "p.endless_best";
	else if (strcmp(lq->mode, "slot") == 0) col = "p.slot_machine_level";

	char sql[512];
	snprintf(sql, sizeof(sql),
	         "WITH ranked AS ("
	         "  SELECT a.id::text AS account_id, a.display_name, %s AS score, "
	         "    row_number() OVER (ORDER BY %s DESC, a.id) AS position "
	         "  FROM accounts a JOIN progress p ON p.account_id = a.id "
	         "  WHERE a.disabled_at IS NULL AND %s > 0 "
	         "    AND ($1::int IS NULL OR p.player_rank = $1)"
	         ") "
	         "SELECT account_id, display_name, score, position FROM ranked "
	         "WHERE ($2::uuid IS NULL OR account_id = $2::text) "
	         "ORDER BY position LIMIT $3 OFFSET $4",
	         col, col, col);

	char class_buf[16], lim_buf[16], off_buf[16];
	snprintf(class_buf, sizeof(class_buf), "%d", lq->class_val);
	snprintf(lim_buf, sizeof(lim_buf), "%d", lq->limit);
	snprintf(off_buf, sizeof(off_buf), "%d", lq->offset);

	const char *p[4] = {
		lq->has_class ? class_buf : NULL,
		(account_id && *account_id) ? account_id : NULL,
		lim_buf,
		off_buf,
	};
	return fg_pg_exec(ctx, sql, 4, p, out_res);
}

static int handle_leaderboard(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp) {
	if (strcmp(req->method, "GET") != 0) {
		fg_http_resp_add_header(resp, "Allow", "GET");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	lb_query lq;
	if (parse_lb_query(req->query, &lq, resp) != 0) return 1;

	fg_pg_result r;
	if (query_leaderboard(ctx, &lq, NULL, &r) != 0) {
		fg_pg_result_free(&r);
		fg_write_err(resp, 503, "unavailable", "Leaderboard query failed");
		return 1;
	}

	fg_strbuf sb;
	fg_sb_init(&sb, 512);
	fg_sb_append(&sb, "{\"entries\":[");
	bool first = true;
	for (size_t i = 0; i < r.row_count; i++) {
		if (r.rows[i].col_count < 4) continue;
		const char *pid = r.rows[i].cols[0] ? r.rows[i].cols[0] : "";
		const char *dname = r.rows[i].cols[1] ? r.rows[i].cols[1] : "";
		long long sc = r.rows[i].cols[2] ? strtoll(r.rows[i].cols[2], NULL, 10) : 0;
		long long pos = r.rows[i].cols[3] ? strtoll(r.rows[i].cols[3], NULL, 10) : (long long)(i + 1);
		if (!first) fg_sb_append(&sb, ",");
		first = false;
		fg_sb_append(&sb, "{\"player_id\":");
		fg_sb_append_json_str(&sb, pid);
		fg_sb_append(&sb, ",\"display_name\":");
		fg_sb_append_json_str(&sb, dname);
		fg_sb_appendf(&sb, ",\"score\":%lld,\"position\":%lld}", sc, pos);
	}
	fg_pg_result_free(&r);
	fg_sb_append(&sb, "]}");
	fg_http_resp_set_json(resp, 200, sb.data);
	fg_sb_free(&sb);
	return 1;
}

static int handle_leaderboard_me(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "GET") != 0) {
		fg_http_resp_add_header(resp, "Allow", "GET");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	lb_query lq;
	if (parse_lb_query(req->query, &lq, resp) != 0) return 1;
	lq.limit = 1;
	lq.offset = 0;

	fg_pg_result r;
	if (query_leaderboard(ctx, &lq, pr->account_id, &r) != 0) {
		fg_pg_result_free(&r);
		fg_write_err(resp, 503, "unavailable", "Leaderboard query failed");
		return 1;
	}
	if (r.row_count == 0 || r.rows[0].col_count < 4) {
		fg_pg_result_free(&r);
		fg_http_resp_set_json(resp, 200, "{\"entry\":null}");
		return 1;
	}
	fg_strbuf sb;
	fg_sb_init(&sb, 256);
	fg_sb_append(&sb, "{\"entry\":{\"player_id\":");
	fg_sb_append_json_str(&sb, r.rows[0].cols[0] ? r.rows[0].cols[0] : pr->account_id);
	fg_sb_append(&sb, ",\"display_name\":");
	fg_sb_append_json_str(&sb, r.rows[0].cols[1] ? r.rows[0].cols[1] : "");
	long long sc = r.rows[0].cols[2] ? strtoll(r.rows[0].cols[2], NULL, 10) : 0;
	long long pos = r.rows[0].cols[3] ? strtoll(r.rows[0].cols[3], NULL, 10) : 1;
	fg_sb_appendf(&sb, ",\"score\":%lld,\"position\":%lld}}", sc, pos);
	fg_pg_result_free(&r);
	fg_http_resp_set_json(resp, 200, sb.data);
	fg_sb_free(&sb);
	return 1;
}

// ---- Wallet endpoints ------------------------------------------------------------------------

static int handle_wallet_get(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "GET") != 0) {
		fg_http_resp_add_header(resp, "Allow", "GET");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	fg_wallet w;
	int rc = load_wallet_from_pg(ctx, pr->account_id, &w, NULL);
	if (rc == -1) {
		fg_write_err(resp, 503, "unavailable", "Could not read wallet");
		return 1;
	}
	if (rc == -2) {
		fg_write_err(resp, 404, "account_not_found", "Account not found");
		return 1;
	}
	fg_strbuf sb;
	fg_sb_init(&sb, 256);
	fg_append_wallet_sb(&w, &sb);
	fg_http_resp_set_json(resp, 200, sb.data);
	fg_sb_free(&sb);
	return 1;
}

static int handle_wallet_consume(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	char currency[32] = "", idem[160] = "";
	fg_bignum amt = { 0, 0 };
	int64_t kp = 0;
	if (fg_json_get_string(body, req->body_len, "currency", currency, sizeof(currency)) != 0 ||
	    fg_json_get_double(body, req->body_len, "base", &amt.base) != 0 ||
	    fg_json_get_int64(body, req->body_len, "k_power", &kp) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0) {
		fg_write_err(resp, 400, "invalid_json", "currency, base, k_power, and idempotency_key are required");
		return 1;
	}
	amt.k_power = kp;
	if (!valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_idempotency_key", "idempotency_key must be 8 to 128 characters");
		return 1;
	}
	if ((strcmp(currency, "gold") != 0 && strcmp(currency, "diamond") != 0 && strcmp(currency, "banana") != 0) ||
	    !fg_bignum_valid(amt)) {
		fg_write_err(resp, 400, "invalid_amount", "Currency amount must be positive and normalized");
		return 1;
	}

	char scope[48], key_hex[65];
	snprintf(scope, sizeof(scope), "wallet/%s", currency);
	fg_idempotency_key_hash_hex(idem, key_hex);

	fg_acct_lock(ctx, pr->account_id);

	char *stored = NULL;
	int rrc = read_receipt(ctx, pr->account_id, scope, key_hex, &stored);
	if (rrc < 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Receipt lookup failed");
		return 1;
	}
	if (rrc == 1 && stored) {
		size_t slen = strlen(stored);
		char prev_cur[32] = "";
		const char *vraw = NULL, *wraw = NULL;
		size_t vlen = 0, wlen = 0;
		double pb = 0;
		int64_t pk = -1;
		bool match = fg_json_get_string(stored, slen, "currency", prev_cur, sizeof(prev_cur)) == 0 &&
		             strcmp(prev_cur, currency) == 0 &&
		             fg_json_get_raw(stored, slen, "value", &vraw, &vlen) == 0 &&
		             fg_json_get_double(vraw, vlen, "base", &pb) == 0 &&
		             fg_json_get_int64(vraw, vlen, "k_power", &pk) == 0 &&
		             pb == amt.base && pk == amt.k_power;
		if (!match) {
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 409, "idempotency_conflict",
			             "That idempotency key was already used with a different operation");
			return 1;
		}
		if (fg_json_get_raw(stored, slen, "wallet", &wraw, &wlen) == 0) {
			fg_acct_unlock(ctx, pr->account_id);
			replay_raw_json(resp, wraw, wlen);
			free(stored);
			return 1;
		}
		free(stored);
	}

	fg_wallet w;
	int wrc = load_wallet_from_pg(ctx, pr->account_id, &w, NULL);
	if (wrc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, wrc == -2 ? 404 : 503,
		             wrc == -2 ? "account_not_found" : "unavailable",
		             wrc == -2 ? "Account not found" : "Database unavailable");
		return 1;
	}
	fg_bignum *target = (strcmp(currency, "gold") == 0) ? &w.gold
	                    : (strcmp(currency, "diamond") == 0 ? &w.diamond : &w.banana);
	fg_bignum next;
	if (fg_bignum_sub(*target, amt, &next) != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "insufficient_balance", "You do not have enough currency");
		return 1;
	}
	*target = next;

	fg_strbuf wsb, rsb;
	fg_sb_init(&wsb, 256);
	fg_append_wallet_sb(&w, &wsb);
	fg_sb_init(&rsb, 512);
	fg_sb_appendf(&rsb,
	              "{\"currency\":\"%s\",\"value\":{\"base\":%.17g,\"k_power\":%lld},\"wallet\":%s}",
	              currency, amt.base, amt.k_power, wsb.data);

	if (pg_has_table_support(ctx)) {
		char base_col[48], pow_col[48], base_str[64], pow_str[32], sql[512];
		snprintf(base_col, sizeof(base_col), "%s_base", currency);
		snprintf(pow_col, sizeof(pow_col), "%s_k_power", currency);
		snprintf(base_str, sizeof(base_str), "%.17g", next.base);
		snprintf(pow_str, sizeof(pow_str), "%lld", next.k_power);
		snprintf(sql, sizeof(sql),
		         "WITH upd AS ("
		         "  UPDATE progress SET %s = $2::double precision, %s = $3::bigint, updated_at = now() "
		         "  WHERE account_id = $1 RETURNING account_id"
		         ") "
		         "INSERT INTO idempotency_receipts (account_id, scope, key_hash, response) "
		         "SELECT account_id, $4, decode($5, 'hex'), $6::jsonb FROM upd",
		         base_col, pow_col);
		fg_pg_result ur;
		memset(&ur, 0, sizeof(ur));
		const char *up[6] = { pr->account_id, base_str, pow_str, scope, key_hex, rsb.data };
		int urc = fg_pg_exec(ctx, sql, 6, up, &ur);
		fg_pg_result_free(&ur);
		if (urc != 0) {
			fg_sb_free(&wsb);
			fg_sb_free(&rsb);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 503, "unavailable", "Wallet update failed");
			return 1;
		}
	}

	fg_acct_unlock(ctx, pr->account_id);
	fg_http_resp_set_json(resp, 200, wsb.data);
	fg_sb_free(&wsb);
	fg_sb_free(&rsb);
	return 1;
}

static int handle_wallet_banana_value(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	const char *val_raw = NULL;
	size_t val_len = 0;
	char idem[160] = "";
	fg_bignum amt = { 0, 0 };
	int64_t kp = 0;
	if (fg_json_get_raw(body, req->body_len, "value", &val_raw, &val_len) != 0 ||
	    fg_json_get_double(val_raw, val_len, "base", &amt.base) != 0 ||
	    fg_json_get_int64(val_raw, val_len, "k_power", &kp) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0) {
		fg_write_err(resp, 400, "invalid_amount", "Currency amount must be positive and normalized");
		return 1;
	}
	amt.k_power = kp;
	if (!fg_bignum_valid(amt) || !valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_amount", "Currency amount must be positive and normalized");
		return 1;
	}

	char key_hex[65];
	fg_idempotency_key_hash_hex(idem, key_hex);
	fg_acct_lock(ctx, pr->account_id);

	char *stored = NULL;
	int rrc = read_receipt(ctx, pr->account_id, "lottery/banana-value", key_hex, &stored);
	if (rrc < 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Receipt lookup failed");
		return 1;
	}
	if (rrc == 1 && stored) {
		size_t slen = strlen(stored);
		const char *vraw = NULL, *wraw = NULL;
		size_t vlen = 0, wlen = 0;
		double pb = 0;
		int64_t pk = -1;
		bool match = fg_json_get_raw(stored, slen, "value", &vraw, &vlen) == 0 &&
		             fg_json_get_double(vraw, vlen, "base", &pb) == 0 &&
		             fg_json_get_int64(vraw, vlen, "k_power", &pk) == 0 &&
		             pb == amt.base && pk == amt.k_power;
		if (!match) {
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 409, "idempotency_conflict",
			             "That idempotency key was already used with a different operation");
			return 1;
		}
		if (fg_json_get_raw(stored, slen, "wallet", &wraw, &wlen) == 0) {
			fg_strbuf out;
			fg_sb_init(&out, 320);
			fg_sb_append(&out, "{\"accepted\":true,\"wallet\":");
			fg_sb_append_n(&out, wraw, wlen);
			fg_sb_append(&out, "}");
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_http_resp_set_json(resp, 200, out.data);
			fg_sb_free(&out);
			return 1;
		}
		free(stored);
	}

	fg_wallet w;
	int wrc = load_wallet_from_pg(ctx, pr->account_id, &w, NULL);
	if (wrc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, wrc == -2 ? 404 : 503,
		             wrc == -2 ? "account_not_found" : "unavailable",
		             wrc == -2 ? "Account not found" : "Database unavailable");
		return 1;
	}
	w.banana = fg_bignum_add(w.banana, amt);

	fg_strbuf wsb, rsb, out;
	fg_sb_init(&wsb, 256);
	fg_append_wallet_sb(&w, &wsb);
	fg_sb_init(&rsb, 512);
	fg_sb_appendf(&rsb, "{\"value\":{\"base\":%.17g,\"k_power\":%lld},\"wallet\":%s}",
	              amt.base, amt.k_power, wsb.data);

	if (pg_has_table_support(ctx)) {
		char base_str[64], pow_str[32];
		snprintf(base_str, sizeof(base_str), "%.17g", w.banana.base);
		snprintf(pow_str, sizeof(pow_str), "%lld", w.banana.k_power);
		fg_pg_result ur;
		memset(&ur, 0, sizeof(ur));
		const char *up[5] = { pr->account_id, base_str, pow_str, key_hex, rsb.data };
		int urc = fg_pg_exec(ctx,
		    "WITH upd AS ("
		    "  UPDATE progress SET banana_base = $2::double precision, banana_k_power = $3::bigint, updated_at = now() "
		    "  WHERE account_id = $1 RETURNING account_id"
		    ") "
		    "INSERT INTO idempotency_receipts (account_id, scope, key_hash, response) "
		    "SELECT account_id, 'lottery/banana-value', decode($4, 'hex'), $5::jsonb FROM upd",
		    5, up, &ur);
		fg_pg_result_free(&ur);
		if (urc != 0) {
			fg_sb_free(&wsb);
			fg_sb_free(&rsb);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 503, "unavailable", "Banana value update failed");
			return 1;
		}
	}

	fg_sb_init(&out, 320);
	fg_sb_appendf(&out, "{\"accepted\":true,\"wallet\":%s}", wsb.data);
	fg_acct_unlock(ctx, pr->account_id);
	fg_http_resp_set_json(resp, 200, out.data);
	fg_sb_free(&out);
	fg_sb_free(&wsb);
	fg_sb_free(&rsb);
	return 1;
}

static int handle_runs_bananas(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	int64_t bananas = 0;
	char idem[160] = "";
	if (fg_json_get_int64(body, req->body_len, "bananas", &bananas) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0 ||
	    bananas <= 0 || bananas > 100000 || !valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_request", "bananas must be 1-100000 and idempotency_key must be 8-128 characters");
		return 1;
	}

	char key_hex[65];
	fg_idempotency_key_hash_hex(idem, key_hex);
	fg_acct_lock(ctx, pr->account_id);

	char *stored = NULL;
	int rrc = read_receipt(ctx, pr->account_id, "run/bananas", key_hex, &stored);
	if (rrc < 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Receipt lookup failed");
		return 1;
	}
	if (rrc == 1 && stored) {
		size_t slen = strlen(stored);
		int64_t prev_cnt = -1;
		const char *wraw = NULL;
		size_t wlen = 0;
		if (fg_json_get_int64(stored, slen, "count", &prev_cnt) != 0 || prev_cnt != bananas) {
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 409, "idempotency_conflict",
			             "That idempotency key was already used with a different operation");
			return 1;
		}
		if (fg_json_get_raw(stored, slen, "wallet", &wraw, &wlen) == 0) {
			fg_strbuf out;
			fg_sb_init(&out, 320);
			fg_sb_append(&out, "{\"accepted\":true,\"wallet\":");
			fg_sb_append_n(&out, wraw, wlen);
			fg_sb_append(&out, "}");
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_http_resp_set_json(resp, 200, out.data);
			fg_sb_free(&out);
			return 1;
		}
		free(stored);
	}

	fg_wallet w;
	int wrc = load_wallet_from_pg(ctx, pr->account_id, &w, NULL);
	if (wrc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, wrc == -2 ? 404 : 503,
		             wrc == -2 ? "account_not_found" : "unavailable",
		             wrc == -2 ? "Account not found" : "Database unavailable");
		return 1;
	}

	double boost = 0.0;
	if (pg_has_table_support(ctx)) {
		fg_pg_result br;
		memset(&br, 0, sizeof(br));
		const char *bp[1] = { pr->account_id };
		if (fg_pg_exec(ctx,
		        "SELECT (c.ability_power * o.level + 100) * 0.01 "
		        "FROM progress p "
		        "JOIN skin_catalog c ON c.kind = 'gorilla' AND c.item_id = p.selected_skin_id "
		        "JOIN skin_ownership o ON o.account_id = p.account_id AND o.kind = 'gorilla' AND o.item_id = p.selected_skin_id "
		        "WHERE p.account_id = $1 AND c.ability_type = 3",
		        1, bp, &br) == 0 && br.row_count > 0 && br.rows[0].col_count > 0 && br.rows[0].cols[0]) {
			double bv = strtod(br.rows[0].cols[0], NULL);
			if (isfinite(bv) && bv > 0.0) boost = bv;
		}
		fg_pg_result_free(&br);
	}

	fg_bignum gain = fg_bignum_normalize((fg_bignum){
		.base = w.banana.base * (double)bananas * (1.0 + boost),
		.k_power = w.banana.k_power,
	});
	if (gain.base > 0.0) w.gold = fg_bignum_add(w.gold, gain);

	fg_strbuf wsb, rsb, out;
	fg_sb_init(&wsb, 256);
	fg_append_wallet_sb(&w, &wsb);
	fg_sb_init(&rsb, 512);
	fg_sb_appendf(&rsb, "{\"count\":%lld,\"wallet\":%s}", (long long)bananas, wsb.data);

	if (pg_has_table_support(ctx)) {
		char base_str[64], pow_str[32];
		snprintf(base_str, sizeof(base_str), "%.17g", w.gold.base);
		snprintf(pow_str, sizeof(pow_str), "%lld", w.gold.k_power);
		fg_pg_result ur;
		memset(&ur, 0, sizeof(ur));
		const char *up[5] = { pr->account_id, base_str, pow_str, key_hex, rsb.data };
		int urc = fg_pg_exec(ctx,
		    "WITH upd AS ("
		    "  UPDATE progress SET gold_base = $2::double precision, gold_k_power = $3::bigint, updated_at = now() "
		    "  WHERE account_id = $1 RETURNING account_id"
		    ") "
		    "INSERT INTO idempotency_receipts (account_id, scope, key_hash, response) "
		    "SELECT account_id, 'run/bananas', decode($4, 'hex'), $5::jsonb FROM upd",
		    5, up, &ur);
		fg_pg_result_free(&ur);
		if (urc != 0) {
			fg_sb_free(&wsb);
			fg_sb_free(&rsb);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 503, "unavailable", "Banana pickup settlement failed");
			return 1;
		}
	}

	fg_sb_init(&out, 320);
	fg_sb_appendf(&out, "{\"accepted\":true,\"wallet\":%s}", wsb.data);
	fg_acct_unlock(ctx, pr->account_id);
	fg_http_resp_set_json(resp, 200, out.data);
	fg_sb_free(&out);
	fg_sb_free(&wsb);
	fg_sb_free(&rsb);
	return 1;
}

// ---- Inventory endpoints ---------------------------------------------------------------------

static void append_inventory_list_sb(fg_ctx *ctx, const char *acct_id, fg_strbuf *sb) {
	fg_sb_append(sb, "[");
	if (pg_has_table_support(ctx)) {
		fg_pg_result r;
		memset(&r, 0, sizeof(r));
		const char *p[1] = { acct_id };
		if (fg_pg_exec(ctx,
		        "SELECT item_id, instance_id, remaining_uses FROM inventory_items "
		        "WHERE account_id = $1 AND remaining_uses > 0 ORDER BY instance_id",
		        1, p, &r) == 0) {
			bool first = true;
			for (size_t i = 0; i < r.row_count; i++) {
				if (r.rows[i].col_count < 3 || !r.rows[i].cols[0] || !r.rows[i].cols[1]) continue;
				int uses = r.rows[i].cols[2] ? atoi(r.rows[i].cols[2]) : 0;
				if (!first) fg_sb_append(sb, ",");
				first = false;
				fg_sb_append(sb, "{\"item_id\":");
				fg_sb_append_json_str(sb, r.rows[i].cols[0]);
				fg_sb_append(sb, ",\"instance_id\":");
				fg_sb_append_json_str(sb, r.rows[i].cols[1]);
				fg_sb_appendf(sb, ",\"remaining_uses\":%d}", uses);
			}
		}
		fg_pg_result_free(&r);
	}
	fg_sb_append(sb, "]");
}

static int handle_inventory_get(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "GET") != 0) {
		fg_http_resp_add_header(resp, "Allow", "GET");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	fg_strbuf sb;
	fg_sb_init(&sb, 256);
	fg_sb_append(&sb, "{\"inventory\":");
	append_inventory_list_sb(ctx, pr->account_id, &sb);
	fg_sb_append(&sb, "}");
	fg_http_resp_set_json(resp, 200, sb.data);
	fg_sb_free(&sb);
	return 1;
}

static int handle_inventory_consume(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	char inst_id[160] = "", idem[160] = "";
	if (fg_json_get_string(body, req->body_len, "instance_id", inst_id, sizeof(inst_id)) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0 ||
	    !fg_loot_valid_id(inst_id) || !valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_request",
		             "instance_id and an idempotency_key of 8-128 characters are required");
		return 1;
	}
	if (!pg_has_table_support(ctx)) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	char key_hex[65];
	fg_idempotency_key_hash_hex(idem, key_hex);
	fg_acct_lock(ctx, pr->account_id);

	char *stored = NULL;
	int rrc = read_receipt(ctx, pr->account_id, "inventory/consume", key_hex, &stored);
	if (rrc < 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Receipt lookup failed");
		return 1;
	}
	if (rrc == 1 && stored) {
		size_t slen = strlen(stored);
		char prev_id[160] = "";
		const char *rep_raw = NULL;
		size_t rep_len = 0;
		if (fg_json_get_string(stored, slen, "instance_id", prev_id, sizeof(prev_id)) != 0 ||
		    strcmp(prev_id, inst_id) != 0) {
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 409, "idempotency_conflict",
			             "That idempotency key was already used with a different request");
			return 1;
		}
		if (fg_json_get_raw(stored, slen, "reply", &rep_raw, &rep_len) == 0) {
			fg_acct_unlock(ctx, pr->account_id);
			replay_raw_json(resp, rep_raw, rep_len);
			free(stored);
			return 1;
		}
		free(stored);
	}

	fg_pg_result ir;
	memset(&ir, 0, sizeof(ir));
	const char *ip[2] = { pr->account_id, inst_id };
	int irc = fg_pg_exec(ctx,
	    "SELECT item_id, remaining_uses FROM inventory_items WHERE account_id = $1 AND instance_id = $2",
	    2, ip, &ir);
	if (irc != 0) {
		fg_pg_result_free(&ir);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Inventory lookup failed");
		return 1;
	}
	if (ir.row_count == 0 || ir.rows[0].col_count < 2 || !ir.rows[0].cols[0]) {
		fg_pg_result_free(&ir);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "item_not_owned", "You do not own an openable copy of that item");
		return 1;
	}
	char item_id[160] = "";
	snprintf(item_id, sizeof(item_id), "%s", ir.rows[0].cols[0]);
	int rem = ir.rows[0].cols[1] ? atoi(ir.rows[0].cols[1]) : 0;
	fg_pg_result_free(&ir);
	if (rem < 1) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "item_not_owned", "You do not own an openable copy of that item");
		return 1;
	}

	const char *currency = NULL;
	if (strcmp(item_id, "gold_x2") == 0) currency = "gold";
	else if (strcmp(item_id, "diamond_x2") == 0) currency = "diamond";
	else {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "loot_unavailable", "Consumption rules for this item are unavailable");
		return 1;
	}

	fg_wallet w;
	int wrc = load_wallet_from_pg(ctx, pr->account_id, &w, NULL);
	if (wrc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, wrc == -2 ? 404 : 503,
		             wrc == -2 ? "account_not_found" : "unavailable",
		             wrc == -2 ? "Account not found" : "Database unavailable");
		return 1;
	}
	fg_bignum *cur = (strcmp(currency, "gold") == 0) ? &w.gold : &w.diamond;
	*cur = fg_bignum_add(*cur, *cur);
	int new_rem = rem - 1;

	fg_strbuf wsb, repsb, rsb;
	fg_sb_init(&wsb, 256);
	fg_append_wallet_sb(&w, &wsb);
	fg_sb_init(&repsb, 512);
	fg_sb_append(&repsb, "{\"consumed\":{\"item_id\":");
	fg_sb_append_json_str(&repsb, item_id);
	fg_sb_append(&repsb, ",\"instance_id\":");
	fg_sb_append_json_str(&repsb, inst_id);
	fg_sb_appendf(&repsb, ",\"remaining_uses\":%d},\"wallet\":%s}", new_rem, wsb.data);

	fg_sb_init(&rsb, 768);
	fg_sb_append(&rsb, "{\"instance_id\":");
	fg_sb_append_json_str(&rsb, inst_id);
	fg_sb_appendf(&rsb, ",\"reply\":%s}", repsb.data);

	char base_col[32], pow_col[32], base_str[64], pow_str[32], sql[640];
	snprintf(base_col, sizeof(base_col), "%s_base", currency);
	snprintf(pow_col, sizeof(pow_col), "%s_k_power", currency);
	snprintf(base_str, sizeof(base_str), "%.17g", cur->base);
	snprintf(pow_str, sizeof(pow_str), "%lld", cur->k_power);
	snprintf(sql, sizeof(sql),
	         "WITH item_upd AS ("
	         "  UPDATE inventory_items SET remaining_uses = remaining_uses - 1 "
	         "  WHERE account_id = $1 AND instance_id = $2 AND remaining_uses > 0 RETURNING account_id"
	         "), wal_upd AS ("
	         "  UPDATE progress SET %s = $3::double precision, %s = $4::bigint, updated_at = now() "
	         "  FROM item_upd WHERE progress.account_id = item_upd.account_id RETURNING progress.account_id"
	         ") "
	         "INSERT INTO idempotency_receipts (account_id, scope, key_hash, response) "
	         "SELECT account_id, 'inventory/consume', decode($5, 'hex'), $6::jsonb FROM wal_upd RETURNING account_id::text",
	         base_col, pow_col);

	fg_pg_result ur;
	memset(&ur, 0, sizeof(ur));
	const char *up[6] = { pr->account_id, inst_id, base_str, pow_str, key_hex, rsb.data };
	int urc = fg_pg_exec(ctx, sql, 6, up, &ur);
	size_t urows = ur.row_count;
	fg_pg_result_free(&ur);

	fg_sb_free(&wsb);
	fg_sb_free(&rsb);
	fg_acct_unlock(ctx, pr->account_id);

	if (urc != 0) {
		fg_sb_free(&repsb);
		fg_write_err(resp, 503, "unavailable", "Consume update failed");
		return 1;
	}
	if (urows == 0) {
		fg_sb_free(&repsb);
		fg_write_err(resp, 409, "item_not_owned", "You do not own an openable copy of that item");
		return 1;
	}
	fg_http_resp_set_json(resp, 200, repsb.data);
	fg_sb_free(&repsb);
	return 1;
}

static int handle_inventory_open(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	char cid[160] = "", key_inst[160] = "", idem[160] = "";
	if (fg_json_get_string(body, req->body_len, "instance_id", cid, sizeof(cid)) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0 ||
	    !fg_loot_valid_id(cid) || !valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_request",
		             "instance_id and an idempotency_key of 8-128 characters are required");
		return 1;
	}
	if (fg_json_get_string(body, req->body_len, "key_instance_id", key_inst, sizeof(key_inst)) == 0 &&
	    key_inst[0] && !fg_loot_valid_id(key_inst)) {
		fg_write_err(resp, 400, "invalid_request",
		             "instance_id and an idempotency_key of 8-128 characters are required");
		return 1;
	}

	char key_hex[65];
	fg_idempotency_key_hash_hex(idem, key_hex);
	fg_acct_lock(ctx, pr->account_id);

	char *stored = NULL;
	int rrc = read_receipt(ctx, pr->account_id, "inventory/open", key_hex, &stored);
	if (rrc < 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Receipt lookup failed");
		return 1;
	}
	if (rrc == 1 && stored) {
		size_t slen = strlen(stored);
		char prev_cid[160] = "", prev_kid[160] = "";
		const char *rep_raw = NULL;
		size_t rep_len = 0;
		fg_json_get_string(stored, slen, "instance_id", prev_cid, sizeof(prev_cid));
		fg_json_get_string(stored, slen, "key_instance_id", prev_kid, sizeof(prev_kid));
		if (strcmp(prev_cid, cid) != 0 || strcmp(prev_kid, key_inst) != 0) {
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 409, "idempotency_conflict",
			             "That idempotency key was already used with a different request");
			return 1;
		}
		if (fg_json_get_raw(stored, slen, "reply", &rep_raw, &rep_len) == 0) {
			fg_acct_unlock(ctx, pr->account_id);
			replay_raw_json(resp, rep_raw, rep_len);
			free(stored);
			return 1;
		}
		free(stored);
	}

	pthread_rwlock_rdlock(&ctx->cfg_lock);
	if (!ctx->loot || !ctx->loot->loaded) {
		pthread_rwlock_unlock(&ctx->cfg_lock);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "loot_unavailable", "Chest opening is temporarily unavailable");
		return 1;
	}
	const fg_loot_table *tbl = fg_loot_find_table(ctx->loot, cid);
	if (!tbl) {
		pthread_rwlock_unlock(&ctx->cfg_lock);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "not_a_container", "That item cannot be opened");
		return 1;
	}
	if (tbl->key_id[0] && (!key_inst[0] || strcmp(key_inst, cid) == 0)) {
		pthread_rwlock_unlock(&ctx->cfg_lock);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "key_not_owned", "That container needs a key you own");
		return 1;
	}
	if (!tbl->key_id[0] && key_inst[0]) {
		pthread_rwlock_unlock(&ctx->cfg_lock);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 400, "invalid_request", "This container does not accept a key");
		return 1;
	}

	uint8_t rbytes[8];
	if (fg_random_bytes(rbytes, sizeof(rbytes)) != 0) {
		pthread_rwlock_unlock(&ctx->cfg_lock);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "CSPRNG unavailable");
		return 1;
	}
	uint64_t rv = 0;
	memcpy(&rv, rbytes, sizeof(rv));
	const fg_loot_reward *rw = fg_loot_draw(tbl, rv);
	if (!rw) {
		pthread_rwlock_unlock(&ctx->cfg_lock);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "loot_unavailable", "No reward available");
		return 1;
	}
	char source[256], rev[128], cont[64], reward_id[64], req_key_id[64];
	int reward_qty = rw->quantity;
	snprintf(source, sizeof(source), "%s", ctx->loot->source);
	snprintf(rev, sizeof(rev), "%s", ctx->loot->revision);
	snprintf(cont, sizeof(cont), "%s", tbl->container_id);
	snprintf(reward_id, sizeof(reward_id), "%s", rw->item_id);
	snprintf(req_key_id, sizeof(req_key_id), "%s", tbl->key_id);
	pthread_rwlock_unlock(&ctx->cfg_lock);

	int container_rem = 0;
	int key_rem = 0;
	char granted_inst[96] = "";
	uint8_t inst_raw[16];
	if (fg_random_bytes(inst_raw, sizeof(inst_raw)) == 0) {
		fg_hex_encode(inst_raw, sizeof(inst_raw), granted_inst);
	} else {
		snprintf(granted_inst, sizeof(granted_inst), "%s_reward", cont);
	}

	if (pg_has_table_support(ctx)) {
		if (req_key_id[0]) {
			fg_pg_result kr;
			memset(&kr, 0, sizeof(kr));
			const char *kp[3] = { pr->account_id, key_inst, req_key_id };
			int krc = fg_pg_exec(ctx,
			    "UPDATE inventory_items SET remaining_uses = remaining_uses - 1 "
			    "WHERE account_id = $1 AND instance_id = $2 AND item_id = $3 AND remaining_uses > 0 "
			    "RETURNING remaining_uses",
			    3, kp, &kr);
			size_t krows = kr.row_count;
			if (krows > 0 && kr.rows[0].col_count > 0 && kr.rows[0].cols[0]) {
				key_rem = atoi(kr.rows[0].cols[0]);
			}
			fg_pg_result_free(&kr);
			if (krc != 0 || krows == 0) {
				fg_acct_unlock(ctx, pr->account_id);
				fg_write_err(resp, krc != 0 ? 503 : 409,
				             krc != 0 ? "unavailable" : "key_not_owned",
				             krc != 0 ? "Key check failed" : "That container needs a key you own");
				return 1;
			}
		}

		// Keep ($1=account_id, $2=cid) in UPDATE inventory_items for host mock compatibility.
		fg_pg_result r;
		memset(&r, 0, sizeof(r));
		const char *p[2] = { pr->account_id, cid };
		int qrc = fg_pg_exec(ctx,
		    "UPDATE inventory_items SET remaining_uses = remaining_uses - 1 "
		    "WHERE account_id = $1 AND instance_id = $2 AND remaining_uses > 0 RETURNING remaining_uses",
		    2, p, &r);
		size_t rows = r.row_count;
		if (rows > 0 && r.rows[0].col_count > 0 && r.rows[0].cols[0]) {
			container_rem = atoi(r.rows[0].cols[0]);
		}
		fg_pg_result_free(&r);
		if (qrc != 0) {
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 503, "unavailable", "Inventory update failed");
			return 1;
		}
		if (rows == 0) {
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 409, "item_not_owned", "You do not own an openable copy of that item");
			return 1;
		}

		// Grant reward into existing stack or new stack.
		fg_pg_result gr;
		memset(&gr, 0, sizeof(gr));
		char qty_buf[16];
		snprintf(qty_buf, sizeof(qty_buf), "%d", reward_qty);
		const char *gp[4] = { pr->account_id, reward_id, qty_buf, granted_inst };
		if (fg_pg_exec(ctx,
		        "UPDATE inventory_items SET remaining_uses = remaining_uses + $3::int "
		        "WHERE account_id = $1 AND instance_id = ("
		        "  SELECT instance_id FROM inventory_items WHERE account_id = $1 AND item_id = $2 "
		        "  ORDER BY instance_id LIMIT 1"
		        ") RETURNING instance_id",
		        3, gp, &gr) == 0 && gr.row_count > 0 && gr.rows[0].col_count > 0 && gr.rows[0].cols[0]) {
			snprintf(granted_inst, sizeof(granted_inst), "%s", gr.rows[0].cols[0]);
			fg_pg_result_free(&gr);
		} else {
			fg_pg_result_free(&gr);
			memset(&gr, 0, sizeof(gr));
			(void)fg_pg_exec(ctx,
			    "INSERT INTO inventory_items (account_id, instance_id, item_id, remaining_uses) "
			    "VALUES ($1, $4, $2, $3::int) ON CONFLICT DO NOTHING",
			    4, gp, &gr);
			fg_pg_result_free(&gr);
		}
	}

	fg_strbuf inv_sb, rep_sb, rec_sb;
	fg_sb_init(&inv_sb, 256);
	append_inventory_list_sb(ctx, pr->account_id, &inv_sb);

	fg_sb_init(&rep_sb, 768);
	fg_sb_append(&rep_sb, "{\"container\":{\"instance_id\":");
	fg_sb_append_json_str(&rep_sb, cont);
	fg_sb_appendf(&rep_sb, ",\"remaining_uses\":%d},", container_rem);
	if (req_key_id[0]) {
		fg_sb_append(&rep_sb, "\"key\":{\"instance_id\":");
		fg_sb_append_json_str(&rep_sb, key_inst);
		fg_sb_appendf(&rep_sb, ",\"remaining_uses\":%d},", key_rem);
	}
	fg_sb_append(&rep_sb, "\"granted_items\":[{\"item_id\":");
	fg_sb_append_json_str(&rep_sb, reward_id);
	fg_sb_append(&rep_sb, ",\"instance_id\":");
	fg_sb_append_json_str(&rep_sb, granted_inst);
	fg_sb_appendf(&rep_sb, ",\"remaining_uses\":%d}],\"inventory\":%s,\"source\":",
	              reward_qty, inv_sb.data);
	fg_sb_append_json_str(&rep_sb, source);
	fg_sb_append(&rep_sb, ",\"revision\":");
	fg_sb_append_json_str(&rep_sb, rev);
	fg_sb_append(&rep_sb, "}");

	if (pg_has_table_support(ctx)) {
		fg_sb_init(&rec_sb, 1024);
		fg_sb_append(&rec_sb, "{\"instance_id\":");
		fg_sb_append_json_str(&rec_sb, cid);
		fg_sb_append(&rec_sb, ",\"key_instance_id\":");
		fg_sb_append_json_str(&rec_sb, key_inst);
		fg_sb_appendf(&rec_sb, ",\"reply\":%s}", rep_sb.data);
		fg_pg_result rr;
		memset(&rr, 0, sizeof(rr));
		const char *rp[3] = { pr->account_id, key_hex, rec_sb.data };
		(void)fg_pg_exec(ctx,
		    "INSERT INTO idempotency_receipts (account_id, scope, key_hash, response) "
		    "VALUES ($1, 'inventory/open', decode($2, 'hex'), $3::jsonb) ON CONFLICT DO NOTHING",
		    3, rp, &rr);
		fg_pg_result_free(&rr);
		fg_sb_free(&rec_sb);
	}

	fg_sb_free(&inv_sb);
	fg_acct_unlock(ctx, pr->account_id);
	fg_http_resp_set_json(resp, 200, rep_sb.data);
	fg_sb_free(&rep_sb);
	return 1;
}

// ---- Skins & Gatcha endpoints ----------------------------------------------------------------

static int handle_skins_get(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "GET") != 0) {
		fg_http_resp_add_header(resp, "Allow", "GET");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	fg_strbuf ssb, out;
	fg_sb_init(&ssb, 512);
	if (build_skins_state_from_pg(ctx, pr->account_id, &ssb) != 0) {
		fg_sb_free(&ssb);
		fg_write_err(resp, 500, "unavailable", "Out of memory");
		return 1;
	}
	fg_sb_init(&out, ssb.len + 32);
	fg_sb_appendf(&out, "{\"skins\":%s}", ssb.data);
	fg_sb_free(&ssb);
	fg_http_resp_set_json(resp, 200, out.data);
	fg_sb_free(&out);
	return 1;
}

static int handle_skins_select(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	char kind[32] = "";
	int64_t item_id = 0;
	if (fg_json_get_string(body, req->body_len, "kind", kind, sizeof(kind)) != 0 ||
	    fg_json_get_int64(body, req->body_len, "item_id", &item_id) != 0 ||
	    (strcmp(kind, "gorilla") != 0 && strcmp(kind, "wing") != 0)) {
		fg_write_err(resp, 400, "invalid_gatcha_request", "kind must be gorilla or wing and item_id is required");
		return 1;
	}
	if (!pg_has_table_support(ctx)) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	fg_acct_lock(ctx, pr->account_id);
	reconcile_progress_entitlements(ctx, pr->account_id);

	char item_buf[32];
	snprintf(item_buf, sizeof(item_buf), "%lld", (long long)item_id);
	fg_pg_result or_res;
	memset(&or_res, 0, sizeof(or_res));
	const char *op[3] = { pr->account_id, kind, item_buf };
	int orc = fg_pg_exec(ctx,
	    "SELECT (level > 0) FROM skin_ownership WHERE account_id = $1 AND kind = $2 AND item_id = $3::int",
	    3, op, &or_res);
	bool owned = (orc == 0 && or_res.row_count > 0 && or_res.rows[0].col_count > 0 &&
	              or_res.rows[0].cols[0] &&
	              (or_res.rows[0].cols[0][0] == 't' || or_res.rows[0].cols[0][0] == '1'));
	fg_pg_result_free(&or_res);
	if (orc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Ownership lookup failed");
		return 1;
	}
	if (!owned) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "skin_not_owned", "That cosmetic is not owned");
		return 1;
	}

	const char *sql = (strcmp(kind, "wing") == 0)
	                  ? "UPDATE progress SET selected_wing_id = $2::int, updated_at = now() WHERE account_id = $1"
	                  : "UPDATE progress SET selected_skin_id = $2::int, updated_at = now() WHERE account_id = $1";
	fg_pg_result ur;
	memset(&ur, 0, sizeof(ur));
	const char *up[2] = { pr->account_id, item_buf };
	int urc = fg_pg_exec(ctx, sql, 2, up, &ur);
	fg_pg_result_free(&ur);
	if (urc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Could not select cosmetic");
		return 1;
	}

	fg_strbuf ssb, out;
	fg_sb_init(&ssb, 512);
	build_skins_state_from_pg(ctx, pr->account_id, &ssb);
	fg_acct_unlock(ctx, pr->account_id);
	fg_sb_init(&out, ssb.len + 32);
	fg_sb_appendf(&out, "{\"skins\":%s}", ssb.data);
	fg_sb_free(&ssb);
	fg_http_resp_set_json(resp, 200, out.data);
	fg_sb_free(&out);
	return 1;
}

static int handle_skins_claim(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	char kind[32] = "", source[32] = "";
	int64_t item_id = 0, val = 0;
	if (fg_json_get_string(body, req->body_len, "kind", kind, sizeof(kind)) != 0 ||
	    fg_json_get_int64(body, req->body_len, "item_id", &item_id) != 0 ||
	    fg_json_get_string(body, req->body_len, "source", source, sizeof(source)) != 0 ||
	    fg_json_get_int64(body, req->body_len, "value", &val) != 0 ||
	    strcmp(kind, "gorilla") != 0 || item_id < 1 || val < 0) {
		fg_write_err(resp, 400, "invalid_gatcha_request", "Invalid skin claim request");
		return 1;
	}
	if (!pg_has_table_support(ctx)) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	fg_acct_lock(ctx, pr->account_id);

	char item_buf[32];
	snprintf(item_buf, sizeof(item_buf), "%lld", (long long)item_id);
	fg_pg_result cr;
	memset(&cr, 0, sizeof(cr));
	const char *cp[3] = { pr->account_id, kind, item_buf };
	int crc = fg_pg_exec(ctx,
	    "SELECT c.get_way, c.require_value, p.cleared_level, p.endless_best "
	    "FROM skin_catalog c CROSS JOIN progress p "
	    "WHERE p.account_id = $1 AND c.kind = $2 AND c.item_id = $3::int",
	    3, cp, &cr);
	if (crc != 0) {
		fg_pg_result_free(&cr);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Claim eligibility lookup failed");
		return 1;
	}
	if (cr.row_count == 0 || cr.rows[0].col_count < 4) {
		fg_pg_result_free(&cr);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "skin_not_eligible", "That cosmetic's unlock requirement has not been met");
		return 1;
	}
	int get_way = cr.rows[0].cols[0] ? atoi(cr.rows[0].cols[0]) : -1;
	int req_val = cr.rows[0].cols[1] ? atoi(cr.rows[0].cols[1]) : 0;
	int cleared_lvl = cr.rows[0].cols[2] ? atoi(cr.rows[0].cols[2]) : 0;
	int endless_best = cr.rows[0].cols[3] ? atoi(cr.rows[0].cols[3]) : 0;
	fg_pg_result_free(&cr);

	bool eligible = (strcmp(source, "rewarded_ad") == 0 && get_way == 1) ||
	                (strcmp(source, "level") == 0 && get_way == 2 && req_val <= cleared_lvl + 1) ||
	                (strcmp(source, "score") == 0 && get_way == 3 && val >= req_val);
	if (!eligible) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "skin_not_eligible", "That cosmetic's unlock requirement has not been met");
		return 1;
	}

	if (get_way == 3 && val > endless_best) {
		char val_buf[32];
		snprintf(val_buf, sizeof(val_buf), "%lld", (long long)val);
		fg_pg_result pr_upd;
		memset(&pr_upd, 0, sizeof(pr_upd));
		const char *pp[2] = { pr->account_id, val_buf };
		(void)fg_pg_exec(ctx,
		    "UPDATE progress SET endless_best = GREATEST(endless_best, $2::int), updated_at = now() WHERE account_id = $1",
		    2, pp, &pr_upd);
		fg_pg_result_free(&pr_upd);
	}

	fg_pg_result ir;
	memset(&ir, 0, sizeof(ir));
	int irc = fg_pg_exec(ctx,
	    "INSERT INTO skin_ownership (account_id, kind, item_id, level) VALUES ($1, $2, $3::int, 1) "
	    "ON CONFLICT (account_id, kind, item_id) DO UPDATE "
	    "SET level = GREATEST(skin_ownership.level, 1), updated_at = now() WHERE skin_ownership.level < 1",
	    3, cp, &ir);
	fg_pg_result_free(&ir);
	if (irc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Could not claim cosmetic");
		return 1;
	}

	fg_strbuf ssb, out;
	fg_sb_init(&ssb, 512);
	build_skins_state_from_pg(ctx, pr->account_id, &ssb);
	fg_acct_unlock(ctx, pr->account_id);
	fg_sb_init(&out, ssb.len + 32);
	fg_sb_appendf(&out, "{\"skins\":%s}", ssb.data);
	fg_sb_free(&ssb);
	fg_http_resp_set_json(resp, 200, out.data);
	fg_sb_free(&out);
	return 1;
}

static int handle_skins_upgrade(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	int64_t item_id = -999;
	char idem[160] = "";
	if (fg_json_get_int64(body, req->body_len, "item_id", &item_id) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0 ||
	    item_id < -1 || !valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_gatcha_request", "item_id >= -1 and idempotency_key are required");
		return 1;
	}
	if (!pg_has_table_support(ctx)) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	char key_hex[65];
	fg_idempotency_key_hash_hex(idem, key_hex);
	fg_acct_lock(ctx, pr->account_id);

	char *stored = NULL;
	int rrc = read_receipt(ctx, pr->account_id, "skins/upgrade", key_hex, &stored);
	if (rrc < 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Receipt lookup failed");
		return 1;
	}
	if (rrc == 1 && stored) {
		size_t slen = strlen(stored);
		int64_t prev_id = -999;
		const char *rep_raw = NULL;
		size_t rep_len = 0;
		if (fg_json_get_int64(stored, slen, "item_id", &prev_id) != 0 || prev_id != item_id) {
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 409, "idempotency_conflict",
			             "That idempotency key was already used with a different upgrade");
			return 1;
		}
		if (fg_json_get_raw(stored, slen, "reply", &rep_raw, &rep_len) == 0) {
			fg_acct_unlock(ctx, pr->account_id);
			replay_raw_json(resp, rep_raw, rep_len);
			free(stored);
			return 1;
		}
		free(stored);
	}

	char item_buf[32];
	snprintf(item_buf, sizeof(item_buf), "%lld", (long long)item_id);
	fg_pg_result sr;
	memset(&sr, 0, sizeof(sr));
	const char *sp[2] = { pr->account_id, item_buf };
	int src = fg_pg_exec(ctx,
	    "SELECT level, candy FROM skin_ownership WHERE account_id = $1 AND kind = 'gorilla' AND item_id = $2::int",
	    2, sp, &sr);
	if (src != 0) {
		fg_pg_result_free(&sr);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Ownership lookup failed");
		return 1;
	}
	if (sr.row_count == 0 || sr.rows[0].col_count < 2) {
		fg_pg_result_free(&sr);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "skin_not_owned", "That cosmetic is not owned");
		return 1;
	}
	int level = sr.rows[0].cols[0] ? atoi(sr.rows[0].cols[0]) : 0;
	int candy = sr.rows[0].cols[1] ? atoi(sr.rows[0].cols[1]) : 0;
	fg_pg_result_free(&sr);

	if (level < 1) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "skin_not_owned", "That cosmetic is not owned");
		return 1;
	}
	if (level >= 100) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "max_skin_level", "That gorilla is already at maximum level");
		return 1;
	}
	int cost = level * level;
	if (candy < cost) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "insufficient_candy", "That gorilla does not have enough candy");
		return 1;
	}

	uint64_t roll = 0;
	if (random_uniform((uint64_t)(2 * level), &roll) != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "CSPRNG unavailable");
		return 1;
	}
	bool success = (roll < (uint64_t)(level + 1));
	int new_level = success ? (level + 1) : (level - 1);
	if (new_level < 1) new_level = 1;
	if (new_level > 100) new_level = 100;

	char nl_buf[16], cost_buf[16];
	snprintf(nl_buf, sizeof(nl_buf), "%d", new_level);
	snprintf(cost_buf, sizeof(cost_buf), "%d", cost);
	fg_pg_result ur;
	memset(&ur, 0, sizeof(ur));
	const char *up[4] = { pr->account_id, item_buf, nl_buf, cost_buf };
	int urc = fg_pg_exec(ctx,
	    "UPDATE skin_ownership SET level = $3::int, candy = candy - $4::int, updated_at = now() "
	    "WHERE account_id = $1 AND kind = 'gorilla' AND item_id = $2::int",
	    4, up, &ur);
	fg_pg_result_free(&ur);
	if (urc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Skin upgrade failed");
		return 1;
	}

	fg_strbuf ssb, repsb, recsb;
	fg_sb_init(&ssb, 512);
	build_skins_state_from_pg(ctx, pr->account_id, &ssb);

	fg_sb_init(&repsb, ssb.len + 128);
	fg_sb_appendf(&repsb, "{\"success\":%s,\"old_level\":%d,\"new_level\":%d,\"skins\":%s}",
	              success ? "true" : "false", level, new_level, ssb.data);

	fg_sb_init(&recsb, repsb.len + 64);
	fg_sb_appendf(&recsb, "{\"item_id\":%lld,\"reply\":%s}", (long long)item_id, repsb.data);
	fg_pg_result ir;
	memset(&ir, 0, sizeof(ir));
	const char *ip[3] = { pr->account_id, key_hex, recsb.data };
	(void)fg_pg_exec(ctx,
	    "INSERT INTO idempotency_receipts (account_id, scope, key_hash, response) "
	    "VALUES ($1, 'skins/upgrade', decode($2, 'hex'), $3::jsonb) ON CONFLICT DO NOTHING",
	    3, ip, &ir);
	fg_pg_result_free(&ir);

	fg_sb_free(&ssb);
	fg_sb_free(&recsb);
	fg_acct_unlock(ctx, pr->account_id);
	fg_http_resp_set_json(resp, 200, repsb.data);
	fg_sb_free(&repsb);
	return 1;
}

static int handle_gatcha_draw(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	int64_t count = 0;
	char idem[160] = "";
	if (fg_json_get_int64(body, req->body_len, "count", &count) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0 ||
	    count < 1 || count > 10 || !valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_gatcha_request",
		             "count must be 1-10 and idempotency_key must be 8-128 characters");
		return 1;
	}
	if (!pg_has_table_support(ctx)) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	char key_hex[65];
	fg_idempotency_key_hash_hex(idem, key_hex);
	fg_acct_lock(ctx, pr->account_id);

	char *stored = NULL;
	int rrc = read_receipt(ctx, pr->account_id, "gatcha/draw", key_hex, &stored);
	if (rrc < 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Receipt lookup failed");
		return 1;
	}
	if (rrc == 1 && stored) {
		size_t slen = strlen(stored);
		int64_t prev_cnt = -1;
		const char *rep_raw = NULL;
		size_t rep_len = 0;
		if (fg_json_get_int64(stored, slen, "count", &prev_cnt) != 0 || prev_cnt != count) {
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 409, "idempotency_conflict",
			             "That idempotency key was already used with a different draw");
			return 1;
		}
		if (fg_json_get_raw(stored, slen, "reply", &rep_raw, &rep_len) == 0) {
			fg_acct_unlock(ctx, pr->account_id);
			replay_raw_json(resp, rep_raw, rep_len);
			free(stored);
			return 1;
		}
		free(stored);
	}

	reconcile_progress_entitlements(ctx, pr->account_id);

	int owned_count = 0;
	fg_pg_result cr;
	memset(&cr, 0, sizeof(cr));
	const char *cp[1] = { pr->account_id };
	int crc = fg_pg_exec(ctx,
	    "SELECT count(*) FROM skin_ownership WHERE account_id = $1 AND kind = 'gorilla' AND level > 0",
	    1, cp, &cr);
	if (crc == 0 && cr.row_count > 0 && cr.rows[0].col_count > 0 && cr.rows[0].cols[0]) {
		owned_count = atoi(cr.rows[0].cols[0]);
	}
	fg_pg_result_free(&cr);
	if (crc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Ownership count failed");
		return 1;
	}

	fg_bignum cost = fg_gatcha_cost_for_owned(owned_count);
	cost.base *= (double)count;
	cost = fg_bignum_normalize(cost);

	fg_wallet w;
	int wrc = load_wallet_from_pg(ctx, pr->account_id, &w, NULL);
	if (wrc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, wrc == -2 ? 404 : 503,
		             wrc == -2 ? "account_not_found" : "unavailable",
		             wrc == -2 ? "Account not found" : "Database unavailable");
		return 1;
	}
	fg_bignum next_diamond;
	if (fg_bignum_sub(w.diamond, cost, &next_diamond) != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "insufficient_balance", "You do not have enough diamonds");
		return 1;
	}

	int gorillas[128], wings[128];
	size_t ngor = 0, nwng = 0;
	fg_pg_result gp, wp;
	memset(&gp, 0, sizeof(gp));
	memset(&wp, 0, sizeof(wp));
	if (fg_pg_exec(ctx, "SELECT item_id FROM skin_catalog WHERE kind = 'gorilla' AND get_way = 0 ORDER BY item_id",
	               0, NULL, &gp) == 0) {
		for (size_t i = 0; i < gp.row_count && ngor < 128; i++) {
			if (gp.rows[i].col_count > 0 && gp.rows[i].cols[0]) gorillas[ngor++] = atoi(gp.rows[i].cols[0]);
		}
	}
	fg_pg_result_free(&gp);
	if (fg_pg_exec(ctx, "SELECT item_id FROM skin_catalog WHERE kind = 'wing' AND item_id > 0 ORDER BY item_id",
	               0, NULL, &wp) == 0) {
		for (size_t i = 0; i < wp.row_count && nwng < 128; i++) {
			if (wp.rows[i].col_count > 0 && wp.rows[i].cols[0]) wings[nwng++] = atoi(wp.rows[i].cols[0]);
		}
	}
	fg_pg_result_free(&wp);
	if (ngor == 0 || nwng == 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "skin_catalog_unavailable", "Skin draw catalog is unavailable");
		return 1;
	}

	w.diamond = next_diamond;
	char db_str[64], dk_str[32];
	snprintf(db_str, sizeof(db_str), "%.17g", w.diamond.base);
	snprintf(dk_str, sizeof(dk_str), "%lld", w.diamond.k_power);
	fg_pg_result dur;
	memset(&dur, 0, sizeof(dur));
	const char *dup[3] = { pr->account_id, db_str, dk_str };
	int durc = fg_pg_exec(ctx,
	    "UPDATE progress SET diamond_base = $2::double precision, diamond_k_power = $3::bigint, updated_at = now() "
	    "WHERE account_id = $1",
	    3, dup, &dur);
	fg_pg_result_free(&dur);
	if (durc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Diamond debit failed");
		return 1;
	}

	typedef struct draw_res {
		bool is_new;
		int item_type;
		int item_id;
	} draw_res;
	draw_res results[10];
	for (int64_t i = 0; i < count; i++) {
		uint64_t flip = 0, pick = 0;
		if (random_uniform(2, &flip) != 0) {
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 503, "unavailable", "CSPRNG unavailable");
			return 1;
		}
		bool is_gor = (flip == 0);
		size_t plen = is_gor ? ngor : nwng;
		if (random_uniform((uint64_t)plen, &pick) != 0) {
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 503, "unavailable", "CSPRNG unavailable");
			return 1;
		}
		const char *kind = is_gor ? "gorilla" : "wing";
		int item_id = is_gor ? gorillas[pick] : wings[pick];
		char item_buf[32];
		snprintf(item_buf, sizeof(item_buf), "%d", item_id);

		fg_pg_result gr;
		memset(&gr, 0, sizeof(gr));
		const char *gargs[3] = { pr->account_id, kind, item_buf };
		int grc = fg_pg_exec(ctx,
		    "INSERT INTO skin_ownership (account_id, kind, item_id, level, candy) "
		    "VALUES ($1, $2, $3::int, 1, 0) "
		    "ON CONFLICT (account_id, kind, item_id) DO UPDATE "
		    "SET level = CASE WHEN skin_ownership.level <= 0 THEN 1 ELSE skin_ownership.level END, "
		    "    candy = CASE WHEN skin_ownership.level > 0 AND $2 = 'gorilla' THEN skin_ownership.candy + 2 ELSE skin_ownership.candy END, "
		    "    updated_at = now() "
		    "RETURNING (xmax = 0)",
		    3, gargs, &gr);
		bool is_new = false;
		if (grc == 0 && gr.row_count > 0 && gr.rows[0].col_count > 0 && gr.rows[0].cols[0]) {
			is_new = (gr.rows[0].cols[0][0] == 't' || gr.rows[0].cols[0][0] == '1');
		}
		fg_pg_result_free(&gr);

		results[i].is_new = is_new;
		results[i].item_type = is_gor ? 0 : 1;
		results[i].item_id = item_id;
	}

	fg_strbuf ssb, wsb, repsb, recsb;
	fg_sb_init(&ssb, 512);
	build_skins_state_from_pg(ctx, pr->account_id, &ssb);
	fg_sb_init(&wsb, 256);
	fg_append_wallet_sb(&w, &wsb);

	fg_sb_init(&repsb, ssb.len + wsb.len + 512);
	fg_sb_append(&repsb, "{\"results\":[");
	for (int64_t i = 0; i < count; i++) {
		if (i > 0) fg_sb_append(&repsb, ",");
		fg_sb_appendf(&repsb, "{\"is_new\":%s,\"item_type\":%d,\"item_id\":%d}",
		              results[i].is_new ? "true" : "false", results[i].item_type, results[i].item_id);
	}
	fg_sb_appendf(&repsb, "],\"skins\":%s,\"wallet\":%s}", ssb.data, wsb.data);

	fg_sb_init(&recsb, repsb.len + 64);
	fg_sb_appendf(&recsb, "{\"count\":%lld,\"reply\":%s}", (long long)count, repsb.data);
	fg_pg_result rr;
	memset(&rr, 0, sizeof(rr));
	const char *rp[3] = { pr->account_id, key_hex, recsb.data };
	(void)fg_pg_exec(ctx,
	    "INSERT INTO idempotency_receipts (account_id, scope, key_hash, response) "
	    "VALUES ($1, 'gatcha/draw', decode($2, 'hex'), $3::jsonb) ON CONFLICT DO NOTHING",
	    3, rp, &rr);
	fg_pg_result_free(&rr);

	fg_sb_free(&ssb);
	fg_sb_free(&wsb);
	fg_sb_free(&recsb);
	fg_acct_unlock(ctx, pr->account_id);
	fg_http_resp_set_json(resp, 200, repsb.data);
	fg_sb_free(&repsb);
	return 1;
}

// ---- Slot Machine & Stats endpoints ----------------------------------------------------------

typedef struct slot_symbol {
	int weight;
	const char *payout_type;
	double win2;
	double win3;
} slot_symbol;

static const slot_symbol SLOT_SYMBOLS[5] = {
	{ 1, "jackpot", 0.0, 1.0 },
	{ 2, "diamond", 0.2, 1.0 },
	{ 1, "gold",    2.0, 10.0 },
	{ 2, "banana",  0.1, 3.0 },
	{ 1, "diamond", 0.0, 5.0 },
};

static int slot_weighted_symbol(int *out) {
	uint64_t r = 0;
	if (random_uniform(7, &r) != 0) return -1;
	int v = (int)r;
	for (int i = 0; i < 5; i++) {
		v -= SLOT_SYMBOLS[i].weight;
		if (v < 0) {
			*out = i;
			return 0;
		}
	}
	*out = 4;
	return 0;
}

static int handle_slot_spin(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	int64_t grade = -1;
	char idem[160] = "";
	if (fg_json_get_int64(body, req->body_len, "grade", &grade) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0 ||
	    grade < 0 || grade > 100 || !valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_slot_request",
		             "grade must be 0-100 and idempotency_key must be 8-128 characters");
		return 1;
	}
	if (!pg_has_table_support(ctx)) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	char key_hex[65];
	fg_idempotency_key_hash_hex(idem, key_hex);
	fg_acct_lock(ctx, pr->account_id);

	char *stored = NULL;
	int rrc = read_receipt(ctx, pr->account_id, "slot/spin", key_hex, &stored);
	if (rrc < 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Receipt lookup failed");
		return 1;
	}
	if (rrc == 1 && stored) {
		size_t slen = strlen(stored);
		int64_t prev_grade = -1;
		const char *rep_raw = NULL;
		size_t rep_len = 0;
		if (fg_json_get_int64(stored, slen, "grade", &prev_grade) != 0 || prev_grade != grade) {
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 409, "idempotency_conflict",
			             "That idempotency key was already used with a different spin");
			return 1;
		}
		if (fg_json_get_raw(stored, slen, "reply", &rep_raw, &rep_len) == 0) {
			fg_acct_unlock(ctx, pr->account_id);
			replay_raw_json(resp, rep_raw, rep_len);
			free(stored);
			return 1;
		}
		free(stored);
	}

	fg_wallet w;
	int jackpot_rem = 0;
	int wrc = load_wallet_from_pg(ctx, pr->account_id, &w, &jackpot_rem);
	if (wrc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, wrc == -2 ? 404 : 503,
		             wrc == -2 ? "account_not_found" : "unavailable",
		             wrc == -2 ? "Account not found" : "Database unavailable");
		return 1;
	}

	fg_bignum spin_cost = fg_bignum_normalize((fg_bignum){ 5.0 * pow(10.0, (double)grade), 0 });
	fg_bignum next_gold;
	if (fg_bignum_sub(w.gold, spin_cost, &next_gold) != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 409, "insufficient_balance", "You do not have enough gold");
		return 1;
	}
	w.gold = next_gold;

	int reels[3] = { 0, 0, 0 };
	if (jackpot_rem > 0) {
		int idx = 0;
		for (;;) {
			if (slot_weighted_symbol(&idx) != 0) {
				fg_acct_unlock(ctx, pr->account_id);
				fg_write_err(resp, 503, "unavailable", "CSPRNG unavailable");
				return 1;
			}
			if (idx != 0) break;
		}
		reels[0] = reels[1] = reels[2] = idx;
		jackpot_rem--;
	} else {
		for (int i = 0; i < 3; i++) {
			if (slot_weighted_symbol(&reels[i]) != 0) {
				fg_acct_unlock(ctx, pr->account_id);
				fg_write_err(resp, 503, "unavailable", "CSPRNG unavailable");
				return 1;
			}
		}
	}

	int win_count = 0, sym_idx = -1;
	if (reels[0] == reels[1] && reels[1] == reels[2]) {
		win_count = 3;
		sym_idx = reels[1];
	} else if ((reels[0] == reels[1] || reels[1] == reels[2]) && reels[0] != reels[2]) {
		win_count = 2;
		sym_idx = reels[1];
	}

	const char *payout_type = NULL;
	fg_bignum payout = { 0.0, 0 };
	bool has_payout = false;

	if (win_count > 0) {
		const slot_symbol *sym = &SLOT_SYMBOLS[sym_idx];
		if (strcmp(sym->payout_type, "jackpot") == 0 && win_count == 3) {
			uint64_t jlen = 0;
			if (random_uniform(5, &jlen) != 0) {
				fg_acct_unlock(ctx, pr->account_id);
				fg_write_err(resp, 503, "unavailable", "CSPRNG unavailable");
				return 1;
			}
			jackpot_rem = (int)jlen + 3;
		} else {
			double factor = sym->win3;
			if (win_count == 2 && sym->win2 <= 0.0) factor = 0.0;
			if (factor > 0.0) {
				fg_bignum mult = fg_bignum_normalize((fg_bignum){
					5.0 * pow(10.0, (double)grade) * pow(0.95, (double)grade), 0
				});
				payout = fg_bignum_scale(mult, factor);
				payout_type = sym->payout_type;
				has_payout = true;
				if (strcmp(payout_type, "gold") == 0) w.gold = fg_bignum_add(w.gold, payout);
				else if (strcmp(payout_type, "diamond") == 0) w.diamond = fg_bignum_add(w.diamond, payout);
				else if (strcmp(payout_type, "banana") == 0) w.banana = fg_bignum_add(w.banana, payout);
			}
		}
	}

	fg_strbuf wsb, repsb, recsb;
	fg_sb_init(&wsb, 256);
	fg_append_wallet_sb(&w, &wsb);

	fg_sb_init(&repsb, 512);
	fg_sb_appendf(&repsb, "{\"reels\":[%d,%d,%d],\"win_count\":%d,",
	              reels[0], reels[1], reels[2], win_count);
	if (has_payout && payout_type) {
		fg_sb_appendf(&repsb,
		              "\"payout_type\":\"%s\",\"payout\":{\"base\":%.17g,\"k_power\":%lld},",
		              payout_type, payout.base, payout.k_power);
	}
	fg_sb_appendf(&repsb, "\"jackpot_remaining\":%d,\"wallet\":%s}", jackpot_rem, wsb.data);

	fg_sb_init(&recsb, repsb.len + 64);
	fg_sb_appendf(&recsb, "{\"grade\":%lld,\"reply\":%s}", (long long)grade, repsb.data);

	char gb[64], gk[32], db[64], dk[32], bb[64], bk[32], jr[16];
	snprintf(gb, sizeof(gb), "%.17g", w.gold.base);
	snprintf(gk, sizeof(gk), "%lld", w.gold.k_power);
	snprintf(db, sizeof(db), "%.17g", w.diamond.base);
	snprintf(dk, sizeof(dk), "%lld", w.diamond.k_power);
	snprintf(bb, sizeof(bb), "%.17g", w.banana.base);
	snprintf(bk, sizeof(bk), "%lld", w.banana.k_power);
	snprintf(jr, sizeof(jr), "%d", jackpot_rem);

	fg_pg_result ur;
	memset(&ur, 0, sizeof(ur));
	const char *up[10] = { pr->account_id, gb, gk, db, dk, bb, bk, jr, key_hex, recsb.data };
	int urc = fg_pg_exec(ctx,
	    "WITH upd AS ("
	    "  UPDATE progress SET gold_base = $2::double precision, gold_k_power = $3::bigint, "
	    "    diamond_base = $4::double precision, diamond_k_power = $5::bigint, "
	    "    banana_base = $6::double precision, banana_k_power = $7::bigint, "
	    "    slot_jackpot_remaining = $8::int, updated_at = now() "
	    "  WHERE account_id = $1 RETURNING account_id"
	    ") "
	    "INSERT INTO idempotency_receipts (account_id, scope, key_hash, response) "
	    "SELECT account_id, 'slot/spin', decode($9, 'hex'), $10::jsonb FROM upd",
	    10, up, &ur);
	fg_pg_result_free(&ur);

	fg_sb_free(&wsb);
	fg_sb_free(&recsb);
	fg_acct_unlock(ctx, pr->account_id);

	if (urc != 0) {
		fg_sb_free(&repsb);
		fg_write_err(resp, 503, "unavailable", "Slot spin update failed");
		return 1;
	}
	fg_http_resp_set_json(resp, 200, repsb.data);
	fg_sb_free(&repsb);
	return 1;
}

static int handle_slot_chest(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	int64_t rarity = -1;
	char idem[160] = "";
	if (fg_json_get_int64(body, req->body_len, "rarity", &rarity) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0 ||
	    rarity < 0 || rarity > 2 || !valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_slot_request",
		             "rarity must be 0-2 and idempotency_key must be 8-128 characters");
		return 1;
	}
	if (!pg_has_table_support(ctx)) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	char key_hex[65];
	fg_idempotency_key_hash_hex(idem, key_hex);
	fg_acct_lock(ctx, pr->account_id);

	char *stored = NULL;
	int rrc = read_receipt(ctx, pr->account_id, "slot/chest", key_hex, &stored);
	if (rrc < 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Receipt lookup failed");
		return 1;
	}
	if (rrc == 1 && stored) {
		size_t slen = strlen(stored);
		int64_t prev_r = -1;
		const char *rep_raw = NULL;
		size_t rep_len = 0;
		if (fg_json_get_int64(stored, slen, "rarity", &prev_r) != 0 || prev_r != rarity) {
			free(stored);
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 409, "idempotency_conflict",
			             "That idempotency key was already used with a different spin");
			return 1;
		}
		if (fg_json_get_raw(stored, slen, "reply", &rep_raw, &rep_len) == 0) {
			fg_acct_unlock(ctx, pr->account_id);
			replay_raw_json(resp, rep_raw, rep_len);
			free(stored);
			return 1;
		}
		free(stored);
	}

	fg_wallet w;
	int wrc = load_wallet_from_pg(ctx, pr->account_id, &w, NULL);
	if (wrc != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, wrc == -2 ? 404 : 503,
		             wrc == -2 ? "account_not_found" : "unavailable",
		             wrc == -2 ? "Account not found" : "Database unavailable");
		return 1;
	}

	uint64_t cnt = 0, jroll = 0, croll = 0;
	if (random_uniform(5, &cnt) != 0 || random_uniform(1000, &jroll) != 0 || random_uniform(10, &croll) != 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "CSPRNG unavailable");
		return 1;
	}
	double multiple = (double)(rarity * 5 + 1) + (double)cnt;
	fg_bignum payout = fg_bignum_scale(w.banana, multiple);
	uint64_t jchance = (uint64_t)((double)(rarity * rarity) * 0.1 * 1000.0);

	bool is_jackpot = (jroll < jchance);
	const char *payout_type = NULL;
	bool has_payout = false;

	if (!is_jackpot && payout.base > 0.0) {
		payout_type = (croll >= 3) ? "diamond" : "gold";
		has_payout = true;
		if (strcmp(payout_type, "diamond") == 0) w.diamond = fg_bignum_add(w.diamond, payout);
		else w.gold = fg_bignum_add(w.gold, payout);
	}

	fg_strbuf wsb, repsb, recsb;
	fg_sb_init(&wsb, 256);
	fg_append_wallet_sb(&w, &wsb);

	fg_sb_init(&repsb, 512);
	fg_sb_appendf(&repsb, "{\"rarity\":%lld,", (long long)rarity);
	if (has_payout && payout_type) {
		fg_sb_appendf(&repsb,
		              "\"payout_type\":\"%s\",\"payout\":{\"base\":%.17g,\"k_power\":%lld},",
		              payout_type, payout.base, payout.k_power);
	}
	fg_sb_appendf(&repsb, "\"jackpot\":%s,\"wallet\":%s}", is_jackpot ? "true" : "false", wsb.data);

	fg_sb_init(&recsb, repsb.len + 64);
	fg_sb_appendf(&recsb, "{\"rarity\":%lld,\"reply\":%s}", (long long)rarity, repsb.data);

	char gb[64], gk[32], db[64], dk[32];
	snprintf(gb, sizeof(gb), "%.17g", w.gold.base);
	snprintf(gk, sizeof(gk), "%lld", w.gold.k_power);
	snprintf(db, sizeof(db), "%.17g", w.diamond.base);
	snprintf(dk, sizeof(dk), "%lld", w.diamond.k_power);

	fg_pg_result ur;
	memset(&ur, 0, sizeof(ur));
	const char *up[7] = { pr->account_id, gb, gk, db, dk, key_hex, recsb.data };
	int urc = fg_pg_exec(ctx,
	    "WITH upd AS ("
	    "  UPDATE progress SET gold_base = $2::double precision, gold_k_power = $3::bigint, "
	    "    diamond_base = $4::double precision, diamond_k_power = $5::bigint, updated_at = now() "
	    "  WHERE account_id = $1 RETURNING account_id"
	    ") "
	    "INSERT INTO idempotency_receipts (account_id, scope, key_hash, response) "
	    "SELECT account_id, 'slot/chest', decode($6, 'hex'), $7::jsonb FROM upd",
	    7, up, &ur);
	fg_pg_result_free(&ur);

	fg_sb_free(&wsb);
	fg_sb_free(&recsb);
	fg_acct_unlock(ctx, pr->account_id);

	if (urc != 0) {
		fg_sb_free(&repsb);
		fg_write_err(resp, 503, "unavailable", "Slot chest update failed");
		return 1;
	}
	fg_http_resp_set_json(resp, 200, repsb.data);
	fg_sb_free(&repsb);
	return 1;
}

static int handle_stats_endless(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	int64_t score = -1;
	char idem[160] = "";
	if (fg_json_get_int64(body, req->body_len, "score", &score) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0 ||
	    score < 0 || !valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_score",
		             "score must be nonnegative and idempotency_key must be 8-128 characters");
		return 1;
	}
	if (!pg_has_table_support(ctx)) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	char key_hex[65];
	fg_idempotency_key_hash_hex(idem, key_hex);
	fg_acct_lock(ctx, pr->account_id);

	char *stored = NULL;
	int rrc = read_receipt(ctx, pr->account_id, "stats/endless", key_hex, &stored);
	if (rrc < 0) {
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Receipt lookup failed");
		return 1;
	}
	if (rrc == 1 && stored) {
		int64_t prev_score = -1;
		bool match = fg_json_get_int64(stored, strlen(stored), "score", &prev_score) == 0 && prev_score == score;
		free(stored);
		fg_acct_unlock(ctx, pr->account_id);
		if (!match) {
			fg_write_err(resp, 409, "idempotency_conflict",
			             "That idempotency key was already used with a different value");
			return 1;
		}
		fg_http_resp_set_json(resp, 200, "{\"accepted\":true,\"earned_chest\":null}");
		return 1;
	}

	fg_pg_result pr_res;
	memset(&pr_res, 0, sizeof(pr_res));
	const char *ap[1] = { pr->account_id };
	int prc = fg_pg_exec(ctx,
	    "SELECT endless_best, chest_progress FROM progress WHERE account_id = $1",
	    1, ap, &pr_res);
	if (prc != 0) {
		fg_pg_result_free(&pr_res);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 503, "unavailable", "Progress lookup failed");
		return 1;
	}
	if (pr_res.row_count == 0 || pr_res.rows[0].col_count < 2) {
		fg_pg_result_free(&pr_res);
		fg_acct_unlock(ctx, pr->account_id);
		fg_write_err(resp, 404, "account_not_found", "Account not found");
		return 1;
	}
	int cur_best = pr_res.rows[0].cols[0] ? atoi(pr_res.rows[0].cols[0]) : 0;
	fg_pg_result_free(&pr_res);

	bool granted_chest = false;
	char chest_inst[64] = "";
	int chest_uses = 0;

	if (score > cur_best) {
		char sc_buf[32];
		snprintf(sc_buf, sizeof(sc_buf), "%lld", (long long)score);
		fg_pg_result ur;
		memset(&ur, 0, sizeof(ur));
		const char *up[2] = { pr->account_id, sc_buf };
		int urc = fg_pg_exec(ctx,
		    "UPDATE progress SET endless_best = $2::int, chest_progress = (chest_progress + 1) % 5, updated_at = now() "
		    "WHERE account_id = $1 RETURNING chest_progress",
		    2, up, &ur);
		int next_cp = -1;
		if (urc == 0 && ur.row_count > 0 && ur.rows[0].col_count > 0 && ur.rows[0].cols[0]) {
			next_cp = atoi(ur.rows[0].cols[0]);
		}
		fg_pg_result_free(&ur);
		if (urc != 0) {
			fg_acct_unlock(ctx, pr->account_id);
			fg_write_err(resp, 503, "unavailable", "Endless score update failed");
			return 1;
		}
		if (next_cp == 0) {
			uint8_t iraw[16];
			if (fg_random_bytes(iraw, sizeof(iraw)) == 0) {
				fg_hex_encode(iraw, sizeof(iraw), chest_inst);
			} else {
				snprintf(chest_inst, sizeof(chest_inst), "chest_0_earned");
			}
			fg_pg_result cr;
			memset(&cr, 0, sizeof(cr));
			const char *cp[2] = { pr->account_id, chest_inst };
			if (fg_pg_exec(ctx,
			        "UPDATE inventory_items SET remaining_uses = remaining_uses + 1 "
			        "WHERE account_id = $1 AND instance_id = ("
			        "  SELECT instance_id FROM inventory_items WHERE account_id = $1 AND item_id = 'chest_0' "
			        "  ORDER BY instance_id LIMIT 1"
			        ") RETURNING instance_id, remaining_uses",
			        1, cp, &cr) == 0 && cr.row_count > 0 && cr.rows[0].col_count >= 2) {
				if (cr.rows[0].cols[0]) snprintf(chest_inst, sizeof(chest_inst), "%s", cr.rows[0].cols[0]);
				if (cr.rows[0].cols[1]) chest_uses = atoi(cr.rows[0].cols[1]);
				granted_chest = true;
				fg_pg_result_free(&cr);
			} else {
				fg_pg_result_free(&cr);
				memset(&cr, 0, sizeof(cr));
				if (fg_pg_exec(ctx,
				        "INSERT INTO inventory_items (account_id, instance_id, item_id, remaining_uses) "
				        "VALUES ($1, $2, 'chest_0', 1)",
				        2, cp, &cr) == 0) {
					chest_uses = 1;
					granted_chest = true;
				}
				fg_pg_result_free(&cr);
			}
		}
	}

	char rjson[64];
	snprintf(rjson, sizeof(rjson), "{\"score\":%lld}", (long long)score);
	fg_pg_result rr;
	memset(&rr, 0, sizeof(rr));
	const char *rp[3] = { pr->account_id, key_hex, rjson };
	(void)fg_pg_exec(ctx,
	    "INSERT INTO idempotency_receipts (account_id, scope, key_hash, response) "
	    "VALUES ($1, 'stats/endless', decode($2, 'hex'), $3::jsonb) ON CONFLICT DO NOTHING",
	    3, rp, &rr);
	fg_pg_result_free(&rr);

	fg_acct_unlock(ctx, pr->account_id);

	if (granted_chest) {
		char out[256];
		snprintf(out, sizeof(out),
		         "{\"accepted\":true,\"earned_chest\":{\"item_id\":\"chest_0\","
		         "\"instance_id\":\"%s\",\"remaining_uses\":%d}}",
		         chest_inst, chest_uses);
		fg_http_resp_set_json(resp, 200, out);
	} else {
		fg_http_resp_set_json(resp, 200, "{\"accepted\":true,\"earned_chest\":null}");
	}
	return 1;
}

static int handle_stats_slot(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "POST") != 0) {
		fg_http_resp_add_header(resp, "Allow", "POST");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	int64_t level = -1;
	char idem[160] = "";
	if (fg_json_get_int64(body, req->body_len, "level", &level) != 0 ||
	    fg_json_get_string(body, req->body_len, "idempotency_key", idem, sizeof(idem)) != 0 ||
	    level < 0 || level > 100 || !valid_idem_key(idem)) {
		fg_write_err(resp, 400, "invalid_slot_level",
		             "level must be 0-100 and idempotency_key must be 8-128 characters");
		return 1;
	}
	if (!pg_has_table_support(ctx)) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	char lvl_buf[16];
	snprintf(lvl_buf, sizeof(lvl_buf), "%lld", (long long)level);
	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[2] = { pr->account_id, lvl_buf };
	int qrc = fg_pg_exec(ctx,
	    "UPDATE progress SET slot_machine_level = GREATEST(slot_machine_level, $2::int), updated_at = now() "
	    "WHERE account_id = $1 RETURNING slot_machine_level",
	    2, p, &r);
	size_t rows = r.row_count;
	fg_pg_result_free(&r);
	if (qrc != 0) {
		fg_write_err(resp, 503, "unavailable", "Slot level update failed");
		return 1;
	}
	if (rows == 0) {
		fg_write_err(resp, 404, "account_not_found", "Account not found");
		return 1;
	}
	fg_http_resp_set_json(resp, 200, "{\"accepted\":true}");
	return 1;
}

int fg_economy_handle_public(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const char *path) {
	if (strcmp(path, "/v2/leaderboard") == 0) return handle_leaderboard(ctx, req, resp);
	return 0;
}

int fg_economy_handle_authed(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                             const char *path, const fg_principal *pr) {
	if (strcmp(path, "/v2/leaderboard/me") == 0) return handle_leaderboard_me(ctx, req, resp, pr);
	if (strcmp(path, "/v2/wallet") == 0) return handle_wallet_get(ctx, req, resp, pr);
	if (strcmp(path, "/v2/wallet/consume") == 0) return handle_wallet_consume(ctx, req, resp, pr);
	if (strcmp(path, "/v2/wallet/banana-value") == 0) return handle_wallet_banana_value(ctx, req, resp, pr);
	if (strcmp(path, "/v2/runs/bananas") == 0) return handle_runs_bananas(ctx, req, resp, pr);
	if (strcmp(path, "/v2/inventory") == 0) return handle_inventory_get(ctx, req, resp, pr);
	if (strcmp(path, "/v2/inventory/consume") == 0) return handle_inventory_consume(ctx, req, resp, pr);
	if (strcmp(path, "/v2/inventory/open") == 0) return handle_inventory_open(ctx, req, resp, pr);
	if (strcmp(path, "/v2/skins") == 0) return handle_skins_get(ctx, req, resp, pr);
	if (strcmp(path, "/v2/skins/select") == 0) return handle_skins_select(ctx, req, resp, pr);
	if (strcmp(path, "/v2/skins/claim") == 0) return handle_skins_claim(ctx, req, resp, pr);
	if (strcmp(path, "/v2/skins/upgrade") == 0) return handle_skins_upgrade(ctx, req, resp, pr);
	if (strcmp(path, "/v2/gatcha/draw") == 0) return handle_gatcha_draw(ctx, req, resp, pr);
	if (strcmp(path, "/v2/slot/spin") == 0) return handle_slot_spin(ctx, req, resp, pr);
	if (strcmp(path, "/v2/slot/chest") == 0) return handle_slot_chest(ctx, req, resp, pr);
	if (strcmp(path, "/v2/socket/stats/endless") == 0) return handle_stats_endless(ctx, req, resp, pr);
	if (strcmp(path, "/v2/socket/stats/slot") == 0) return handle_stats_slot(ctx, req, resp, pr);
	return 0;
}
