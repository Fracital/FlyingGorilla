/*
 * src/c/fg_accounts.c - Accounts, Argon2id credentials, session management,
 * device linking, and WebAuthn passkey routes (/v2/accounts/..., /v2/auth/..., /v2/account/...).
 */
#include "internal.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static int require_post(const fg_http_req *req, fg_http_resp *resp) {
	if (strcmp(req->method, "POST") == 0) return 0;
	fg_http_resp_add_header(resp, "Allow", "POST");
	fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
	return -1;
}

static int validate_display_name(const char *raw, char out[64]) {
	if (!raw) return -1;
	size_t len = strlen(raw);
	size_t s = 0;
	while (s < len && (raw[s] == ' ' || raw[s] == '\t' || raw[s] == '\r' || raw[s] == '\n')) s++;
	while (len > s && (raw[len - 1] == ' ' || raw[len - 1] == '\t' || raw[len - 1] == '\r' || raw[len - 1] == '\n')) {
		len--;
	}
	size_t n = len - s;
	if (n == 0 || n >= 64) return -1;
	size_t runes = 0;
	const unsigned char *p = (const unsigned char *)(raw + s);
	size_t i = 0;
	while (i < n) {
		unsigned char b = p[i];
		if (b < 0x80u) {
			if (b < 0x20u || b == 0x7Fu || b == '<' || b == '>') return -1;
			i += 1;
		} else if ((b & 0xE0u) == 0xC0u && i + 1 < n) {
			uint32_t cp = ((uint32_t)(b & 0x1Fu) << 6) | (uint32_t)(p[i + 1] & 0x3Fu);
			if (cp >= 0x80u && cp <= 0x9Fu) return -1;
			i += 2;
		} else if ((b & 0xF0u) == 0xE0u && i + 2 < n) {
			i += 3;
		} else if ((b & 0xF8u) == 0xF0u && i + 3 < n) {
			i += 4;
		} else {
			return -1;
		}
		runes++;
	}
	if (runes < 1 || runes > 32) return -1;
	memcpy(out, raw + s, n);
	out[n] = '\0';
	return 0;
}

static int validate_passkey_name(const char *raw, char out[64]) {
	if (!raw) return -1;
	size_t len = strlen(raw);
	size_t s = 0;
	while (s < len && (raw[s] == ' ' || raw[s] == '\t' || raw[s] == '\r' || raw[s] == '\n')) s++;
	while (len > s && (raw[len - 1] == ' ' || raw[len - 1] == '\t' || raw[len - 1] == '\r' || raw[len - 1] == '\n')) {
		len--;
	}
	size_t n = len - s;
	if (n == 0 || n >= 64) return -1;
	size_t runes = 0;
	const unsigned char *p = (const unsigned char *)(raw + s);
	size_t i = 0;
	while (i < n) {
		unsigned char b = p[i];
		if (b < 0x80u) {
			if (b < 0x20u || b == 0x7Fu) return -1;
			i += 1;
		} else if ((b & 0xE0u) == 0xC0u && i + 1 < n) {
			i += 2;
		} else if ((b & 0xF0u) == 0xE0u && i + 2 < n) {
			i += 3;
		} else if ((b & 0xF8u) == 0xF0u && i + 3 < n) {
			i += 4;
		} else {
			return -1;
		}
		runes++;
	}
	if (runes < 1 || runes > 32) return -1;
	memcpy(out, raw + s, n);
	out[n] = '\0';
	return 0;
}

static int handle_anonymous(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const char *cip) {
	if (require_post(req, resp) != 0) return 1;

	char dname[64] = "";
	char dev_key[128] = "";
	bool has_dev_field = false;
	if (req->body && req->body_len > 0) {
		fg_json_get_string((const char *)req->body, req->body_len, "display_name", dname, sizeof(dname));
		if (fg_json_get_string((const char *)req->body, req->body_len, "device_key", dev_key, sizeof(dev_key)) == 0) {
			has_dev_field = true;
		}
	}

	char dev_dig_hex[65] = "";
	bool has_dev = false;
	if (has_dev_field) {
		if (fg_device_key_digest_hex(dev_key, dev_dig_hex) != 0) {
			fg_write_err(resp, 400, "invalid_device_key", "device_key must be 64 hex characters");
			return 1;
		}
		has_dev = true;
	}

	char acct_id[37] = "";
	char username[64] = "";
	char created_at[64] = "2026-01-01T00:00:00Z";
	bool is_anon = true;
	bool created = true;

	if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params && has_dev) {
		fg_pg_result lr;
		memset(&lr, 0, sizeof(lr));
		const char *lp[1] = { dev_dig_hex };
		if (fg_pg_exec(ctx,
		        "SELECT a.id::text, COALESCE(a.display_name,'Gorilla'), COALESCE(a.username::text,''), "
		        "a.is_anonymous, to_char(a.created_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"'), "
		        "(a.disabled_at IS NOT NULL) "
		        "FROM device_credentials d JOIN accounts a ON a.id = d.account_id "
		        "WHERE d.credential_hash = decode($1, 'hex') LIMIT 1",
		        1, lp, &lr) == 0 &&
		    lr.row_count > 0 && lr.rows[0].col_count >= 6 && lr.rows[0].cols[0]) {
			bool disabled = lr.rows[0].cols[5] && (lr.rows[0].cols[5][0] == 't' || lr.rows[0].cols[5][0] == '1');
			if (disabled) {
				fg_pg_result_free(&lr);
				fg_write_err(resp, 403, "account_disabled", "This account is disabled");
				return 1;
			}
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
			(void)fg_pg_exec(ctx,
			    "UPDATE device_credentials SET last_seen_at = now() WHERE credential_hash = decode($1, 'hex')",
			    1, lp, &tr);
			fg_pg_result_free(&tr);
		}
	}

	if (created) {
		if (!dname[0]) fg_random_gorilla_name(dname, sizeof(dname));
		if (fg_uuid_v4(acct_id) != 0) {
			fg_write_err(resp, 503, "unavailable", "Could not allocate account identity");
			return 1;
		}
		if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params) {
			fg_pg_result r;
			memset(&r, 0, sizeof(r));
			const char *p1[2] = { acct_id, dname };
			int irc = fg_pg_exec(ctx,
			    "INSERT INTO accounts (id, display_name, is_anonymous) VALUES ($1, $2, true) ON CONFLICT DO NOTHING",
			    2, p1, &r);
			fg_pg_result_free(&r);
			if (irc != 0) {
				fg_write_err(resp, 503, "unavailable", "Could not create account");
				return 1;
			}
			const char *ap[1] = { acct_id };
			memset(&r, 0, sizeof(r));
			(void)fg_pg_exec(ctx,
			    "INSERT INTO progress (account_id, gold_base) VALUES ($1, 101) ON CONFLICT DO NOTHING",
			    1, ap, &r);
			fg_pg_result_free(&r);
			memset(&r, 0, sizeof(r));
			(void)fg_pg_exec(ctx,
			    "INSERT INTO skin_ownership (account_id, kind, item_id, level) "
			    "VALUES ($1, 'gorilla', 0, 1), ($1, 'wing', 0, 1) "
			    "ON CONFLICT (account_id, kind, item_id) DO NOTHING",
			    1, ap, &r);
			fg_pg_result_free(&r);
			memset(&r, 0, sizeof(r));
			(void)fg_pg_exec(ctx,
			    "INSERT INTO account_grants (account_id, grant_key) VALUES ($1, 'title_start') ON CONFLICT DO NOTHING",
			    1, ap, &r);
			fg_pg_result_free(&r);
			if (has_dev) {
				memset(&r, 0, sizeof(r));
				const char *dp[2] = { acct_id, dev_dig_hex };
				(void)fg_pg_exec(ctx,
				    "INSERT INTO device_credentials (account_id, credential_hash) "
				    "VALUES ($1, decode($2, 'hex')) ON CONFLICT DO NOTHING",
				    2, dp, &r);
				fg_pg_result_free(&r);
			}
		}
	}

	char access_tok[1024], refresh_plain[64], sess_id[37];
	int expires_in = 0;
	const char *ua = fg_get_header(req, "User-Agent");
	if (fg_issue_session_tokens(ctx, acct_id, is_anon, ua, cip,
	                            access_tok, sizeof(access_tok),
	                            refresh_plain, sizeof(refresh_plain),
	                            &expires_in, sess_id) != 0) {
		fg_write_err(resp, 500, "unavailable", "Could not mint session tokens");
		return 1;
	}
	fg_emit_account_response(resp, acct_id, dname, username, is_anon, created_at,
	                         access_tok, refresh_plain, expires_in, sess_id, true, created, cip);
	return 1;
}

static int handle_login(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const char *cip) {
	if (require_post(req, resp) != 0) return 1;
	const char *body = req->body ? (const char *)req->body : "";
	char raw_user[64] = "", password[256] = "";
	if (fg_json_get_string(body, req->body_len, "username", raw_user, sizeof(raw_user)) != 0 ||
	    fg_json_get_string(body, req->body_len, "password", password, sizeof(password)) != 0) {
		fg_write_err(resp, 400, "invalid_json", "username and password are required");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_argon2_params a2 = ctx->argon2;
	pthread_rwlock_unlock(&ctx->cfg_lock);

	char username[32] = "";
	if (fg_username_normalize(raw_user, username) != 0) {
		fg_argon2id_dummy(password, &a2);
		memset(password, 0, sizeof(password));
		fg_write_err(resp, 401, "invalid_credentials", "Username or password is incorrect");
		return 1;
	}

	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[1] = { username };
	int qrc = fg_pg_exec(ctx,
	    "SELECT id::text, COALESCE(username::text,''), COALESCE(password_hash,''), display_name, is_anonymous, "
	    "to_char(created_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"'), (disabled_at IS NOT NULL) "
	    "FROM accounts WHERE username = $1 LIMIT 1",
	    1, p, &r);
	if (qrc != 0) {
		fg_pg_result_free(&r);
		memset(password, 0, sizeof(password));
		fg_write_err(resp, 503, "unavailable", "Account lookup failed");
		return 1;
	}
	if (r.row_count == 0 || r.rows[0].col_count < 7) {
		fg_pg_result_free(&r);
		fg_argon2id_dummy(password, &a2);
		memset(password, 0, sizeof(password));
		fg_write_err(resp, 401, "invalid_credentials", "Username or password is incorrect");
		return 1;
	}

	char acct_id[37] = "", db_user[64] = "", pw_hash[512] = "", dname[64] = "Gorilla", created_at[64] = "";
	if (r.rows[0].cols[0]) snprintf(acct_id, sizeof(acct_id), "%s", r.rows[0].cols[0]);
	if (r.rows[0].cols[1]) snprintf(db_user, sizeof(db_user), "%s", r.rows[0].cols[1]);
	if (r.rows[0].cols[2]) snprintf(pw_hash, sizeof(pw_hash), "%s", r.rows[0].cols[2]);
	if (r.rows[0].cols[3] && r.rows[0].cols[3][0]) snprintf(dname, sizeof(dname), "%s", r.rows[0].cols[3]);
	bool is_anon = r.rows[0].cols[4] ? (r.rows[0].cols[4][0] == 't' || r.rows[0].cols[4][0] == '1') : false;
	if (r.rows[0].cols[5]) snprintf(created_at, sizeof(created_at), "%s", r.rows[0].cols[5]);
	bool disabled = r.rows[0].cols[6] && (r.rows[0].cols[6][0] == 't' || r.rows[0].cols[6][0] == '1');
	fg_pg_result_free(&r);

	if (disabled || !pw_hash[0]) {
		fg_argon2id_dummy(password, &a2);
		memset(password, 0, sizeof(password));
		fg_write_err(resp, 401, "invalid_credentials", "Username or password is incorrect");
		return 1;
	}

	bool rehash = false;
	if (fg_argon2id_verify(password, pw_hash, &a2, &rehash) != 0) {
		memset(password, 0, sizeof(password));
		fg_write_err(resp, 401, "invalid_credentials", "Username or password is incorrect");
		return 1;
	}
	if (rehash) {
		char upgraded[256];
		if (fg_argon2id_hash(password, &a2, upgraded, sizeof(upgraded)) == 0) {
			fg_pg_result ur;
			memset(&ur, 0, sizeof(ur));
			const char *up[2] = { acct_id, upgraded };
			(void)fg_pg_exec(ctx,
			    "UPDATE accounts SET password_hash = $2, updated_at = now() "
			    "WHERE id = $1 AND NOT is_anonymous AND disabled_at IS NULL",
			    2, up, &ur);
			fg_pg_result_free(&ur);
		}
	}
	memset(password, 0, sizeof(password));

	char access_tok[1024], refresh_plain[64], sess_id[37];
	int expires_in = 0;
	const char *ua = fg_get_header(req, "User-Agent");
	if (fg_issue_session_tokens(ctx, acct_id, is_anon, ua, cip,
	                            access_tok, sizeof(access_tok),
	                            refresh_plain, sizeof(refresh_plain),
	                            &expires_in, sess_id) != 0) {
		fg_write_err(resp, 500, "unavailable", "Could not mint session tokens");
		return 1;
	}
	fg_emit_account_response(resp, acct_id, dname, db_user, is_anon, created_at,
	                         access_tok, refresh_plain, expires_in, sess_id, false, false, cip);
	return 1;
}

static int handle_refresh(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const char *cip) {
	if (require_post(req, resp) != 0) return 1;
	char old_refresh[256] = "";
	if (!req->body || fg_json_get_string((const char *)req->body, req->body_len,
	                                     "refresh_token", old_refresh, sizeof(old_refresh)) != 0 ||
	    !old_refresh[0]) {
		fg_write_err(resp, 400, "invalid_request", "refresh_token is required");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	uint8_t old_dig[32], new_dig[32], ip_dig[32];
	char old_hex[65], new_plain[64], new_hex[65], ip_hex[65];
	fg_token_refresh_digest(old_refresh, old_dig);
	fg_hex_encode(old_dig, 32, old_hex);
	if (fg_token_new_refresh(new_plain, sizeof(new_plain), new_dig) != 0) {
		fg_write_err(resp, 503, "unavailable", "Could not mint refresh token");
		return 1;
	}
	fg_ip_digest(cip, ip_dig);
	fg_hex_encode(new_dig, 32, new_hex);
	fg_hex_encode(ip_dig, 32, ip_hex);

	const char *ua = fg_get_header(req, "User-Agent");
	char ua_buf[257] = "";
	if (ua) snprintf(ua_buf, sizeof(ua_buf), "%s", ua);

	fg_pg_result lr;
	memset(&lr, 0, sizeof(lr));
	const char *lp[1] = { old_hex };
	int lrc = fg_pg_exec(ctx,
	    "SELECT s.id::text, s.account_id::text, s.family_id::text, "
	    "(s.revoked_at IS NOT NULL), (s.expires_at <= now()), (a.disabled_at IS NOT NULL), "
	    "COALESCE(a.display_name,'Gorilla'), COALESCE(a.username::text,''), a.is_anonymous, "
	    "to_char(a.created_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"') "
	    "FROM sessions s JOIN accounts a ON a.id = s.account_id "
	    "WHERE s.refresh_token_hash = decode($1, 'hex') LIMIT 1",
	    1, lp, &lr);
	if (lrc != 0) {
		fg_pg_result_free(&lr);
		fg_write_err(resp, 503, "unavailable", "Refresh lookup failed");
		return 1;
	}
	if (lr.row_count == 0 || lr.rows[0].col_count < 10) {
		fg_pg_result_free(&lr);
		fg_write_err(resp, 401, "invalid_refresh_token", "Refresh token is invalid or expired");
		return 1;
	}

	char old_sess[37] = "", acct_id[37] = "", fam_id[37] = "";
	char dname[64] = "Gorilla", username[64] = "", created_at[64] = "";
	if (lr.rows[0].cols[0]) snprintf(old_sess, sizeof(old_sess), "%s", lr.rows[0].cols[0]);
	if (lr.rows[0].cols[1]) snprintf(acct_id, sizeof(acct_id), "%s", lr.rows[0].cols[1]);
	if (lr.rows[0].cols[2]) snprintf(fam_id, sizeof(fam_id), "%s", lr.rows[0].cols[2]);
	bool revoked = lr.rows[0].cols[3] && (lr.rows[0].cols[3][0] == 't' || lr.rows[0].cols[3][0] == '1');
	bool expired = lr.rows[0].cols[4] && (lr.rows[0].cols[4][0] == 't' || lr.rows[0].cols[4][0] == '1');
	bool disabled = lr.rows[0].cols[5] && (lr.rows[0].cols[5][0] == 't' || lr.rows[0].cols[5][0] == '1');
	if (lr.rows[0].cols[6] && lr.rows[0].cols[6][0]) snprintf(dname, sizeof(dname), "%s", lr.rows[0].cols[6]);
	if (lr.rows[0].cols[7]) snprintf(username, sizeof(username), "%s", lr.rows[0].cols[7]);
	bool is_anon = lr.rows[0].cols[8] ? (lr.rows[0].cols[8][0] == 't' || lr.rows[0].cols[8][0] == '1') : true;
	if (lr.rows[0].cols[9]) snprintf(created_at, sizeof(created_at), "%s", lr.rows[0].cols[9]);
	fg_pg_result_free(&lr);

	if (disabled) {
		fg_write_err(resp, 403, "account_disabled", "This account is disabled");
		return 1;
	}

	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_token_mgr tm = ctx->tokens;
	pthread_rwlock_unlock(&ctx->cfg_lock);

	if (revoked) {
		fg_pg_result kr;
		memset(&kr, 0, sizeof(kr));
		const char *kp[1] = { fam_id };
		if (fg_pg_exec(ctx,
		        "UPDATE sessions SET revoked_at = now() WHERE family_id = $1 AND revoked_at IS NULL RETURNING id::text",
		        1, kp, &kr) == 0) {
			for (size_t i = 0; i < kr.row_count; i++) {
				if (kr.rows[i].col_count > 0 && kr.rows[i].cols[0]) {
					(void)fg_session_revoke(ctx->env.redis, kr.rows[i].cols[0], tm.access_ttl_sec);
				}
			}
		}
		fg_pg_result_free(&kr);
		(void)fg_session_revoke(ctx->env.redis, old_sess, tm.access_ttl_sec);
		fg_write_err(resp, 401, "refresh_token_reused",
		             "Refresh token was already used; all sessions in this family were signed out");
		return 1;
	}
	if (expired) {
		fg_write_err(resp, 401, "invalid_refresh_token", "Refresh token is invalid or expired");
		return 1;
	}

	char new_sess[37] = "";
	if (fg_uuid_v4(new_sess) != 0) {
		fg_write_err(resp, 503, "unavailable", "Could not allocate session identity");
		return 1;
	}
	char ttl_str[32];
	snprintf(ttl_str, sizeof(ttl_str), "%d seconds", tm.refresh_ttl_sec);

	fg_pg_result rr;
	memset(&rr, 0, sizeof(rr));
	const char *rp[8] = { old_sess, new_sess, acct_id, fam_id, new_hex, ttl_str, ua_buf, ip_hex };
	int rrc = fg_pg_exec(ctx,
	    "WITH retired AS ("
	    "  UPDATE sessions SET revoked_at = now() WHERE id = $1 AND revoked_at IS NULL RETURNING id"
	    ") "
	    "INSERT INTO sessions (id, account_id, family_id, refresh_token_hash, expires_at, user_agent, ip_hash) "
	    "SELECT $2, $3, $4, decode($5, 'hex'), now() + $6::interval, $7, decode($8, 'hex') "
	    "FROM retired RETURNING id::text",
	    8, rp, &rr);
	size_t ins_rows = rr.row_count;
	fg_pg_result_free(&rr);
	if (rrc != 0) {
		fg_write_err(resp, 503, "unavailable", "Refresh rotation failed");
		return 1;
	}
	if (ins_rows == 0) {
		fg_write_err(resp, 401, "refresh_token_reused",
		             "Refresh token was already used; all sessions in this family were signed out");
		return 1;
	}
	(void)fg_session_revoke(ctx->env.redis, old_sess, tm.access_ttl_sec);

	fg_principal pr;
	memset(&pr, 0, sizeof(pr));
	snprintf(pr.account_id, sizeof(pr.account_id), "%s", acct_id);
	snprintf(pr.session_id, sizeof(pr.session_id), "%s", new_sess);
	pr.is_anonymous = is_anon;

	char access_tok[1024];
	int64_t exp_sec = 0;
	if (fg_token_mint_access(&tm, &pr, fg_wall_sec(ctx), access_tok, sizeof(access_tok), &exp_sec) != 0) {
		fg_write_err(resp, 500, "unavailable", "Could not mint access token");
		return 1;
	}
	fg_emit_account_response(resp, acct_id, dname, username, is_anon, created_at,
	                         access_tok, new_plain, tm.access_ttl_sec, new_sess, false, false, cip);
	return 1;
}

static int handle_passkey_auth_begin(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp) {
	if (require_post(req, resp) != 0) return 1;
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_passkey_config pk = ctx->passkeys;
	pthread_rwlock_unlock(&ctx->cfg_lock);
	if (!pk.enabled) {
		fg_write_err(resp, 404, "passkeys_disabled", "Passkeys are not enabled");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	uint8_t chal_raw[32], cid_raw[24];
	if (fg_random_bytes(chal_raw, sizeof(chal_raw)) != 0 ||
	    fg_random_bytes(cid_raw, sizeof(cid_raw)) != 0) {
		fg_write_err(resp, 503, "unavailable", "CSPRNG unavailable");
		return 1;
	}
	char challenge[64], ceremony_id[64];
	fg_b64_url_raw_encode(chal_raw, sizeof(chal_raw), challenge, sizeof(challenge));
	fg_hex_encode(cid_raw, sizeof(cid_raw), ceremony_id);

	char session_json[512];
	char esc_rp[300];
	fg_json_escape(pk.rp_id, esc_rp, sizeof(esc_rp));
	snprintf(session_json, sizeof(session_json),
	         "{\"challenge\":\"%s\",\"rp_id\":\"%s\",\"user_verification\":\"preferred\"}",
	         challenge, esc_rp);

	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[3] = { ceremony_id, pk.rp_id, session_json };
	int qrc = fg_pg_exec(ctx,
	    "INSERT INTO passkey_ceremonies (id, account_id, rp_id, kind, session, expires_at) "
	    "VALUES ($1, NULL, $2, 'discoverable_assertion', $3::jsonb, now() + interval '5 minutes')",
	    3, p, &r);
	fg_pg_result_free(&r);
	if (qrc != 0) {
		fg_write_err(resp, 503, "unavailable", "Could not store passkey ceremony");
		return 1;
	}

	char out[1024];
	snprintf(out, sizeof(out),
	         "{\"ceremony_id\":\"%s\",\"options\":{\"publicKey\":{"
	         "\"challenge\":\"%s\",\"timeout\":60000,\"rpId\":\"%s\",\"userVerification\":\"preferred\"}}}",
	         ceremony_id, challenge, esc_rp);
	fg_http_resp_set_json(resp, 200, out);
	return 1;
}

static int decode_b64_any(const char *s, uint8_t *out, size_t cap, size_t *out_len) {
	if (!s || !*s) return -1;
	size_t n = strlen(s);
	while (n > 0 && s[n - 1] == '=') n--;
	if (strchr(s, '-') || strchr(s, '_')) {
		return fg_b64_url_raw_decode(s, n, out, cap, out_len);
	}
	if (fg_b64_std_raw_decode(s, n, out, cap, out_len) == 0) return 0;
	return fg_b64_url_raw_decode(s, n, out, cap, out_len);
}

static int handle_passkey_auth_finish(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const char *cip) {
	if (require_post(req, resp) != 0) return 1;
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_passkey_config pk = ctx->passkeys;
	pthread_rwlock_unlock(&ctx->cfg_lock);
	if (!pk.enabled) {
		fg_write_err(resp, 404, "passkeys_disabled", "Passkeys are not enabled");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	const char *body = req->body ? (const char *)req->body : "";
	char ceremony_id[96] = "";
	const char *cred_raw = NULL;
	size_t cred_len = 0;
	if (fg_json_get_string(body, req->body_len, "ceremony_id", ceremony_id, sizeof(ceremony_id)) != 0 ||
	    !ceremony_id[0] ||
	    fg_json_get_raw(body, req->body_len, "credential", &cred_raw, &cred_len) != 0) {
		fg_write_err(resp, 400, "invalid_json", "ceremony_id and credential are required");
		return 1;
	}

	fg_pg_result cr;
	memset(&cr, 0, sizeof(cr));
	const char *cp[2] = { ceremony_id, pk.rp_id };
	int crc = fg_pg_exec(ctx,
	    "DELETE FROM passkey_ceremonies WHERE id = $1 AND rp_id = $2 AND kind = 'discoverable_assertion' "
	    "AND expires_at > now() RETURNING session::text",
	    2, cp, &cr);
	if (crc != 0) {
		fg_pg_result_free(&cr);
		fg_write_err(resp, 503, "unavailable", "Ceremony lookup failed");
		return 1;
	}
	if (cr.row_count == 0 || cr.rows[0].col_count < 1 || !cr.rows[0].cols[0]) {
		fg_pg_result_free(&cr);
		fg_write_err(resp, 400, "invalid_passkey_ceremony", "Passkey ceremony is invalid or expired");
		return 1;
	}
	char challenge[256] = "";
	size_t slen = strlen(cr.rows[0].cols[0]);
	fg_json_get_string(cr.rows[0].cols[0], slen, "challenge", challenge, sizeof(challenge));
	fg_pg_result_free(&cr);
	if (!challenge[0]) {
		fg_write_err(resp, 400, "invalid_passkey_ceremony", "Passkey ceremony is invalid or expired");
		return 1;
	}

	char raw_id_b64[512] = "";
	if (fg_json_get_string(cred_raw, cred_len, "rawId", raw_id_b64, sizeof(raw_id_b64)) != 0) {
		fg_json_get_string(cred_raw, cred_len, "id", raw_id_b64, sizeof(raw_id_b64));
	}
	const char *resp_raw = NULL;
	size_t resp_len = 0;
	if (!raw_id_b64[0] || fg_json_get_raw(cred_raw, cred_len, "response", &resp_raw, &resp_len) != 0) {
		fg_write_err(resp, 400, "invalid_passkey", "Passkey response could not be validated");
		return 1;
	}
	char client_data[2048] = "", auth_data[1024] = "", sig[1024] = "", user_handle[256] = "";
	if (fg_json_get_string(resp_raw, resp_len, "clientDataJSON", client_data, sizeof(client_data)) != 0 ||
	    fg_json_get_string(resp_raw, resp_len, "authenticatorData", auth_data, sizeof(auth_data)) != 0 ||
	    fg_json_get_string(resp_raw, resp_len, "signature", sig, sizeof(sig)) != 0) {
		fg_write_err(resp, 400, "invalid_passkey", "Passkey response could not be validated");
		return 1;
	}
	fg_json_get_string(resp_raw, resp_len, "userHandle", user_handle, sizeof(user_handle));

	uint8_t cred_id[256];
	size_t cred_id_len = 0;
	if (decode_b64_any(raw_id_b64, cred_id, sizeof(cred_id), &cred_id_len) != 0 || cred_id_len == 0) {
		fg_write_err(resp, 400, "invalid_passkey", "Passkey response could not be validated");
		return 1;
	}
	char cred_id_hex[513];
	fg_hex_encode(cred_id, cred_id_len, cred_id_hex);

	fg_pg_result pr_res;
	memset(&pr_res, 0, sizeof(pr_res));
	const char *kp[2] = { pk.rp_id, cred_id_hex };
	int krc = fg_pg_exec(ctx,
	    "SELECT a.id::text, COALESCE(a.display_name,'Gorilla'), COALESCE(a.username::text,''), "
	    "a.is_anonymous, to_char(a.created_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"'), "
	    "(a.disabled_at IS NOT NULL), p.credential::text "
	    "FROM passkey_credentials p JOIN accounts a ON a.id = p.account_id "
	    "WHERE p.rp_id = $1 AND p.credential_id = decode($2, 'hex') LIMIT 1",
	    2, kp, &pr_res);
	if (krc != 0) {
		fg_pg_result_free(&pr_res);
		fg_write_err(resp, 503, "unavailable", "Passkey credential lookup failed");
		return 1;
	}
	if (pr_res.row_count == 0 || pr_res.rows[0].col_count < 7 || !pr_res.rows[0].cols[0]) {
		fg_pg_result_free(&pr_res);
		fg_write_err(resp, 400, "invalid_passkey", "Passkey response could not be validated");
		return 1;
	}
	char acct_id[37] = "", dname[64] = "Gorilla", username[64] = "", created_at[64] = "";
	if (pr_res.rows[0].cols[0]) snprintf(acct_id, sizeof(acct_id), "%s", pr_res.rows[0].cols[0]);
	if (pr_res.rows[0].cols[1] && pr_res.rows[0].cols[1][0]) snprintf(dname, sizeof(dname), "%s", pr_res.rows[0].cols[1]);
	if (pr_res.rows[0].cols[2]) snprintf(username, sizeof(username), "%s", pr_res.rows[0].cols[2]);
	bool is_anon = pr_res.rows[0].cols[3] ? (pr_res.rows[0].cols[3][0] == 't' || pr_res.rows[0].cols[3][0] == '1') : true;
	if (pr_res.rows[0].cols[4]) snprintf(created_at, sizeof(created_at), "%s", pr_res.rows[0].cols[4]);
	bool disabled = pr_res.rows[0].cols[5] && (pr_res.rows[0].cols[5][0] == 't' || pr_res.rows[0].cols[5][0] == '1');

	if (disabled) {
		fg_pg_result_free(&pr_res);
		fg_write_err(resp, 400, "invalid_passkey", "Passkey response could not be validated");
		return 1;
	}

	if (user_handle[0]) {
		uint8_t uh_raw[128];
		size_t uh_len = 0;
		if (decode_b64_any(user_handle, uh_raw, sizeof(uh_raw) - 1, &uh_len) != 0) {
			fg_pg_result_free(&pr_res);
			fg_write_err(resp, 400, "invalid_passkey", "Passkey response could not be validated");
			return 1;
		}
		uh_raw[uh_len] = '\0';
		if (strcmp((const char *)uh_raw, acct_id) != 0) {
			fg_pg_result_free(&pr_res);
			fg_write_err(resp, 400, "invalid_passkey", "Passkey response could not be validated");
			return 1;
		}
	}

	const char *cred_json = pr_res.rows[0].cols[6] ? pr_res.rows[0].cols[6] : "";
	size_t cred_json_len = strlen(cred_json);
	char pub_b64[1024] = "";
	if (fg_json_get_string(cred_json, cred_json_len, "PublicKey", pub_b64, sizeof(pub_b64)) != 0) {
		fg_json_get_string(cred_json, cred_json_len, "publicKey", pub_b64, sizeof(pub_b64));
	}
	fg_pg_result_free(&pr_res);

	uint8_t cose_key[512];
	size_t cose_len = 0;
	if (decode_b64_any(pub_b64, cose_key, sizeof(cose_key), &cose_len) != 0 || cose_len == 0) {
		fg_write_err(resp, 400, "invalid_passkey", "Passkey response could not be validated");
		return 1;
	}

	char verr[128] = "";
	uint32_t sc = 0;
	if (fg_webauthn_verify_assertion(&pk, challenge, client_data, auth_data, sig,
	                                 cose_key, cose_len, &sc, verr, sizeof(verr)) != 0) {
		fg_write_err(resp, 400, "invalid_passkey", verr[0] ? verr : "Passkey response could not be validated");
		return 1;
	}

	fg_pg_result ur;
	memset(&ur, 0, sizeof(ur));
	(void)fg_pg_exec(ctx,
	    "UPDATE passkey_credentials SET last_used_at = now(), updated_at = now() "
	    "WHERE rp_id = $1 AND credential_id = decode($2, 'hex')",
	    2, kp, &ur);
	fg_pg_result_free(&ur);

	char access_tok[1024], refresh_plain[64], sess_id[37];
	int expires_in = 0;
	const char *ua = fg_get_header(req, "User-Agent");
	if (fg_issue_session_tokens(ctx, acct_id, is_anon, ua, cip,
	                            access_tok, sizeof(access_tok),
	                            refresh_plain, sizeof(refresh_plain),
	                            &expires_in, sess_id) != 0) {
		fg_write_err(resp, 500, "unavailable", "Could not mint session tokens");
		return 1;
	}
	fg_emit_account_response(resp, acct_id, dname, username, is_anon, created_at,
	                         access_tok, refresh_plain, expires_in, sess_id, false, false, cip);
	return 1;
}

int fg_accounts_handle_public(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                              const char *path, const char *cip) {
	if (strcmp(path, "/v2/accounts/anonymous") == 0) return handle_anonymous(ctx, req, resp, cip);
	if (strcmp(path, "/v2/auth/login") == 0) return handle_login(ctx, req, resp, cip);
	if (strcmp(path, "/v2/auth/refresh") == 0) return handle_refresh(ctx, req, resp, cip);
	if (strcmp(path, "/v2/auth/passkey/begin") == 0) return handle_passkey_auth_begin(ctx, req, resp);
	if (strcmp(path, "/v2/auth/passkey") == 0) return handle_passkey_auth_finish(ctx, req, resp, cip);
	return 0;
}

static int handle_logout(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (require_post(req, resp) != 0) return 1;
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	int ttl = ctx->tokens.access_ttl_sec;
	pthread_rwlock_unlock(&ctx->cfg_lock);

	if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params &&
	    fg_valid_uuid(pr->session_id) && fg_valid_uuid(pr->account_id)) {
		fg_pg_result r;
		memset(&r, 0, sizeof(r));
		const char *p[2] = { pr->session_id, pr->account_id };
		int qrc = fg_pg_exec(ctx,
		    "UPDATE sessions SET revoked_at = now() WHERE id = $1 AND account_id = $2 AND revoked_at IS NULL",
		    2, p, &r);
		fg_pg_result_free(&r);
		if (qrc != 0) {
			fg_write_err(resp, 503, "unavailable", "Could not revoke session");
			return 1;
		}
	}
	if (fg_session_revoke(ctx->env.redis, pr->session_id, ttl) != 0) {
		fg_write_err(resp, 503, "unavailable", "Could not revoke session");
		return 1;
	}
	fg_http_resp_set_json(resp, 200, "{\"signed_out\":1}");
	return 1;
}

static int handle_logout_all(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (require_post(req, resp) != 0) return 1;
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	int ttl = ctx->tokens.access_ttl_sec;
	pthread_rwlock_unlock(&ctx->cfg_lock);

	size_t count = 1;
	if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params && fg_valid_uuid(pr->account_id)) {
		fg_pg_result r;
		memset(&r, 0, sizeof(r));
		const char *p[1] = { pr->account_id };
		int qrc = fg_pg_exec(ctx,
		    "UPDATE sessions SET revoked_at = now() WHERE account_id = $1 AND revoked_at IS NULL RETURNING id::text",
		    1, p, &r);
		if (qrc != 0) {
			fg_pg_result_free(&r);
			fg_write_err(resp, 503, "unavailable", "Could not revoke sessions");
			return 1;
		}
		count = r.row_count;
		for (size_t i = 0; i < r.row_count; i++) {
			if (r.rows[i].col_count > 0 && r.rows[i].cols[0]) {
				(void)fg_session_revoke(ctx->env.redis, r.rows[i].cols[0], ttl);
			}
		}
		fg_pg_result_free(&r);
	}
	if (fg_session_revoke(ctx->env.redis, pr->session_id, ttl) != 0) {
		fg_write_err(resp, 503, "unavailable", "Could not revoke account sessions");
		return 1;
	}
	char out[64];
	snprintf(out, sizeof(out), "{\"signed_out\":%zu}", count);
	fg_http_resp_set_json(resp, 200, out);
	return 1;
}

static int handle_account_root(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "GET") == 0) {
		fg_player_snapshot snap;
		fg_load_snapshot(ctx, pr->account_id, pr->is_anonymous, &snap);
		fg_strbuf sb;
		fg_sb_init(&sb, 256);
		fg_sb_appendf(&sb, "{\"account\":{\"id\":\"%s\",\"display_name\":", pr->account_id);
		fg_sb_append_json_str(&sb, snap.display_name);
		if (snap.username[0]) {
			fg_sb_append(&sb, ",\"username\":");
			fg_sb_append_json_str(&sb, snap.username);
		} else {
			fg_sb_append(&sb, ",\"username\":\"\"");
		}
		fg_sb_appendf(&sb, ",\"is_anonymous\":%s}}", snap.is_anonymous ? "true" : "false");
		if (sb.oom) {
			fg_sb_free(&sb);
			fg_write_err(resp, 500, "unavailable", "Out of memory");
			return 1;
		}
		fg_http_resp_set_json(resp, 200, sb.data);
		fg_sb_free(&sb);
		return 1;
	}

	if (strcmp(req->method, "PATCH") == 0) {
		char raw_name[128] = "";
		char new_name[64] = "";
		if (!req->body || fg_json_get_string((const char *)req->body, req->body_len,
		                                     "display_name", raw_name, sizeof(raw_name)) != 0 ||
		    validate_display_name(raw_name, new_name) != 0) {
			fg_write_err(resp, 400, "invalid_display_name", "display_name must be 1 to 32 characters");
			return 1;
		}
		if (ctx->env.pg && ctx->env.pg->ops && ctx->env.pg->ops->exec_params) {
			fg_pg_result r;
			memset(&r, 0, sizeof(r));
			const char *p[2] = { new_name, pr->account_id };
			int urc = fg_pg_exec(ctx,
			    "UPDATE accounts SET display_name = $1, updated_at = now() WHERE id = $2 AND disabled_at IS NULL",
			    2, p, &r);
			fg_pg_result_free(&r);
			if (urc != 0) {
				fg_write_err(resp, 503, "unavailable", "Could not update display_name");
				return 1;
			}
		}
		fg_strbuf sb;
		fg_sb_init(&sb, 192);
		fg_sb_appendf(&sb, "{\"account\":{\"id\":\"%s\",\"display_name\":", pr->account_id);
		fg_sb_append_json_str(&sb, new_name);
		fg_sb_append(&sb, "}}");
		fg_http_resp_set_json(resp, 200, sb.data);
		fg_sb_free(&sb);
		return 1;
	}

	if (strcmp(req->method, "DELETE") == 0) {
		if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
			fg_write_err(resp, 503, "unavailable", "Database unavailable");
			return 1;
		}
		pthread_rwlock_rdlock(&ctx->cfg_lock);
		int ttl = ctx->tokens.access_ttl_sec;
		pthread_rwlock_unlock(&ctx->cfg_lock);

		fg_pg_result sr;
		memset(&sr, 0, sizeof(sr));
		const char *p[1] = { pr->account_id };
		if (fg_pg_exec(ctx,
		        "UPDATE sessions SET revoked_at = now() WHERE account_id = $1 AND revoked_at IS NULL RETURNING id::text",
		        1, p, &sr) == 0) {
			for (size_t i = 0; i < sr.row_count; i++) {
				if (sr.rows[i].col_count > 0 && sr.rows[i].cols[0]) {
					(void)fg_session_revoke(ctx->env.redis, sr.rows[i].cols[0], ttl);
				}
			}
		}
		fg_pg_result_free(&sr);

		fg_pg_result dr;
		memset(&dr, 0, sizeof(dr));
		int drc = fg_pg_exec(ctx, "DELETE FROM accounts WHERE id = $1 RETURNING id::text", 1, p, &dr);
		size_t rows = dr.row_count;
		fg_pg_result_free(&dr);
		if (drc != 0) {
			fg_write_err(resp, 503, "unavailable", "Could not delete account");
			return 1;
		}
		if (rows == 0) {
			fg_write_err(resp, 404, "account_not_found", "Account not found");
			return 1;
		}
		(void)fg_account_revoke_all(ctx->env.redis, pr->account_id, fg_wall_sec(ctx), ttl);
		fg_http_resp_set_json(resp, 200, "{\"deleted\":true}");
		return 1;
	}

	fg_http_resp_add_header(resp, "Allow", "GET, PATCH, DELETE");
	fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
	return 1;
}

static int handle_account_claim(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                                const fg_principal *pr, const char *cip) {
	if (require_post(req, resp) != 0) return 1;
	const char *body = req->body ? (const char *)req->body : "";
	char raw_user[64] = "", password[256] = "";
	if (fg_json_get_string(body, req->body_len, "username", raw_user, sizeof(raw_user)) != 0 ||
	    fg_json_get_string(body, req->body_len, "password", password, sizeof(password)) != 0) {
		fg_write_err(resp, 400, "invalid_json", "username and password are required");
		return 1;
	}
	char username[32] = "";
	int urc = fg_username_normalize(raw_user, username);
	if (urc != 0) {
		memset(password, 0, sizeof(password));
		fg_write_err(resp, 400, "invalid_username",
		             urc == -2 ? "username is reserved" : "username must be 3-20 characters of a-z, 0-9 or _");
		return 1;
	}
	char pw_err[128] = "";
	if (fg_password_validate(password, pw_err, sizeof(pw_err)) != 0) {
		memset(password, 0, sizeof(password));
		fg_write_err(resp, 400, "weak_password", pw_err);
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		memset(password, 0, sizeof(password));
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_argon2_params a2 = ctx->argon2;
	pthread_rwlock_unlock(&ctx->cfg_lock);

	char hash[256];
	int hrc = fg_argon2id_hash(password, &a2, hash, sizeof(hash));
	memset(password, 0, sizeof(password));
	if (hrc != 0) {
		fg_write_err(resp, 503, "argon2_unavailable", "Password hashing unavailable");
		return 1;
	}

	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[3] = { pr->account_id, username, hash };
	int qrc = fg_pg_exec(ctx,
	    "UPDATE accounts SET username = $2, password_hash = $3, is_anonymous = false, updated_at = now() "
	    "WHERE id = $1 AND is_anonymous AND disabled_at IS NULL "
	    "RETURNING display_name, to_char(created_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"')",
	    3, p, &r);
	if (qrc != 0) {
		bool taken = fg_pg_is_unique_violation(&r, "username");
		fg_pg_result_free(&r);
		if (taken) {
			fg_write_err(resp, 409, "username_taken", "That username is already taken");
		} else {
			fg_write_err(resp, 503, "unavailable", "Could not claim account");
		}
		return 1;
	}
	if (r.row_count == 0) {
		fg_pg_result_free(&r);
		fg_pg_result lr;
		memset(&lr, 0, sizeof(lr));
		const char *lp[1] = { pr->account_id };
		int lrc = fg_pg_exec(ctx, "SELECT (disabled_at IS NOT NULL) FROM accounts WHERE id = $1", 1, lp, &lr);
		if (lrc != 0) {
			fg_pg_result_free(&lr);
			fg_write_err(resp, 503, "unavailable", "Account lookup failed");
			return 1;
		}
		if (lr.row_count == 0) {
			fg_pg_result_free(&lr);
			fg_write_err(resp, 404, "account_not_found", "Account not found");
			return 1;
		}
		bool disabled = lr.rows[0].col_count > 0 && lr.rows[0].cols[0] &&
		                (lr.rows[0].cols[0][0] == 't' || lr.rows[0].cols[0][0] == '1');
		fg_pg_result_free(&lr);
		if (disabled) {
			fg_write_err(resp, 403, "account_disabled", "This account is disabled");
		} else {
			fg_write_err(resp, 409, "already_claimed", "This account already has a username and password");
		}
		return 1;
	}

	char dname[64] = "Gorilla", created_at[64] = "2026-01-01T00:00:00Z";
	if (r.rows[0].col_count >= 2) {
		if (r.rows[0].cols[0] && r.rows[0].cols[0][0]) snprintf(dname, sizeof(dname), "%s", r.rows[0].cols[0]);
		if (r.rows[0].cols[1] && r.rows[0].cols[1][0]) snprintf(created_at, sizeof(created_at), "%s", r.rows[0].cols[1]);
	}
	fg_pg_result_free(&r);

	char access_tok[1024], refresh_plain[64], sess_id[37];
	int expires_in = 0;
	const char *ua = fg_get_header(req, "User-Agent");
	if (fg_issue_session_tokens(ctx, pr->account_id, false, ua, cip,
	                            access_tok, sizeof(access_tok),
	                            refresh_plain, sizeof(refresh_plain),
	                            &expires_in, sess_id) != 0) {
		fg_write_err(resp, 500, "unavailable", "Could not mint session tokens");
		return 1;
	}
	fg_emit_account_response(resp, pr->account_id, dname, username, false, created_at,
	                         access_tok, refresh_plain, expires_in, sess_id, false, false, cip);
	return 1;
}

static int handle_account_username(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "PATCH") != 0) {
		fg_http_resp_add_header(resp, "Allow", "PATCH");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	const char *body = req->body ? (const char *)req->body : "";
	char raw_user[64] = "";
	if (fg_json_get_string(body, req->body_len, "username", raw_user, sizeof(raw_user)) != 0) {
		fg_write_err(resp, 400, "invalid_json", "username is required");
		return 1;
	}
	char username[32] = "";
	int urc = fg_username_normalize(raw_user, username);
	if (urc != 0) {
		fg_write_err(resp, 400, "invalid_username",
		             urc == -2 ? "username is reserved" : "username must be 3-20 characters of a-z, 0-9 or _");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}
	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[2] = { pr->account_id, username };
	int qrc = fg_pg_exec(ctx,
	    "UPDATE accounts SET username = $2, updated_at = now() "
	    "WHERE id = $1 AND NOT is_anonymous AND disabled_at IS NULL "
	    "RETURNING display_name, to_char(created_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"')",
	    2, p, &r);
	if (qrc != 0) {
		bool taken = fg_pg_is_unique_violation(&r, "username");
		fg_pg_result_free(&r);
		if (taken) {
			fg_write_err(resp, 409, "username_taken", "That username is already taken");
		} else {
			fg_write_err(resp, 503, "unavailable", "Could not update username");
		}
		return 1;
	}
	if (r.row_count == 0) {
		fg_pg_result_free(&r);
		fg_write_err(resp, 409, "not_claimed", "Set a username and password first");
		return 1;
	}
	char dname[64] = "Gorilla", created_at[64] = "2026-01-01T00:00:00Z";
	if (r.rows[0].col_count >= 2) {
		if (r.rows[0].cols[0] && r.rows[0].cols[0][0]) snprintf(dname, sizeof(dname), "%s", r.rows[0].cols[0]);
		if (r.rows[0].cols[1] && r.rows[0].cols[1][0]) snprintf(created_at, sizeof(created_at), "%s", r.rows[0].cols[1]);
	}
	fg_pg_result_free(&r);

	fg_strbuf sb;
	fg_sb_init(&sb, 256);
	fg_sb_appendf(&sb, "{\"account\":{\"id\":\"%s\",\"display_name\":", pr->account_id);
	fg_sb_append_json_str(&sb, dname);
	fg_sb_appendf(&sb, ",\"username\":\"%s\",\"is_anonymous\":false,\"created_at\":\"%s\"}}",
	              username, created_at);
	fg_http_resp_set_json(resp, 200, sb.data);
	fg_sb_free(&sb);
	return 1;
}

static int handle_account_password(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                                   const fg_principal *pr, const char *cip) {
	if (require_post(req, resp) != 0) return 1;
	const char *body = req->body ? (const char *)req->body : "";
	char cur_pw[256] = "", new_pw[256] = "";
	if (fg_json_get_string(body, req->body_len, "current_password", cur_pw, sizeof(cur_pw)) != 0 ||
	    fg_json_get_string(body, req->body_len, "new_password", new_pw, sizeof(new_pw)) != 0) {
		fg_write_err(resp, 400, "invalid_json", "current_password and new_password are required");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		memset(cur_pw, 0, sizeof(cur_pw));
		memset(new_pw, 0, sizeof(new_pw));
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	fg_pg_result ar;
	memset(&ar, 0, sizeof(ar));
	const char *ap[1] = { pr->account_id };
	int arc = fg_pg_exec(ctx,
	    "SELECT is_anonymous, COALESCE(password_hash,''), (disabled_at IS NOT NULL) FROM accounts WHERE id = $1",
	    1, ap, &ar);
	if (arc != 0) {
		fg_pg_result_free(&ar);
		memset(cur_pw, 0, sizeof(cur_pw));
		memset(new_pw, 0, sizeof(new_pw));
		fg_write_err(resp, 503, "unavailable", "Account lookup failed");
		return 1;
	}
	if (ar.row_count == 0 || ar.rows[0].col_count < 3) {
		fg_pg_result_free(&ar);
		memset(cur_pw, 0, sizeof(cur_pw));
		memset(new_pw, 0, sizeof(new_pw));
		fg_write_err(resp, 404, "account_not_found", "Account not found");
		return 1;
	}
	bool is_anon = ar.rows[0].cols[0] && (ar.rows[0].cols[0][0] == 't' || ar.rows[0].cols[0][0] == '1');
	char pw_hash[512] = "";
	if (ar.rows[0].cols[1]) snprintf(pw_hash, sizeof(pw_hash), "%s", ar.rows[0].cols[1]);
	fg_pg_result_free(&ar);

	if (is_anon || !pw_hash[0]) {
		memset(cur_pw, 0, sizeof(cur_pw));
		memset(new_pw, 0, sizeof(new_pw));
		fg_write_err(resp, 409, "not_claimed", "Set a username and password first");
		return 1;
	}

	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_argon2_params a2 = ctx->argon2;
	int access_ttl = ctx->tokens.access_ttl_sec;
	pthread_rwlock_unlock(&ctx->cfg_lock);

	if (fg_argon2id_verify(cur_pw, pw_hash, &a2, NULL) != 0) {
		memset(cur_pw, 0, sizeof(cur_pw));
		memset(new_pw, 0, sizeof(new_pw));
		fg_write_err(resp, 401, "invalid_credentials", "Current password is incorrect");
		return 1;
	}
	memset(cur_pw, 0, sizeof(cur_pw));

	char pw_err[128] = "";
	if (fg_password_validate(new_pw, pw_err, sizeof(pw_err)) != 0) {
		memset(new_pw, 0, sizeof(new_pw));
		fg_write_err(resp, 400, "weak_password", pw_err);
		return 1;
	}
	char next_hash[256];
	int hrc = fg_argon2id_hash(new_pw, &a2, next_hash, sizeof(next_hash));
	memset(new_pw, 0, sizeof(new_pw));
	if (hrc != 0) {
		fg_write_err(resp, 503, "argon2_unavailable", "Password hashing unavailable");
		return 1;
	}

	fg_pg_result ur;
	memset(&ur, 0, sizeof(ur));
	const char *up[2] = { pr->account_id, next_hash };
	int urc = fg_pg_exec(ctx,
	    "UPDATE accounts SET password_hash = $2, updated_at = now() "
	    "WHERE id = $1 AND NOT is_anonymous AND disabled_at IS NULL RETURNING id::text",
	    2, up, &ur);
	size_t urows = ur.row_count;
	fg_pg_result_free(&ur);
	if (urc != 0) {
		fg_write_err(resp, 503, "unavailable", "Could not update password");
		return 1;
	}
	if (urows == 0) {
		fg_write_err(resp, 409, "not_claimed", "Set a username and password first");
		return 1;
	}

	fg_pg_result sr;
	memset(&sr, 0, sizeof(sr));
	size_t signed_out = 0;
	if (fg_pg_exec(ctx,
	        "UPDATE sessions SET revoked_at = now() WHERE account_id = $1 AND revoked_at IS NULL RETURNING id::text",
	        1, ap, &sr) == 0) {
		signed_out = sr.row_count;
		for (size_t i = 0; i < sr.row_count; i++) {
			if (sr.rows[i].col_count > 0 && sr.rows[i].cols[0]) {
				(void)fg_session_revoke(ctx->env.redis, sr.rows[i].cols[0], access_ttl);
			}
		}
	}
	fg_pg_result_free(&sr);

	char access_tok[1024], refresh_plain[64], sess_id[37];
	int expires_in = 0;
	const char *ua = fg_get_header(req, "User-Agent");
	if (fg_issue_session_tokens(ctx, pr->account_id, false, ua, cip,
	                            access_tok, sizeof(access_tok),
	                            refresh_plain, sizeof(refresh_plain),
	                            &expires_in, sess_id) != 0) {
		fg_write_err(resp, 500, "unavailable", "Could not mint session tokens");
		return 1;
	}

	char out[2048];
	snprintf(out, sizeof(out),
	         "{\"tokens\":{\"access_token\":\"%s\",\"refresh_token\":\"%s\","
	         "\"expires_in\":%d,\"session_id\":\"%s\"},\"signed_out\":%zu}",
	         access_tok, refresh_plain, expires_in, sess_id, signed_out);
	fg_http_resp_set_json(resp, 200, out);
	return 1;
}

static int handle_link_device(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (require_post(req, resp) != 0) return 1;
	const char *body = req->body ? (const char *)req->body : "";
	char dev_key[128] = "";
	char dev_dig_hex[65] = "";
	if (fg_json_get_string(body, req->body_len, "device_key", dev_key, sizeof(dev_key)) != 0 ||
	    fg_device_key_digest_hex(dev_key, dev_dig_hex) != 0) {
		fg_write_err(resp, 400, "invalid_device_key", "device_key must be 64 hex characters");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[2] = { pr->account_id, dev_dig_hex };
	int qrc = fg_pg_exec(ctx,
	    "INSERT INTO device_credentials (account_id, credential_hash) VALUES ($1, decode($2, 'hex')) "
	    "ON CONFLICT (credential_hash) DO UPDATE SET last_seen_at = now() "
	    "WHERE device_credentials.account_id = $1 RETURNING account_id::text",
	    2, p, &r);
	size_t rows = r.row_count;
	fg_pg_result_free(&r);
	if (qrc != 0) {
		fg_write_err(resp, 503, "unavailable", "Could not link device");
		return 1;
	}
	if (rows == 0) {
		fg_write_err(resp, 409, "device_linked", "That device is already linked to another account");
		return 1;
	}
	fg_http_resp_set_json(resp, 200, "{\"linked\":true}");
	return 1;
}

static int handle_list_sessions(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp, const fg_principal *pr) {
	if (strcmp(req->method, "GET") != 0) {
		fg_http_resp_add_header(resp, "Allow", "GET");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}
	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[1] = { pr->account_id };
	int qrc = fg_pg_exec(ctx,
	    "SELECT id::text, "
	    "to_char(issued_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"'), "
	    "to_char(expires_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"'), "
	    "COALESCE(user_agent,'') "
	    "FROM sessions WHERE account_id = $1 AND revoked_at IS NULL AND expires_at > now() "
	    "ORDER BY issued_at DESC LIMIT 100",
	    1, p, &r);
	if (qrc != 0) {
		fg_pg_result_free(&r);
		fg_write_err(resp, 503, "unavailable", "Could not list sessions");
		return 1;
	}

	fg_strbuf sb;
	fg_sb_init(&sb, 512);
	fg_sb_append(&sb, "{\"sessions\":[");
	for (size_t i = 0; i < r.row_count; i++) {
		if (r.rows[i].col_count < 4 || !r.rows[i].cols[0]) continue;
		const char *sid = r.rows[i].cols[0];
		const char *iat = r.rows[i].cols[1] ? r.rows[i].cols[1] : "";
		const char *exp = r.rows[i].cols[2] ? r.rows[i].cols[2] : "";
		const char *ua = r.rows[i].cols[3] ? r.rows[i].cols[3] : "";
		bool current = (strcmp(sid, pr->session_id) == 0);
		if (i > 0) fg_sb_append(&sb, ",");
		fg_sb_append(&sb, "{\"id\":");
		fg_sb_append_json_str(&sb, sid);
		fg_sb_append(&sb, ",\"issued_at\":");
		fg_sb_append_json_str(&sb, iat);
		fg_sb_append(&sb, ",\"last_seen_at\":");
		fg_sb_append_json_str(&sb, iat);
		fg_sb_append(&sb, ",\"expires_at\":");
		fg_sb_append_json_str(&sb, exp);
		fg_sb_append(&sb, ",\"user_agent\":");
		fg_sb_append_json_str(&sb, ua);
		fg_sb_appendf(&sb, ",\"current\":%s}", current ? "true" : "false");
	}
	fg_pg_result_free(&r);
	fg_sb_append(&sb, "]}");
	if (sb.oom) {
		fg_sb_free(&sb);
		fg_write_err(resp, 500, "unavailable", "Out of memory");
		return 1;
	}
	fg_http_resp_set_json(resp, 200, sb.data);
	fg_sb_free(&sb);
	return 1;
}

static int handle_delete_session(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                                 const fg_principal *pr, const char *session_id) {
	if (strcmp(req->method, "DELETE") != 0) {
		fg_http_resp_add_header(resp, "Allow", "DELETE");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	if (!fg_valid_uuid(session_id)) {
		fg_write_err(resp, 401, "invalid_refresh_token", "Refresh token is invalid or expired");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[2] = { session_id, pr->account_id };
	int qrc = fg_pg_exec(ctx,
	    "UPDATE sessions SET revoked_at = now() WHERE id = $1 AND account_id = $2 AND revoked_at IS NULL RETURNING id::text",
	    2, p, &r);
	size_t rows = r.row_count;
	fg_pg_result_free(&r);
	if (qrc != 0) {
		fg_write_err(resp, 503, "unavailable", "Could not revoke session");
		return 1;
	}
	if (rows == 0) {
		fg_write_err(resp, 401, "invalid_refresh_token", "Refresh token is invalid or expired");
		return 1;
	}

	pthread_rwlock_rdlock(&ctx->cfg_lock);
	int ttl = ctx->tokens.access_ttl_sec;
	pthread_rwlock_unlock(&ctx->cfg_lock);
	(void)fg_session_revoke(ctx->env.redis, session_id, ttl);
	fg_http_resp_set_json(resp, 200, "{\"signed_out\":1}");
	return 1;
}

static int handle_account_passkeys_list(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                                        const fg_principal *pr) {
	if (strcmp(req->method, "GET") != 0) {
		fg_http_resp_add_header(resp, "Allow", "GET");
		fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
		return 1;
	}
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_passkey_config pk = ctx->passkeys;
	pthread_rwlock_unlock(&ctx->cfg_lock);
	if (!pk.enabled) {
		fg_write_err(resp, 404, "passkeys_disabled", "Passkeys are not enabled");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	fg_pg_result r;
	memset(&r, 0, sizeof(r));
	const char *p[2] = { pr->account_id, pk.rp_id };
	int qrc = fg_pg_exec(ctx,
	    "SELECT encode(credential_id, 'hex'), name, "
	    "to_char(created_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"'), "
	    "COALESCE(to_char(last_used_at AT TIME ZONE 'UTC','YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"'), '') "
	    "FROM passkey_credentials WHERE account_id = $1 AND rp_id = $2 ORDER BY created_at, credential_id",
	    2, p, &r);
	if (qrc != 0) {
		fg_pg_result_free(&r);
		fg_write_err(resp, 503, "unavailable", "Could not list passkeys");
		return 1;
	}

	fg_strbuf sb;
	fg_sb_init(&sb, 512);
	fg_sb_append(&sb, "{\"passkeys\":[");
	bool first = true;
	for (size_t i = 0; i < r.row_count; i++) {
		if (r.rows[i].col_count < 4 || !r.rows[i].cols[0]) continue;
		uint8_t raw_id[256];
		size_t raw_len = 0;
		if (fg_hex_decode(r.rows[i].cols[0], raw_id, sizeof(raw_id), &raw_len) != 0) continue;
		char id_b64[512];
		fg_b64_url_raw_encode(raw_id, raw_len, id_b64, sizeof(id_b64));
		if (!first) fg_sb_append(&sb, ",");
		first = false;
		fg_sb_append(&sb, "{\"id\":");
		fg_sb_append_json_str(&sb, id_b64);
		fg_sb_append(&sb, ",\"name\":");
		fg_sb_append_json_str(&sb, r.rows[i].cols[1] ? r.rows[i].cols[1] : "");
		fg_sb_append(&sb, ",\"created_at\":");
		fg_sb_append_json_str(&sb, r.rows[i].cols[2] ? r.rows[i].cols[2] : "");
		if (r.rows[i].cols[3] && r.rows[i].cols[3][0]) {
			fg_sb_append(&sb, ",\"last_used_at\":");
			fg_sb_append_json_str(&sb, r.rows[i].cols[3]);
		}
		fg_sb_append(&sb, "}");
	}
	fg_pg_result_free(&r);
	fg_sb_append(&sb, "]}");
	fg_http_resp_set_json(resp, 200, sb.data);
	fg_sb_free(&sb);
	return 1;
}

static int handle_account_passkeys_begin(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                                         const fg_principal *pr) {
	if (require_post(req, resp) != 0) return 1;
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_passkey_config pk = ctx->passkeys;
	pthread_rwlock_unlock(&ctx->cfg_lock);
	if (!pk.enabled) {
		fg_write_err(resp, 404, "passkeys_disabled", "Passkeys are not enabled");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	fg_player_snapshot snap;
	fg_load_snapshot(ctx, pr->account_id, pr->is_anonymous, &snap);

	uint8_t chal_raw[32], cid_raw[24];
	if (fg_random_bytes(chal_raw, sizeof(chal_raw)) != 0 ||
	    fg_random_bytes(cid_raw, sizeof(cid_raw)) != 0) {
		fg_write_err(resp, 503, "unavailable", "CSPRNG unavailable");
		return 1;
	}
	char challenge[64], ceremony_id[64], user_id_b64[96];
	fg_b64_url_raw_encode(chal_raw, sizeof(chal_raw), challenge, sizeof(challenge));
	fg_hex_encode(cid_raw, sizeof(cid_raw), ceremony_id);
	fg_b64_url_raw_encode((const uint8_t *)pr->account_id, strlen(pr->account_id),
	                      user_id_b64, sizeof(user_id_b64));

	fg_pg_result ex;
	memset(&ex, 0, sizeof(ex));
	const char *ep[2] = { pr->account_id, pk.rp_id };
	(void)fg_pg_exec(ctx,
	    "SELECT encode(credential_id, 'hex') FROM passkey_credentials WHERE account_id = $1 AND rp_id = $2",
	    2, ep, &ex);

	char session_json[512];
	char esc_rp[300];
	fg_json_escape(pk.rp_id, esc_rp, sizeof(esc_rp));
	snprintf(session_json, sizeof(session_json),
	         "{\"challenge\":\"%s\",\"rp_id\":\"%s\",\"user_id\":\"%s\"}",
	         challenge, esc_rp, user_id_b64);

	fg_pg_result cr;
	memset(&cr, 0, sizeof(cr));
	const char *cp[4] = { ceremony_id, pr->account_id, pk.rp_id, session_json };
	int crc = fg_pg_exec(ctx,
	    "INSERT INTO passkey_ceremonies (id, account_id, rp_id, kind, session, expires_at) "
	    "VALUES ($1, $2, $3, 'enrollment', $4::jsonb, now() + interval '5 minutes')",
	    4, cp, &cr);
	fg_pg_result_free(&cr);
	if (crc != 0) {
		fg_pg_result_free(&ex);
		fg_write_err(resp, 503, "unavailable", "Could not store passkey ceremony");
		return 1;
	}

	const char *uname = snap.username[0] ? snap.username : pr->account_id;
	fg_strbuf sb;
	fg_sb_init(&sb, 1024);
	fg_sb_appendf(&sb, "{\"ceremony_id\":\"%s\",\"options\":{\"publicKey\":{\"rp\":{\"name\":", ceremony_id);
	fg_sb_append_json_str(&sb, pk.display_name);
	fg_sb_append(&sb, ",\"id\":");
	fg_sb_append_json_str(&sb, pk.rp_id);
	fg_sb_appendf(&sb, "},\"user\":{\"id\":\"%s\",\"name\":", user_id_b64);
	fg_sb_append_json_str(&sb, uname);
	fg_sb_append(&sb, ",\"displayName\":");
	fg_sb_append_json_str(&sb, snap.display_name);
	fg_sb_appendf(&sb,
	              "},\"challenge\":\"%s\",\"pubKeyCredParams\":[{\"type\":\"public-key\",\"alg\":-7},"
	              "{\"type\":\"public-key\",\"alg\":-8},{\"type\":\"public-key\",\"alg\":-257}],"
	              "\"timeout\":60000,\"excludeCredentials\":[",
	              challenge);
	bool first = true;
	for (size_t i = 0; i < ex.row_count; i++) {
		if (ex.rows[i].col_count < 1 || !ex.rows[i].cols[0]) continue;
		uint8_t raw_id[256];
		size_t raw_len = 0;
		if (fg_hex_decode(ex.rows[i].cols[0], raw_id, sizeof(raw_id), &raw_len) != 0) continue;
		char id_b64[512];
		fg_b64_url_raw_encode(raw_id, raw_len, id_b64, sizeof(id_b64));
		if (!first) fg_sb_append(&sb, ",");
		first = false;
		fg_sb_appendf(&sb, "{\"type\":\"public-key\",\"id\":\"%s\"}", id_b64);
	}
	fg_pg_result_free(&ex);
	fg_sb_append(&sb,
	             "],\"authenticatorSelection\":{\"residentKey\":\"required\","
	             "\"requireResidentKey\":true,\"userVerification\":\"preferred\"},\"attestation\":\"none\"}}}");
	fg_http_resp_set_json(resp, 200, sb.data);
	fg_sb_free(&sb);
	return 1;
}

static int handle_account_passkeys_finish(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                                          const fg_principal *pr) {
	if (require_post(req, resp) != 0) return 1;
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_passkey_config pk = ctx->passkeys;
	pthread_rwlock_unlock(&ctx->cfg_lock);
	if (!pk.enabled) {
		fg_write_err(resp, 404, "passkeys_disabled", "Passkeys are not enabled");
		return 1;
	}
	if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
		fg_write_err(resp, 503, "unavailable", "Database unavailable");
		return 1;
	}

	const char *body = req->body ? (const char *)req->body : "";
	char ceremony_id[96] = "", raw_name[128] = "", name[64] = "";
	const char *cred_raw = NULL;
	size_t cred_len = 0;
	if (fg_json_get_string(body, req->body_len, "ceremony_id", ceremony_id, sizeof(ceremony_id)) != 0 ||
	    fg_json_get_string(body, req->body_len, "name", raw_name, sizeof(raw_name)) != 0 ||
	    fg_json_get_raw(body, req->body_len, "credential", &cred_raw, &cred_len) != 0) {
		fg_write_err(resp, 400, "invalid_json", "ceremony_id, name, and credential are required");
		return 1;
	}
	if (validate_passkey_name(raw_name, name) != 0) {
		fg_write_err(resp, 400, "invalid_passkey_name", "Passkey name must be 1 to 32 characters");
		return 1;
	}

	fg_pg_result cr;
	memset(&cr, 0, sizeof(cr));
	const char *cp[3] = { ceremony_id, pk.rp_id, pr->account_id };
	int crc = fg_pg_exec(ctx,
	    "DELETE FROM passkey_ceremonies WHERE id = $1 AND rp_id = $2 AND account_id = $3 "
	    "AND kind = 'enrollment' AND expires_at > now() RETURNING session::text",
	    3, cp, &cr);
	if (crc != 0) {
		fg_pg_result_free(&cr);
		fg_write_err(resp, 503, "unavailable", "Ceremony lookup failed");
		return 1;
	}
	if (cr.row_count == 0 || cr.rows[0].col_count < 1 || !cr.rows[0].cols[0]) {
		fg_pg_result_free(&cr);
		fg_write_err(resp, 400, "invalid_passkey_ceremony", "Passkey ceremony is invalid or expired");
		return 1;
	}
	char challenge[256] = "";
	fg_json_get_string(cr.rows[0].cols[0], strlen(cr.rows[0].cols[0]), "challenge", challenge, sizeof(challenge));
	fg_pg_result_free(&cr);
	if (!challenge[0]) {
		fg_write_err(resp, 400, "invalid_passkey_ceremony", "Passkey ceremony is invalid or expired");
		return 1;
	}

	const char *resp_raw = NULL;
	size_t resp_len = 0;
	if (fg_json_get_raw(cred_raw, cred_len, "response", &resp_raw, &resp_len) != 0) {
		fg_write_err(resp, 400, "invalid_passkey", "Passkey response could not be validated");
		return 1;
	}
	char client_data[2048] = "", att_obj[8192] = "";
	if (fg_json_get_string(resp_raw, resp_len, "clientDataJSON", client_data, sizeof(client_data)) != 0 ||
	    fg_json_get_string(resp_raw, resp_len, "attestationObject", att_obj, sizeof(att_obj)) != 0) {
		fg_write_err(resp, 400, "invalid_passkey", "Passkey response could not be validated");
		return 1;
	}

	fg_webauthn_att_out att;
	char verr[128] = "";
	if (fg_webauthn_verify_attestation(&pk, challenge, client_data, att_obj, &att, verr, sizeof(verr)) != 0) {
		fg_write_err(resp, 400, "invalid_passkey", verr[0] ? verr : "Passkey response could not be validated");
		return 1;
	}

	char cid_hex[513], cid_b64[512], pub_b64[1024], aaguid_b64[64];
	fg_hex_encode(att.cred_id, att.cred_id_len, cid_hex);
	fg_b64_std_raw_encode(att.cred_id, att.cred_id_len, cid_b64, sizeof(cid_b64));
	fg_b64_std_raw_encode(att.cose_key, att.cose_key_len, pub_b64, sizeof(pub_b64));
	fg_b64_std_raw_encode(att.aaguid, 16, aaguid_b64, sizeof(aaguid_b64));

	fg_strbuf cred_json;
	fg_sb_init(&cred_json, 1024);
	fg_sb_appendf(&cred_json,
	              "{\"ID\":\"%s\",\"PublicKey\":\"%s\",\"AttestationType\":", cid_b64, pub_b64);
	fg_sb_append_json_str(&cred_json, att.fmt);
	fg_sb_appendf(&cred_json, ",\"Authenticator\":{\"AAGUID\":\"%s\",\"SignCount\":%u}}",
	              aaguid_b64, (unsigned)att.sign_count);

	fg_pg_result ir;
	memset(&ir, 0, sizeof(ir));
	const char *ip[5] = { pr->account_id, pk.rp_id, cid_hex, name, cred_json.data };
	int irc = fg_pg_exec(ctx,
	    "INSERT INTO passkey_credentials (account_id, rp_id, credential_id, name, credential) "
	    "VALUES ($1, $2, decode($3, 'hex'), $4, $5::jsonb) "
	    "ON CONFLICT (rp_id, credential_id) DO UPDATE "
	    "SET credential = EXCLUDED.credential, updated_at = now(), last_used_at = now() "
	    "WHERE passkey_credentials.account_id = EXCLUDED.account_id RETURNING account_id::text",
	    5, ip, &ir);
	size_t rows = ir.row_count;
	fg_pg_result_free(&ir);
	fg_sb_free(&cred_json);
	if (irc != 0) {
		fg_write_err(resp, 503, "unavailable", "Could not save passkey");
		return 1;
	}
	if (rows == 0) {
		fg_write_err(resp, 400, "invalid_passkey", "Passkey belongs to another account");
		return 1;
	}
	fg_http_resp_set_json(resp, 200, "{\"enrolled\":true}");
	return 1;
}

static int handle_account_passkey_item(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                                       const fg_principal *pr, const char *cred_id_b64) {
	pthread_rwlock_rdlock(&ctx->cfg_lock);
	fg_passkey_config pk = ctx->passkeys;
	pthread_rwlock_unlock(&ctx->cfg_lock);
	if (!pk.enabled) {
		fg_write_err(resp, 404, "passkeys_disabled", "Passkeys are not enabled");
		return 1;
	}

	uint8_t cred_id[256];
	size_t cred_len = 0;
	if (!cred_id_b64 || !*cred_id_b64 ||
	    fg_b64_url_raw_decode(cred_id_b64, strlen(cred_id_b64), cred_id, sizeof(cred_id), &cred_len) != 0 ||
	    cred_len == 0) {
		fg_write_err(resp, 404, "passkey_not_found", "Passkey was not found");
		return 1;
	}
	char cred_hex[513];
	fg_hex_encode(cred_id, cred_len, cred_hex);

	if (strcmp(req->method, "PATCH") == 0) {
		const char *body = req->body ? (const char *)req->body : "";
		char raw_name[128] = "", name[64] = "";
		if (fg_json_get_string(body, req->body_len, "name", raw_name, sizeof(raw_name)) != 0 ||
		    validate_passkey_name(raw_name, name) != 0) {
			fg_write_err(resp, 400, "invalid_passkey_name", "Passkey name must be 1 to 32 characters");
			return 1;
		}
		if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
			fg_write_err(resp, 503, "unavailable", "Database unavailable");
			return 1;
		}
		fg_pg_result r;
		memset(&r, 0, sizeof(r));
		const char *p[4] = { pr->account_id, pk.rp_id, cred_hex, name };
		int qrc = fg_pg_exec(ctx,
		    "UPDATE passkey_credentials SET name = $4, updated_at = now() "
		    "WHERE account_id = $1 AND rp_id = $2 AND credential_id = decode($3, 'hex') RETURNING name",
		    4, p, &r);
		size_t rows = r.row_count;
		fg_pg_result_free(&r);
		if (qrc != 0) {
			fg_write_err(resp, 503, "unavailable", "Could not rename passkey");
			return 1;
		}
		if (rows == 0) {
			fg_write_err(resp, 404, "passkey_not_found", "Passkey was not found");
			return 1;
		}
		fg_http_resp_set_json(resp, 200, "{\"updated\":true}");
		return 1;
	}

	if (strcmp(req->method, "DELETE") == 0) {
		if (!ctx->env.pg || !ctx->env.pg->ops || !ctx->env.pg->ops->exec_params) {
			fg_write_err(resp, 503, "unavailable", "Database unavailable");
			return 1;
		}
		fg_pg_result r;
		memset(&r, 0, sizeof(r));
		const char *p[3] = { pr->account_id, pk.rp_id, cred_hex };
		int qrc = fg_pg_exec(ctx,
		    "DELETE FROM passkey_credentials "
		    "WHERE account_id = $1 AND rp_id = $2 AND credential_id = decode($3, 'hex') RETURNING name",
		    3, p, &r);
		size_t rows = r.row_count;
		fg_pg_result_free(&r);
		if (qrc != 0) {
			fg_write_err(resp, 503, "unavailable", "Could not delete passkey");
			return 1;
		}
		if (rows == 0) {
			fg_write_err(resp, 404, "passkey_not_found", "Passkey was not found");
			return 1;
		}
		fg_http_resp_set_json(resp, 200, "{\"updated\":true}");
		return 1;
	}

	fg_http_resp_add_header(resp, "Allow", "PATCH, DELETE");
	fg_write_err(resp, 405, "method_not_allowed", "Method not allowed");
	return 1;
}

int fg_accounts_handle_authed(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                              const char *path, const fg_principal *pr, const char *cip) {
	if (strcmp(path, "/v2/auth/logout") == 0) return handle_logout(ctx, req, resp, pr);
	if (strcmp(path, "/v2/auth/logout-all") == 0) return handle_logout_all(ctx, req, resp, pr);
	if (strcmp(path, "/v2/account") == 0) return handle_account_root(ctx, req, resp, pr);
	if (strcmp(path, "/v2/account/claim") == 0) return handle_account_claim(ctx, req, resp, pr, cip);
	if (strcmp(path, "/v2/account/username") == 0) return handle_account_username(ctx, req, resp, pr);
	if (strcmp(path, "/v2/account/password") == 0) return handle_account_password(ctx, req, resp, pr, cip);
	if (strcmp(path, "/v2/account/link-device") == 0) return handle_link_device(ctx, req, resp, pr);
	if (strcmp(path, "/v2/account/sessions") == 0) return handle_list_sessions(ctx, req, resp, pr);
	if (strncmp(path, "/v2/account/sessions/", 21) == 0) {
		const char *sid = path + 21;
		if (!*sid || strchr(sid, '/') != NULL) return 0;
		return handle_delete_session(ctx, req, resp, pr, sid);
	}
	if (strcmp(path, "/v2/account/passkeys") == 0) return handle_account_passkeys_list(ctx, req, resp, pr);
	if (strcmp(path, "/v2/account/passkeys/begin") == 0) return handle_account_passkeys_begin(ctx, req, resp, pr);
	if (strcmp(path, "/v2/account/passkeys/finish") == 0) return handle_account_passkeys_finish(ctx, req, resp, pr);
	if (strncmp(path, "/v2/account/passkeys/", 21) == 0) {
		const char *cid = path + 21;
		if (!*cid || strchr(cid, '/') != NULL) return 0;
		return handle_account_passkey_item(ctx, req, resp, pr, cid);
	}
	return 0;
}
