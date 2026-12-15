/*
 * src/c/auth.c - Zero-alloc HMAC-SHA256 access tokens, refresh token digests,
 * IP digests, and Redis session + per-account revocation checks.
 */
#include "internal.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

int fg_token_mgr_init(fg_token_mgr *tm, const char *secret_hex, int access_ttl_sec, int refresh_ttl_sec) {
	if (!tm || !secret_hex || !*secret_hex) return -1;
	memset(tm, 0, sizeof(*tm));
	size_t klen = 0;
	if (fg_hex_decode(secret_hex, tm->signing_key, sizeof(tm->signing_key), &klen) != 0 || klen < 32) {
		return -1;
	}
	tm->signing_key_len = klen;
	uint8_t sum[32];
	fg_sha256(tm->signing_key, klen, sum);
	fg_hex_encode(sum, 4, tm->key_id);
	tm->access_ttl_sec = access_ttl_sec > 0 ? access_ttl_sec : 900;
	tm->refresh_ttl_sec = refresh_ttl_sec > 0 ? refresh_ttl_sec : (90 * 86400);
	return 0;
}

static void sign_access_payload(const fg_token_mgr *tm, const uint8_t *payload, size_t len, uint8_t mac[32]) {
	static const uint8_t PREFIX[] = "fg-api/access/v1:";
	fg_hmac_sha256_two(tm->signing_key, tm->signing_key_len, PREFIX, sizeof(PREFIX) - 1, payload, len, mac);
}

int fg_token_mint_access(const fg_token_mgr *tm, const fg_principal *p, int64_t now_sec,
                         char *out_token, size_t out_cap, int64_t *exp_out) {
	if (!tm || !p || !p->account_id[0] || !p->session_id[0] || !out_token) return -1;
	int64_t exp = now_sec + (int64_t)tm->access_ttl_sec;
	char payload[512];
	int n = snprintf(payload, sizeof(payload),
	                 "{\"sub\":\"%s\",\"sid\":\"%s\",\"anon\":%s,\"iat\":%lld,\"exp\":%lld,\"kid\":\"%s\"}",
	                 p->account_id, p->session_id, p->is_anonymous ? "true" : "false",
	                 (long long)now_sec, (long long)exp, tm->key_id);
	if (n <= 0 || (size_t)n >= sizeof(payload)) return -1;

	uint8_t mac[32];
	sign_access_payload(tm, (const uint8_t *)payload, (size_t)n, mac);

	char b64_pay[768];
	char b64_mac[64];
	size_t p_len = fg_b64_url_raw_encode((const uint8_t *)payload, (size_t)n, b64_pay, sizeof(b64_pay));
	size_t m_len = fg_b64_url_raw_encode(mac, sizeof(mac), b64_mac, sizeof(b64_mac));
	if (p_len == 0 || m_len == 0 || p_len + 1 + m_len + 1 > out_cap) return -1;
	memcpy(out_token, b64_pay, p_len);
	out_token[p_len] = '.';
	memcpy(out_token + p_len + 1, b64_mac, m_len);
	out_token[p_len + 1 + m_len] = '\0';
	if (exp_out) *exp_out = exp;
	return 0;
}

int fg_token_verify_access(const fg_token_mgr *tm, const char *token, int64_t now_sec,
                           fg_redis_client *redis, fg_principal *out) {
	if (!tm || !token || !*token || !out) return -1;
	const char *dot = strchr(token, '.');
	if (!dot || strchr(dot + 1, '.') != NULL) return -1;
	size_t p_b64_len = (size_t)(dot - token);
	size_t m_b64_len = strlen(dot + 1);
	if (p_b64_len == 0 || m_b64_len == 0) return -1;

	uint8_t payload[1024];
	size_t payload_len = 0;
	if (fg_b64_url_raw_decode(token, p_b64_len, payload, sizeof(payload) - 1, &payload_len) != 0) return -1;
	payload[payload_len] = '\0';

	uint8_t provided_mac[64];
	size_t provided_len = 0;
	if (fg_b64_url_raw_decode(dot + 1, m_b64_len, provided_mac, sizeof(provided_mac), &provided_len) != 0 ||
	    provided_len != 32) {
		return -1;
	}

	uint8_t expected_mac[32];
	sign_access_payload(tm, payload, payload_len, expected_mac);
	if (!fg_ct_equal(provided_mac, expected_mac, 32)) return -1;

	fg_principal p;
	memset(&p, 0, sizeof(p));
	int64_t exp = 0, iat = 0;
	bool anon = false;
	if (fg_json_get_string((const char *)payload, payload_len, "sub", p.account_id, sizeof(p.account_id)) != 0 ||
	    !p.account_id[0]) {
		return -1;
	}
	if (fg_json_get_string((const char *)payload, payload_len, "sid", p.session_id, sizeof(p.session_id)) != 0 ||
	    !p.session_id[0]) {
		return -1;
	}
	if (fg_json_get_int64((const char *)payload, payload_len, "exp", &exp) != 0) return -1;
	fg_json_get_int64((const char *)payload, payload_len, "iat", &iat);
	if (fg_json_get_bool((const char *)payload, payload_len, "anon", &anon) == 0) p.is_anonymous = anon;
	if (now_sec >= exp) return -2; // Expired

	if (redis && redis->ops && redis->ops->get) {
		char rkey[128];
		snprintf(rkey, sizeof(rkey), "fg:session:%s:revoked", p.session_id);
		char *val = NULL;
		size_t vlen = 0;
		int rc = redis->ops->get(redis->impl, rkey, &val, &vlen);
		free(val);
		if (rc != 0) return -3; // Revoked (rc == 1) or Redis error (rc < 0, fail-closed)

		// Also check account-wide logout-all cutoff timestamp.
		snprintf(rkey, sizeof(rkey), "fg:account:%s:revoked_before", p.account_id);
		val = NULL;
		vlen = 0;
		rc = redis->ops->get(redis->impl, rkey, &val, &vlen);
		if (rc < 0) {
			free(val);
			return -3; // Fail closed on Redis error
		}
		if (rc == 1 && val) {
			int64_t cutoff = strtoll(val, NULL, 10);
			free(val);
			if (iat <= cutoff) return -3;
		} else {
			free(val);
		}
	}

	*out = p;
	return 0;
}

void fg_token_refresh_digest(const char *plain, uint8_t out_digest[32]) {
	static const uint8_t PREFIX[] = "fg-api/refresh/v1:";
	size_t slen = plain ? strlen(plain) : 0;
	fg_sha256_two(PREFIX, sizeof(PREFIX) - 1, (const uint8_t *)(plain ? plain : ""), slen, out_digest);
}

int fg_token_new_refresh(char *out_plain, size_t plain_cap, uint8_t out_digest[32]) {
	uint8_t raw[32];
	if (fg_random_bytes(raw, sizeof(raw)) != 0) return -1;
	size_t n = fg_b64_url_raw_encode(raw, sizeof(raw), out_plain, plain_cap);
	if (n == 0) return -1;
	fg_token_refresh_digest(out_plain, out_digest);
	return 0;
}

void fg_ip_digest(const char *ip, uint8_t out_digest[32]) {
	static const uint8_t PREFIX[] = "fg-api/ip/v1:";
	size_t slen = ip ? strlen(ip) : 0;
	fg_sha256_two(PREFIX, sizeof(PREFIX) - 1, (const uint8_t *)(ip ? ip : ""), slen, out_digest);
}

int fg_session_revoke(fg_redis_client *redis, const char *session_id, int ttl_sec) {
	if (!session_id || !*session_id || ttl_sec <= 0) return -1;
	if (!redis || !redis->ops || !redis->ops->set) return 0;
	char rkey[128];
	snprintf(rkey, sizeof(rkey), "fg:session:%s:revoked", session_id);
	return redis->ops->set(redis->impl, rkey, "1", 1, (uint64_t)ttl_sec * 1000u);
}

int fg_account_revoke_all(fg_redis_client *redis, const char *account_id, int64_t now_sec, int ttl_sec) {
	if (!account_id || !*account_id || ttl_sec <= 0) return -1;
	if (!redis || !redis->ops || !redis->ops->set) return 0;
	char rkey[128];
	char ts[32];
	snprintf(rkey, sizeof(rkey), "fg:account:%s:revoked_before", account_id);
	int n = snprintf(ts, sizeof(ts), "%lld", (long long)now_sec);
	if (n <= 0) return -1;
	return redis->ops->set(redis->impl, rkey, ts, (size_t)n, (uint64_t)ttl_sec * 1000u);
}
