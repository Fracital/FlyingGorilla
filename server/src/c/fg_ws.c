/*
 * src/c/fg_ws.c - Hardened WebSocket gateway for /socket and /fg/socket supporting
 * fg.v2 binary framing (14-byte big-endian header) and fg.v1 JSON text framing,
 * single-pass bearer verification, fail-closed play locks, and full 64 KiB replies.
 */
#include "internal.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

int fg_ws_encode_binary_frame(uint8_t kind, uint32_t seq, const uint8_t *payload, size_t payload_len,
                              uint8_t *out, size_t out_cap, size_t *out_len) {
	if (!out || (!payload && payload_len > 0)) return -1;
	size_t total = FG_WS_BIN_HEADER_LEN + payload_len;
	if (total > FG_WS_MAX_FRAME_BYTES || total > out_cap) return -1;
	out[0] = 'F';
	out[1] = 'G';
	out[2] = FG_WS_BIN_VERSION;
	out[3] = kind;
	out[4] = 0;
	out[5] = 0;
	out[6] = (uint8_t)(seq >> 24);
	out[7] = (uint8_t)(seq >> 16);
	out[8] = (uint8_t)(seq >> 8);
	out[9] = (uint8_t)(seq);
	out[10] = (uint8_t)(payload_len >> 24);
	out[11] = (uint8_t)(payload_len >> 16);
	out[12] = (uint8_t)(payload_len >> 8);
	out[13] = (uint8_t)(payload_len);
	if (payload_len > 0) memcpy(out + FG_WS_BIN_HEADER_LEN, payload, payload_len);
	if (out_len) *out_len = total;
	return 0;
}

int fg_ws_decode_binary_frame(const uint8_t *frame, size_t frame_len, uint32_t *seq_out,
                              uint8_t *kind_out, const uint8_t **payload_out, size_t *payload_len_out) {
	if (!frame || frame_len < FG_WS_BIN_HEADER_LEN || frame_len > FG_WS_MAX_FRAME_BYTES) return -1;
	if (frame[0] != 'F' || frame[1] != 'G' || frame[2] != FG_WS_BIN_VERSION) return -2;
	if (frame[4] != 0 || frame[5] != 0) return -1;
	uint32_t seq = ((uint32_t)frame[6] << 24) | ((uint32_t)frame[7] << 16) |
	               ((uint32_t)frame[8] << 8) | (uint32_t)frame[9];
	uint32_t plen = ((uint32_t)frame[10] << 24) | ((uint32_t)frame[11] << 16) |
	                ((uint32_t)frame[12] << 8) | (uint32_t)frame[13];
	if ((size_t)plen != frame_len - FG_WS_BIN_HEADER_LEN) return -1;
	if (seq_out) *seq_out = seq;
	if (kind_out) *kind_out = frame[3];
	if (payload_out) *payload_out = frame + FG_WS_BIN_HEADER_LEN;
	if (payload_len_out) *payload_len_out = (size_t)plen;
	return 0;
}

typedef struct ws_route_entry {
	const char *op;
	const char *method;
	const char *path;
	bool auth;
} ws_route_entry;

static const ws_route_entry WS_ROUTES[] = {
	{ "config.get",             "GET",    "/v1/config",                false },
	{ "title.get",              "GET",    "/v1/title-data",            false },
	{ "auth.anonymous",         "POST",   "/v2/accounts/anonymous",    false },
	{ "auth.login",             "POST",   "/v2/auth/login",            false },
	{ "auth.passkey.begin",     "POST",   "/v2/auth/passkey/begin",    false },
	{ "auth.passkey",           "POST",   "/v2/auth/passkey",          false },
	{ "auth.refresh",           "POST",   "/v2/auth/refresh",          false },
	{ "auth.logout",            "POST",   "/v2/auth/logout",           true  },
	{ "auth.logout_all",        "POST",   "/v2/auth/logout-all",       true  },
	{ "account.get",            "GET",    "/v2/account",               true  },
	{ "account.update",         "PATCH",  "/v2/account",               true  },
	{ "account.delete",         "DELETE", "/v2/account",               true  },
	{ "account.username",       "PATCH",  "/v2/account/username",      true  },
	{ "account.claim",          "POST",   "/v2/account/claim",         true  },
	{ "account.password",       "POST",   "/v2/account/password",      true  },
	{ "account.passkey.begin",  "POST",   "/v2/account/passkeys/begin",  true  },
	{ "account.passkey.finish", "POST",   "/v2/account/passkeys/finish", true  },
	{ "account.passkeys",       "GET",    "/v2/account/passkeys",      true  },
	{ "account.link_device",    "POST",   "/v2/account/link-device",   true  },
	{ "account.sessions",       "GET",    "/v2/account/sessions",      true  },
	{ "state.get",              "GET",    "/v2/me",                    true  },
	{ "wallet.get",             "GET",    "/v2/wallet",                true  },
	{ "wallet.consume",         "POST",   "/v2/wallet/consume",        true  },
	{ "wallet.banana_value",    "POST",   "/v2/wallet/banana-value",   true  },
	{ "inventory.get",          "GET",    "/v2/inventory",             true  },
	{ "inventory.consume",      "POST",   "/v2/inventory/consume",     true  },
	{ "inventory.open",         "POST",   "/v2/inventory/open",        true  },
	{ "skins.get",              "GET",    "/v2/skins",                 true  },
	{ "skins.select",           "POST",   "/v2/skins/select",          true  },
	{ "skins.claim",            "POST",   "/v2/skins/claim",           true  },
	{ "skins.upgrade",          "POST",   "/v2/skins/upgrade",         true  },
	{ "gatcha.draw",            "POST",   "/v2/gatcha/draw",           true  },
	{ "slot.spin",              "POST",   "/v2/slot/spin",             true  },
	{ "slot.chest",             "POST",   "/v2/slot/chest",            true  },
	{ "stats.endless",          "POST",   "/v2/socket/stats/endless",  true  },
	{ "stats.slot",             "POST",   "/v2/socket/stats/slot",     true  },
	{ "run.bananas",            "POST",   "/v2/runs/bananas",          true  },
	{ "leaderboard.get",        "GET",    "/v2/leaderboard",           false },
	{ "leaderboard.self",       "GET",    "/v2/leaderboard/me",        true  },
	{ "run.start",              "POST",   "/v2/runs/start",            true  },
	{ NULL, NULL, NULL, false }
};

typedef struct ws_query_builder {
	fg_strbuf sb;
	bool has_mode;
} ws_query_builder;

static void url_append_escaped(fg_strbuf *sb, const char *s, size_t n) {
	static const char HEX[17] = "0123456789ABCDEF";
	for (size_t i = 0; i < n; i++) {
		unsigned char c = (unsigned char)s[i];
		if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
		    (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.' || c == '~') {
			fg_sb_append_n(sb, (const char *)&c, 1);
		} else {
			char esc[3] = { '%', HEX[(c >> 4) & 0x0Fu], HEX[c & 0x0Fu] };
			fg_sb_append_n(sb, esc, 3);
		}
	}
}

static int ws_query_iter_cb(const char *key, size_t klen, const char *val, size_t vlen, void *ud) {
	ws_query_builder *qb = (ws_query_builder *)ud;
	if (vlen == 0 || val[0] == '{' || val[0] == '[' || (vlen == 4 && memcmp(val, "null", 4) == 0)) {
		return -1;
	}
	char vbuf[256];
	size_t vout_len = 0;
	if (val[0] == '"') {
		if (fg_json_unquote_string(val, vlen, vbuf, sizeof(vbuf)) != 0) return -1;
		vout_len = strlen(vbuf);
	} else {
		if (vlen >= sizeof(vbuf)) return -1;
		memcpy(vbuf, val, vlen);
		vbuf[vlen] = '\0';
		vout_len = vlen;
	}
	if (klen == 4 && memcmp(key, "mode", 4) == 0 && vout_len > 0) qb->has_mode = true;
	if (qb->sb.len > 0) fg_sb_append_n(&qb->sb, "&", 1);
	url_append_escaped(&qb->sb, key, klen);
	fg_sb_append_n(&qb->sb, "=", 1);
	url_append_escaped(&qb->sb, vbuf, vout_len);
	return qb->sb.oom ? -1 : 0;
}

static bool is_playing_elsewhere(fg_ctx *ctx, const char *account_id, uint64_t conn_id) {
	if (!account_id || !*account_id) return false;
	pthread_mutex_lock(&ctx->ws_mu);
	bool elsewhere = false;
	for (size_t i = 0; i < FG_MAX_WS_PEERS; i++) {
		if (ctx->locks[i].in_use && strcmp(ctx->locks[i].account_id, account_id) == 0) {
			elsewhere = (ctx->locks[i].conn_id != conn_id);
			break;
		}
	}
	pthread_mutex_unlock(&ctx->ws_mu);
	return elsewhere;
}

static int send_ws_reply(fg_ws_conn *conn, bool is_v2, uint32_t seq, const char *id_str,
                         bool ok, const char *body_json, const char *err_code, const char *err_msg,
                         int err_status) {
	if (!conn || !conn->send) return -1;
	size_t blen = body_json ? strlen(body_json) : 0;
	size_t cap = FG_WS_BIN_HEADER_LEN + blen + 512;
	if (cap > FG_WS_MAX_FRAME_BYTES) cap = FG_WS_MAX_FRAME_BYTES;

	uint8_t *buf = malloc(cap);
	if (!buf) return -1;

	char esc_id[130], esc_code[64], esc_msg[256];
	fg_json_escape(id_str ? id_str : "", esc_id, sizeof(esc_id));
	fg_json_escape(err_code ? err_code : "error", esc_code, sizeof(esc_code));
	fg_json_escape(err_msg ? err_msg : "error", esc_msg, sizeof(esc_msg));

	char *payload = (char *)(buf + FG_WS_BIN_HEADER_LEN);
	size_t pay_cap = cap - FG_WS_BIN_HEADER_LEN;
	int n = 0;

	if (is_v2) {
		if (ok) {
			if (body_json && *body_json) n = snprintf(payload, pay_cap, "{\"ok\":true,\"body\":%s}", body_json);
			else n = snprintf(payload, pay_cap, "{\"ok\":true}");
		} else if (err_status > 0) {
			n = snprintf(payload, pay_cap,
			             "{\"ok\":false,\"error\":{\"code\":\"%s\",\"message\":\"%s\",\"status\":%d}}",
			             esc_code, esc_msg, err_status);
		} else {
			n = snprintf(payload, pay_cap, "{\"ok\":false,\"error\":{\"code\":\"%s\",\"message\":\"%s\"}}",
			             esc_code, esc_msg);
		}
		if (n <= 0 || (size_t)n >= pay_cap) {
			free(buf);
			return -1;
		}
		size_t flen = 0;
		buf[0] = 'F';
		buf[1] = 'G';
		buf[2] = FG_WS_BIN_VERSION;
		buf[3] = FG_WS_BIN_REPLY;
		buf[4] = 0;
		buf[5] = 0;
		buf[6] = (uint8_t)(seq >> 24);
		buf[7] = (uint8_t)(seq >> 16);
		buf[8] = (uint8_t)(seq >> 8);
		buf[9] = (uint8_t)(seq);
		buf[10] = (uint8_t)((uint32_t)n >> 24);
		buf[11] = (uint8_t)((uint32_t)n >> 16);
		buf[12] = (uint8_t)((uint32_t)n >> 8);
		buf[13] = (uint8_t)((uint32_t)n);
		flen = FG_WS_BIN_HEADER_LEN + (size_t)n;
		int rc = conn->send(conn, FG_WS_BINARY, buf, flen);
		free(buf);
		return rc;
	}

	if (ok) {
		if (body_json && *body_json) {
			n = snprintf(payload, pay_cap, "{\"v\":1,\"id\":\"%s\",\"ok\":true,\"body\":%s}", esc_id, body_json);
		} else {
			n = snprintf(payload, pay_cap, "{\"v\":1,\"id\":\"%s\",\"ok\":true}", esc_id);
		}
	} else if (err_status > 0) {
		n = snprintf(payload, pay_cap,
		             "{\"v\":1,\"id\":\"%s\",\"ok\":false,\"error\":{\"code\":\"%s\",\"message\":\"%s\",\"status\":%d}}",
		             esc_id, esc_code, esc_msg, err_status);
	} else {
		n = snprintf(payload, pay_cap,
		             "{\"v\":1,\"id\":\"%s\",\"ok\":false,\"error\":{\"code\":\"%s\",\"message\":\"%s\"}}",
		             esc_id, esc_code, esc_msg);
	}
	if (n <= 0 || (size_t)n >= pay_cap) {
		free(buf);
		return -1;
	}
	int rc = conn->send(conn, FG_WS_TEXT, (const uint8_t *)payload, (size_t)n);
	free(buf);
	return rc;
}

static int acquire_play_lock(fg_ctx *ctx, const char *account_id, uint64_t conn_id) {
	if (!account_id || !*account_id) return 0;
	pthread_mutex_lock(&ctx->ws_mu);
	size_t free_idx = FG_MAX_WS_PEERS;
	for (size_t i = 0; i < FG_MAX_WS_PEERS; i++) {
		if (ctx->locks[i].in_use) {
			if (strcmp(ctx->locks[i].account_id, account_id) == 0) {
				int same = (ctx->locks[i].conn_id == conn_id);
				pthread_mutex_unlock(&ctx->ws_mu);
				return same;
			}
		} else if (free_idx == FG_MAX_WS_PEERS) {
			free_idx = i;
		}
	}
	if (free_idx == FG_MAX_WS_PEERS) {
		// Fail closed when play-lock table is full.
		pthread_mutex_unlock(&ctx->ws_mu);
		return 0;
	}
	snprintf(ctx->locks[free_idx].account_id, sizeof(ctx->locks[free_idx].account_id), "%s", account_id);
	ctx->locks[free_idx].conn_id = conn_id;
	ctx->locks[free_idx].in_use = true;
	pthread_mutex_unlock(&ctx->ws_mu);
	return 1;
}

static void release_play_locks_for_conn(fg_ctx *ctx, uint64_t conn_id) {
	pthread_mutex_lock(&ctx->ws_mu);
	for (size_t i = 0; i < FG_MAX_WS_PEERS; i++) {
		if (ctx->locks[i].in_use && ctx->locks[i].conn_id == conn_id) {
			ctx->locks[i].in_use = false;
		}
	}
	pthread_mutex_unlock(&ctx->ws_mu);
}

static fg_ws_peer *find_peer_locked(fg_ctx *ctx, uint64_t conn_id) {
	for (size_t i = 0; i < FG_MAX_WS_PEERS; i++) {
		if (ctx->peers[i].in_use && ctx->peers[i].conn_id == conn_id) return &ctx->peers[i];
	}
	return NULL;
}

int fg_on_ws(fg_ctx *ctx, fg_ws_conn *conn, const fg_ws_frame *frame) {
	if (!ctx || !conn || !frame) return -1;
	const char *p = conn->path ? conn->path : "";
	if (strcmp(p, "/socket") != 0 && strcmp(p, "/fg/socket") != 0) return 0;

	const char *cip = (conn->client_ip && *conn->client_ip) ? conn->client_ip : "unknown";

	if (frame->opcode == FG_WS_OPEN) {
		if (fg_rate_limiter_is_banned(&ctx->limiter, cip)) {
			atomic_fetch_add_explicit(&ctx->banned_rejects, 1, memory_order_relaxed);
			if (conn->close) conn->close(conn, 1008, "ip_banned");
			return 1;
		}
		if (!fg_rate_limiter_allow(&ctx->limiter, cip, fg_now_ms(ctx))) {
			atomic_fetch_add_explicit(&ctx->rate_limited, 1, memory_order_relaxed);
			if (conn->close) conn->close(conn, 1013, "rate_limited");
			return 1;
		}
		pthread_mutex_lock(&ctx->ws_mu);
		bool added = false;
		for (size_t i = 0; i < FG_MAX_WS_PEERS; i++) {
			if (!ctx->peers[i].in_use) {
				memset(&ctx->peers[i], 0, sizeof(ctx->peers[i]));
				ctx->peers[i].in_use = true;
				ctx->peers[i].conn_id = conn->conn_id;
				ctx->peers[i].conn = conn;
				if (conn->bearer_token && *conn->bearer_token) {
					snprintf(ctx->peers[i].bearer, sizeof(ctx->peers[i].bearer), "%s", conn->bearer_token);
				}
				added = true;
				break;
			}
		}
		pthread_mutex_unlock(&ctx->ws_mu);
		if (!added && conn->close) conn->close(conn, 1013, "server_busy");
		return 1;
	}

	if (frame->opcode == FG_WS_PING) {
		if (conn->send) conn->send(conn, FG_WS_PONG, frame->data, frame->len);
		return 1;
	}

	if (frame->opcode == FG_WS_CLOSE) {
		pthread_mutex_lock(&ctx->ws_mu);
		fg_ws_peer *peer = find_peer_locked(ctx, conn->conn_id);
		if (peer) peer->in_use = false;
		pthread_mutex_unlock(&ctx->ws_mu);
		release_play_locks_for_conn(ctx, conn->conn_id);
		return 1;
	}

	bool is_v2 = (frame->opcode == FG_WS_BINARY);
	if (!is_v2 && frame->opcode != FG_WS_TEXT) return 1;

	if (frame->len > FG_WS_MAX_FRAME_BYTES) {
		if (conn->close) conn->close(conn, 1009, "message_too_big");
		return 1;
	}

	if (fg_rate_limiter_is_banned(&ctx->limiter, cip)) {
		atomic_fetch_add_explicit(&ctx->banned_rejects, 1, memory_order_relaxed);
		if (conn->close) conn->close(conn, 1008, "ip_banned");
		return 1;
	}

	atomic_fetch_add_explicit(&ctx->ws_commands, 1, memory_order_relaxed);

	uint32_t seq = 0;
	char id_str[65] = "";
	const char *json = NULL;
	size_t json_len = 0;

	if (is_v2) {
		uint8_t kind = 0;
		const uint8_t *pl = NULL;
		size_t plen = 0;
		int drc = fg_ws_decode_binary_frame(frame->data, frame->len, &seq, &kind, &pl, &plen);
		if (drc != 0 || kind != FG_WS_BIN_COMMAND || seq == 0) {
			if (conn->close) conn->close(conn, 1008, "invalid binary command frame");
			return 1;
		}
		snprintf(id_str, sizeof(id_str), "%u", (unsigned)seq);
		json = (const char *)pl;
		json_len = plen;
	} else {
		json = (const char *)frame->data;
		json_len = frame->len;
		int64_t ver = 0;
		if (fg_json_get_int64(json, json_len, "v", &ver) != 0 || ver != 1) {
			send_ws_reply(conn, false, 0, "", false, NULL, "unsupported_version",
			              "Protocol version is not supported", 400);
			return 1;
		}
		if (fg_json_get_string(json, json_len, "id", id_str, sizeof(id_str)) != 0 ||
		    !fg_valid_id(id_str, 64)) {
			send_ws_reply(conn, false, 0, "", false, NULL, "invalid_id",
			              "Command id must be 1-64 URL-safe characters", 400);
			return 1;
		}
	}

	char op[65] = "";
	if (fg_json_get_string(json, json_len, "op", op, sizeof(op)) != 0 || !op[0]) {
		send_ws_reply(conn, is_v2, seq, id_str, false, NULL, "invalid_operation", "Operation name is invalid", 400);
		return 1;
	}

	if (strcmp(op, "hello") == 0 || strcmp(op, "ping") == 0) {
		if (!fg_rate_limiter_allow(&ctx->limiter, cip, fg_now_ms(ctx))) {
			atomic_fetch_add_explicit(&ctx->rate_limited, 1, memory_order_relaxed);
			send_ws_reply(conn, is_v2, seq, id_str, false, NULL, "rate_limited", "Request rate exceeded", 429);
			return 1;
		}
		char body[256];
		if (strcmp(op, "hello") == 0) {
			snprintf(body, sizeof(body),
			         "{\"version\":%d,\"subprotocol\":\"%s\",\"heartbeat_seconds\":20,\"max_message_bytes\":%u}",
			         is_v2 ? 2 : 1, is_v2 ? "fg.v2" : "fg.v1", (unsigned)FG_WS_MAX_FRAME_BYTES);
		} else {
			snprintf(body, sizeof(body), "{\"unix_milliseconds\":%llu}", (unsigned long long)fg_now_ms(ctx));
		}
		send_ws_reply(conn, is_v2, seq, id_str, true, body, NULL, NULL, 200);
		return 1;
	}

	char auth_tok[1024] = "";
	if (fg_json_get_string(json, json_len, "auth", auth_tok, sizeof(auth_tok)) != 0 || !auth_tok[0]) {
		pthread_mutex_lock(&ctx->ws_mu);
		fg_ws_peer *peer = find_peer_locked(ctx, conn->conn_id);
		if (peer && peer->bearer[0]) snprintf(auth_tok, sizeof(auth_tok), "%s", peer->bearer);
		pthread_mutex_unlock(&ctx->ws_mu);
	}

	const char *body_raw = NULL;
	size_t body_len = 0;
	if (fg_json_get_raw(json, json_len, "body", &body_raw, &body_len) != 0) {
		body_raw = "{}";
		body_len = 2;
	}

	// Single-pass token verification (copy token_mgr under rdlock, unlock before Redis).
	fg_principal verified;
	memset(&verified, 0, sizeof(verified));
	bool has_verified = false;
	if (auth_tok[0]) {
		pthread_rwlock_rdlock(&ctx->cfg_lock);
		fg_token_mgr tm = ctx->tokens;
		pthread_rwlock_unlock(&ctx->cfg_lock);
		if (fg_token_verify_access(&tm, auth_tok, fg_wall_sec(ctx), ctx->env.redis, &verified) == 0) {
			has_verified = true;
			bool switched = false;
			pthread_mutex_lock(&ctx->ws_mu);
			fg_ws_peer *peer = find_peer_locked(ctx, conn->conn_id);
			if (peer) {
				if (peer->account_id[0] && strcmp(peer->account_id, verified.account_id) != 0) {
					switched = true;
				}
				snprintf(peer->bearer, sizeof(peer->bearer), "%s", auth_tok);
				snprintf(peer->account_id, sizeof(peer->account_id), "%s", verified.account_id);
				peer->is_v2 = is_v2;
			}
			pthread_mutex_unlock(&ctx->ws_mu);
			if (switched) release_play_locks_for_conn(ctx, conn->conn_id);
		}
	}

	const char *method = NULL;
	char route_path[512] = "";
	bool needs_auth = false;

	if (strcmp(op, "run.segment") == 0) {
		method = "POST";
		needs_auth = true;
		char run_id[64] = "";
		if (fg_json_get_string(body_raw, body_len, "run_id", run_id, sizeof(run_id)) != 0 ||
		    !fg_valid_id(run_id, 63)) {
			send_ws_reply(conn, is_v2, seq, id_str, false, NULL, "invalid_request", "valid run_id is required", 400);
			return 1;
		}
		snprintf(route_path, sizeof(route_path), "/v2/runs/%s/segments", run_id);
	} else if (strcmp(op, "account.session.revoke") == 0) {
		method = "DELETE";
		needs_auth = true;
		char sid[96] = "";
		if (fg_json_get_string(body_raw, body_len, "session_id", sid, sizeof(sid)) != 0 ||
		    !sid[0] || strchr(sid, '/') != NULL) {
			send_ws_reply(conn, is_v2, seq, id_str, false, NULL, "invalid_request", "session_id is required", 400);
			return 1;
		}
		snprintf(route_path, sizeof(route_path), "/v2/account/sessions/%s", sid);
	} else if (strcmp(op, "account.passkey.rename") == 0 || strcmp(op, "account.passkey.delete") == 0) {
		method = (strcmp(op, "account.passkey.rename") == 0) ? "PATCH" : "DELETE";
		needs_auth = true;
		char cid[320] = "";
		if (fg_json_get_string(body_raw, body_len, "credential_id", cid, sizeof(cid)) != 0 ||
		    !cid[0] || strchr(cid, '/') != NULL) {
			send_ws_reply(conn, is_v2, seq, id_str, false, NULL, "invalid_request", "credential_id is required", 400);
			return 1;
		}
		snprintf(route_path, sizeof(route_path), "/v2/account/passkeys/%s", cid);
	} else {
		for (size_t i = 0; WS_ROUTES[i].op; i++) {
			if (strcmp(WS_ROUTES[i].op, op) == 0) {
				method = WS_ROUTES[i].method;
				snprintf(route_path, sizeof(route_path), "%s", WS_ROUTES[i].path);
				needs_auth = WS_ROUTES[i].auth;
				break;
			}
		}
	}

	if (!method) {
		send_ws_reply(conn, is_v2, seq, id_str, false, NULL, "unknown_operation", "Operation is not available", 404);
		return 1;
	}
	if (needs_auth && !has_verified) {
		send_ws_reply(conn, is_v2, seq, id_str, false, NULL, "unauthorized", "Valid bearer token required", 401);
		return 1;
	}
	if (strcmp(op, "run.start") == 0 && !acquire_play_lock(ctx, verified.account_id, conn->conn_id)) {
		send_ws_reply(conn, is_v2, seq, id_str, false, NULL, "run_already_open",
		              "Another device is playing right now", 409);
		return 1;
	}

	ws_query_builder qb;
	fg_sb_init(&qb.sb, 128);
	qb.has_mode = false;
	const uint8_t *http_body = (const uint8_t *)body_raw;
	size_t http_body_len = body_len;

	if (strcmp(method, "GET") == 0) {
		if (body_len > 0 && fg_json_iter_object(body_raw, body_len, ws_query_iter_cb, &qb) != 0) {
			fg_sb_free(&qb.sb);
			send_ws_reply(conn, is_v2, seq, id_str, false, NULL, "invalid_request",
			              "GET command values must be scalar", 400);
			return 1;
		}
		if (strncmp(route_path, "/v2/leaderboard", 15) == 0 && !qb.has_mode) {
			if (qb.sb.len > 0) fg_sb_append(&qb.sb, "&");
			fg_sb_append(&qb.sb, "mode=level");
		}
		http_body = NULL;
		http_body_len = 0;
	}

	fg_http_header hdrs[2] = {
		{ "Content-Type", "application/json" },
		{ "X-FG-Socket-Playing-Elsewhere", "1" },
	};
	size_t hcount = 1;
	if (has_verified && is_playing_elsewhere(ctx, verified.account_id, conn->conn_id)) {
		hcount = 2;
	}
	fg_http_req hreq = {
		.method = method,
		.path = route_path,
		.query = qb.sb.data ? qb.sb.data : "",
		.host = "socket",
		.client_ip = cip,
		.headers = hdrs,
		.header_count = hcount,
		.body = http_body,
		.body_len = http_body_len,
	};
	fg_http_resp hresp;
	fg_http_resp_init(&hresp);
	// Pass pre_verified principal to avoid redundant HMAC + Redis revocation RTT!
	fg_on_http_internal(ctx, &hreq, &hresp, true, has_verified ? &verified : NULL);
	fg_sb_free(&qb.sb);

	bool settled_seg = false;
	if (strcmp(op, "run.segment") == 0 && hresp.body && hresp.body_len > 0) {
		fg_json_get_bool((const char *)hresp.body, hresp.body_len, "settled", &settled_seg);
	}
	if (settled_seg || (strcmp(op, "run.start") == 0 && hresp.status >= 400)) {
		release_play_locks_for_conn(ctx, conn->conn_id);
	}

	if (hresp.status >= 200 && hresp.status < 300) {
		send_ws_reply(conn, is_v2, seq, id_str, true, hresp.body ? (const char *)hresp.body : "{}", NULL, NULL,
		              hresp.status);
	} else {
		char ecode[64] = "unavailable";
		char emsg[256] = "Service temporarily unavailable";
		if (hresp.body && hresp.body_len > 0) {
			const char *eobj = NULL;
			size_t elen = 0;
			if (fg_json_get_raw((const char *)hresp.body, hresp.body_len, "error", &eobj, &elen) == 0) {
				fg_json_get_string(eobj, elen, "code", ecode, sizeof(ecode));
				fg_json_get_string(eobj, elen, "message", emsg, sizeof(emsg));
			}
		}
		send_ws_reply(conn, is_v2, seq, id_str, false, NULL, ecode, emsg, hresp.status);
	}
	fg_http_resp_free(&hresp);
	return 1;
}
