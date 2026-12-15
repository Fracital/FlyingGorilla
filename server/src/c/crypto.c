/*
 * src/c/crypto.c - Pure C11 SHA-256, zero-alloc two-chunk HMAC-SHA256, Base64 (std & url, raw),
 * hex, CSPRNG UUIDv4, constant-time compare, identifier validation, and strict JSON extractors.
 */
#include "internal.h"

#include <ctype.h>
#include <errno.h>
#include <fcntl.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#if defined(__linux__)
#include <sys/random.h>
#endif

// ---- SHA-256 (FIPS 180-4) --------------------------------------------------------------------

static const uint32_t SHA256_K[64] = {
	0x428a2f98u, 0x71374491u, 0xb5c0fbcfu, 0xe9b5dba5u, 0x3956c25bu, 0x59f111f1u, 0x923f82a4u, 0xab1c5ed5u,
	0xd807aa98u, 0x12835b01u, 0x243185beu, 0x550c7dc3u, 0x72be5d74u, 0x80deb1feu, 0x9bdc06a7u, 0xc19bf174u,
	0xe49b69c1u, 0xefbe4786u, 0x0fc19dc6u, 0x240ca1ccu, 0x2de92c6fu, 0x4a7484aau, 0x5cb0a9dcu, 0x76f988dau,
	0x983e5152u, 0xa831c66du, 0xb00327c8u, 0xbf597fc7u, 0xc6e00bf3u, 0xd5a79147u, 0x06ca6351u, 0x14292967u,
	0x27b70a85u, 0x2e1b2138u, 0x4d2c6dfcu, 0x53380d13u, 0x650a7354u, 0x766a0abbu, 0x81c2c92eu, 0x92722c85u,
	0xa2bfe8a1u, 0xa81a664bu, 0xc24b8b70u, 0xc76c51a3u, 0xd192e819u, 0xd6990624u, 0xf40e3585u, 0x106aa070u,
	0x19a4c116u, 0x1e376c08u, 0x2748774cu, 0x34b0bcb5u, 0x391c0cb3u, 0x4ed8aa4au, 0x5b9cca4fu, 0x682e6ff3u,
	0x748f82eeu, 0x78a5636fu, 0x84c87814u, 0x8cc70208u, 0x90befffau, 0xa4506cebu, 0xbef9a3f7u, 0xc67178f2u
};

static inline uint32_t rotr32(uint32_t x, unsigned n) {
	return (x >> n) | (x << (32u - n));
}

static inline uint32_t load_be32(const uint8_t *p) {
	return ((uint32_t)p[0] << 24) | ((uint32_t)p[1] << 16) | ((uint32_t)p[2] << 8) | (uint32_t)p[3];
}

static inline void store_be32(uint8_t *p, uint32_t v) {
	p[0] = (uint8_t)(v >> 24);
	p[1] = (uint8_t)(v >> 16);
	p[2] = (uint8_t)(v >> 8);
	p[3] = (uint8_t)(v);
}

typedef struct sha256_ctx {
	uint32_t h[8];
	uint64_t total_len;
	uint8_t buf[64];
	size_t buf_len;
} sha256_ctx;

static void sha256_compress(sha256_ctx *c, const uint8_t block[64]) {
	uint32_t w[64];
	for (int i = 0; i < 16; i++) w[i] = load_be32(block + i * 4);
	for (int i = 16; i < 64; i++) {
		uint32_t s0 = rotr32(w[i - 15], 7) ^ rotr32(w[i - 15], 18) ^ (w[i - 15] >> 3);
		uint32_t s1 = rotr32(w[i - 2], 17) ^ rotr32(w[i - 2], 19) ^ (w[i - 2] >> 10);
		w[i] = w[i - 16] + s0 + w[i - 7] + s1;
	}
	uint32_t a = c->h[0], b = c->h[1], g = c->h[2], d = c->h[3];
	uint32_t e = c->h[4], f = c->h[5], j = c->h[6], k = c->h[7];
	for (int i = 0; i < 64; i++) {
		uint32_t S1 = rotr32(e, 6) ^ rotr32(e, 11) ^ rotr32(e, 25);
		uint32_t ch = (e & f) ^ ((~e) & j);
		uint32_t t1 = k + S1 + ch + SHA256_K[i] + w[i];
		uint32_t S0 = rotr32(a, 2) ^ rotr32(a, 13) ^ rotr32(a, 22);
		uint32_t maj = (a & b) ^ (a & g) ^ (b & g);
		uint32_t t2 = S0 + maj;
		k = j;
		j = f;
		f = e;
		e = d + t1;
		d = g;
		g = b;
		b = a;
		a = t1 + t2;
	}
	c->h[0] += a;
	c->h[1] += b;
	c->h[2] += g;
	c->h[3] += d;
	c->h[4] += e;
	c->h[5] += f;
	c->h[6] += j;
	c->h[7] += k;
}

static void sha256_init(sha256_ctx *c) {
	c->h[0] = 0x6a09e667u;
	c->h[1] = 0xbb67ae85u;
	c->h[2] = 0x3c6ef372u;
	c->h[3] = 0xa54ff53au;
	c->h[4] = 0x510e527fu;
	c->h[5] = 0x9b05688cu;
	c->h[6] = 0x1f83d9abu;
	c->h[7] = 0x5be0cd19u;
	c->total_len = 0;
	c->buf_len = 0;
}

static void sha256_update(sha256_ctx *c, const uint8_t *data, size_t len) {
	if (!data || len == 0) return;
	c->total_len += (uint64_t)len;
	if (c->buf_len > 0) {
		size_t need = 64 - c->buf_len;
		if (len < need) {
			memcpy(c->buf + c->buf_len, data, len);
			c->buf_len += len;
			return;
		}
		memcpy(c->buf + c->buf_len, data, need);
		sha256_compress(c, c->buf);
		data += need;
		len -= need;
		c->buf_len = 0;
	}
	while (len >= 64) {
		sha256_compress(c, data);
		data += 64;
		len -= 64;
	}
	if (len > 0) {
		memcpy(c->buf, data, len);
		c->buf_len = len;
	}
}

static void sha256_final(sha256_ctx *c, uint8_t out[32]) {
	uint64_t bits = c->total_len * 8u;
	uint8_t pad[64];
	memset(pad, 0, sizeof(pad));
	pad[0] = 0x80u;
	size_t pad_len = (c->buf_len < 56) ? (56 - c->buf_len) : (120 - c->buf_len);
	sha256_update(c, pad, pad_len);
	uint8_t len_be[8];
	store_be32(len_be, (uint32_t)(bits >> 32));
	store_be32(len_be + 4, (uint32_t)(bits & 0xffffffffu));
	sha256_update(c, len_be, 8);
	for (int i = 0; i < 8; i++) store_be32(out + i * 4, c->h[i]);
}

void fg_sha256(const uint8_t *data, size_t len, uint8_t out[32]) {
	sha256_ctx c;
	sha256_init(&c);
	sha256_update(&c, data, len);
	sha256_final(&c, out);
}

void fg_sha256_two(const uint8_t *a, size_t alen, const uint8_t *b, size_t blen, uint8_t out[32]) {
	sha256_ctx c;
	sha256_init(&c);
	sha256_update(&c, a, alen);
	sha256_update(&c, b, blen);
	sha256_final(&c, out);
}

void fg_hmac_sha256_two(const uint8_t *key, size_t key_len, const uint8_t *a, size_t alen,
                        const uint8_t *b, size_t blen, uint8_t out[32]) {
	uint8_t k[64];
	memset(k, 0, sizeof(k));
	if (key_len > 64) {
		fg_sha256(key, key_len, k);
	} else if (key && key_len > 0) {
		memcpy(k, key, key_len);
	}
	uint8_t ipad[64], opad[64];
	for (int i = 0; i < 64; i++) {
		ipad[i] = k[i] ^ 0x36u;
		opad[i] = k[i] ^ 0x5cu;
	}
	sha256_ctx inner;
	sha256_init(&inner);
	sha256_update(&inner, ipad, 64);
	sha256_update(&inner, a, alen);
	sha256_update(&inner, b, blen);
	uint8_t inner_hash[32];
	sha256_final(&inner, inner_hash);

	sha256_ctx outer;
	sha256_init(&outer);
	sha256_update(&outer, opad, 64);
	sha256_update(&outer, inner_hash, 32);
	sha256_final(&outer, out);
}

void fg_hmac_sha256(const uint8_t *key, size_t key_len, const uint8_t *data, size_t len, uint8_t out[32]) {
	fg_hmac_sha256_two(key, key_len, data, len, NULL, 0, out);
}

int fg_ct_equal(const uint8_t *a, const uint8_t *b, size_t len) {
	uint8_t diff = 0;
	for (size_t i = 0; i < len; i++) diff |= (uint8_t)(a[i] ^ b[i]);
	return diff == 0;
}

void fg_hex_encode(const uint8_t *in, size_t len, char *out) {
	static const char HEX[16] = "0123456789abcdef";
	for (size_t i = 0; i < len; i++) {
		out[i * 2] = HEX[(in[i] >> 4) & 0x0fu];
		out[i * 2 + 1] = HEX[in[i] & 0x0fu];
	}
	out[len * 2] = '\0';
}

static int hex_nibble(char c) {
	if (c >= '0' && c <= '9') return c - '0';
	if (c >= 'a' && c <= 'f') return c - 'a' + 10;
	if (c >= 'A' && c <= 'F') return c - 'A' + 10;
	return -1;
}

int fg_hex_decode(const char *hex, uint8_t *out, size_t max_out, size_t *out_len) {
	if (!hex || !out) return -1;
	size_t n = strlen(hex);
	if ((n & 1u) != 0 || n / 2 > max_out) return -1;
	for (size_t i = 0; i < n; i += 2) {
		int hi = hex_nibble(hex[i]);
		int lo = hex_nibble(hex[i + 1]);
		if (hi < 0 || lo < 0) return -1;
		out[i / 2] = (uint8_t)((hi << 4) | lo);
	}
	if (out_len) *out_len = n / 2;
	return 0;
}

int fg_random_bytes(uint8_t *out, size_t len) {
	if (!out || len == 0) return 0;
	size_t done = 0;
#if defined(__linux__)
	while (done < len) {
		ssize_t r = getrandom(out + done, len - done, 0);
		if (r < 0) {
			if (errno == EINTR) continue;
			break;
		}
		done += (size_t)r;
	}
	if (done == len) return 0;
#endif
	int fd = open("/dev/urandom", O_RDONLY);
	if (fd < 0) return -1;
	while (done < len) {
		ssize_t r = read(fd, out + done, len - done);
		if (r < 0) {
			if (errno == EINTR) continue;
			close(fd);
			return -1;
		}
		if (r == 0) {
			close(fd);
			return -1;
		}
		done += (size_t)r;
	}
	close(fd);
	return 0;
}

int fg_uuid_v4(char out[37]) {
	uint8_t raw[16];
	if (fg_random_bytes(raw, sizeof(raw)) != 0) return -1;
	raw[6] = (uint8_t)((raw[6] & 0x0fu) | 0x40u);
	raw[8] = (uint8_t)((raw[8] & 0x3fu) | 0x80u);
	char h[33];
	fg_hex_encode(raw, 16, h);
	snprintf(out, 37, "%.8s-%.4s-%.4s-%.4s-%.12s", h, h + 8, h + 12, h + 16, h + 20);
	return 0;
}

int fg_valid_id(const char *s, size_t max_len) {
	if (!s || !*s || max_len == 0) return 0;
	size_t n = 0;
	for (const char *p = s; *p; p++, n++) {
		char c = *p;
		if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
		      (c >= '0' && c <= '9') || c == '_' || c == '-')) {
			return 0;
		}
	}
	return n > 0 && n <= max_len;
}

// ---- Base64 (raw std & raw url) --------------------------------------------------------------

static size_t b64_encode_alphabet(const char *alpha, const uint8_t *in, size_t len, char *out, size_t out_cap) {
	size_t needed = (len * 4 + 2) / 3;
	if (needed + 1 > out_cap) return 0;
	size_t i = 0, j = 0;
	while (i + 3 <= len) {
		uint32_t v = ((uint32_t)in[i] << 16) | ((uint32_t)in[i + 1] << 8) | (uint32_t)in[i + 2];
		out[j++] = alpha[(v >> 18) & 0x3fu];
		out[j++] = alpha[(v >> 12) & 0x3fu];
		out[j++] = alpha[(v >> 6) & 0x3fu];
		out[j++] = alpha[v & 0x3fu];
		i += 3;
	}
	size_t rem = len - i;
	if (rem == 1) {
		uint32_t v = (uint32_t)in[i] << 16;
		out[j++] = alpha[(v >> 18) & 0x3fu];
		out[j++] = alpha[(v >> 12) & 0x3fu];
	} else if (rem == 2) {
		uint32_t v = ((uint32_t)in[i] << 16) | ((uint32_t)in[i + 1] << 8);
		out[j++] = alpha[(v >> 18) & 0x3fu];
		out[j++] = alpha[(v >> 12) & 0x3fu];
		out[j++] = alpha[(v >> 6) & 0x3fu];
	}
	out[j] = '\0';
	return j;
}

static int b64_decode_char(char c, int is_url) {
	if (c >= 'A' && c <= 'Z') return c - 'A';
	if (c >= 'a' && c <= 'z') return c - 'a' + 26;
	if (c >= '0' && c <= '9') return c - '0' + 52;
	if (is_url) {
		if (c == '-') return 62;
		if (c == '_') return 63;
	} else {
		if (c == '+') return 62;
		if (c == '/') return 63;
	}
	return -1;
}

static int b64_decode_raw(int is_url, const char *in, size_t len, uint8_t *out, size_t out_cap, size_t *out_len) {
	if (!in || !out) return -1;
	if ((len % 4) == 1) return -1;
	size_t dec_len = (len / 4) * 3 + (len % 4 == 2 ? 1 : (len % 4 == 3 ? 2 : 0));
	if (dec_len > out_cap) return -1;
	size_t i = 0, j = 0;
	while (i + 4 <= len) {
		int a = b64_decode_char(in[i], is_url);
		int b = b64_decode_char(in[i + 1], is_url);
		int c = b64_decode_char(in[i + 2], is_url);
		int d = b64_decode_char(in[i + 3], is_url);
		if (a < 0 || b < 0 || c < 0 || d < 0) return -1;
		uint32_t v = ((uint32_t)a << 18) | ((uint32_t)b << 12) | ((uint32_t)c << 6) | (uint32_t)d;
		out[j++] = (uint8_t)(v >> 16);
		out[j++] = (uint8_t)(v >> 8);
		out[j++] = (uint8_t)v;
		i += 4;
	}
	size_t rem = len - i;
	if (rem == 2) {
		int a = b64_decode_char(in[i], is_url);
		int b = b64_decode_char(in[i + 1], is_url);
		if (a < 0 || b < 0 || (b & 0x0f) != 0) return -1;
		out[j++] = (uint8_t)((a << 2) | (b >> 4));
	} else if (rem == 3) {
		int a = b64_decode_char(in[i], is_url);
		int b = b64_decode_char(in[i + 1], is_url);
		int c = b64_decode_char(in[i + 2], is_url);
		if (a < 0 || b < 0 || c < 0 || (c & 0x03) != 0) return -1;
		uint32_t v = ((uint32_t)a << 12) | ((uint32_t)b << 6) | (uint32_t)c;
		out[j++] = (uint8_t)(v >> 10);
		out[j++] = (uint8_t)(v >> 2);
	}
	if (out_len) *out_len = j;
	return 0;
}

size_t fg_b64_std_raw_encode(const uint8_t *in, size_t len, char *out, size_t out_cap) {
	static const char STD_ALPHA[65] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
	return b64_encode_alphabet(STD_ALPHA, in, len, out, out_cap);
}

int fg_b64_std_raw_decode(const char *in, size_t len, uint8_t *out, size_t out_cap, size_t *out_len) {
	return b64_decode_raw(0, in, len, out, out_cap, out_len);
}

size_t fg_b64_url_raw_encode(const uint8_t *in, size_t len, char *out, size_t out_cap) {
	static const char URL_ALPHA[65] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
	return b64_encode_alphabet(URL_ALPHA, in, len, out, out_cap);
}

int fg_b64_url_raw_decode(const char *in, size_t len, uint8_t *out, size_t out_cap, size_t *out_len) {
	return b64_decode_raw(1, in, len, out, out_cap, out_len);
}

// ---- Depth-aware top-level JSON extractor ----------------------------------------------------

static void skip_ws(const char *s, size_t len, size_t *pos) {
	while (*pos < len && (s[*pos] == ' ' || s[*pos] == '\t' || s[*pos] == '\r' || s[*pos] == '\n')) (*pos)++;
}

static int skip_string(const char *s, size_t len, size_t *pos) {
	if (*pos >= len || s[*pos] != '"') return -1;
	(*pos)++;
	while (*pos < len) {
		char c = s[*pos];
		if (c == '\\') {
			if (*pos + 1 >= len) return -1;
			(*pos) += 2;
			continue;
		}
		if (c == '"') {
			(*pos)++;
			return 0;
		}
		(*pos)++;
	}
	return -1;
}

static int skip_value(const char *s, size_t len, size_t *pos) {
	skip_ws(s, len, pos);
	if (*pos >= len) return -1;
	char c = s[*pos];
	if (c == '"') return skip_string(s, len, pos);
	if (c == '{' || c == '[') {
		int depth = 0;
		while (*pos < len) {
			char ch = s[*pos];
			if (ch == '"') {
				if (skip_string(s, len, pos) != 0) return -1;
				continue;
			}
			if (ch == '{' || ch == '[') depth++;
			else if (ch == '}' || ch == ']') {
				depth--;
				(*pos)++;
				if (depth == 0) return 0;
				continue;
			}
			(*pos)++;
		}
		return -1;
	}
	while (*pos < len && s[*pos] != ',' && s[*pos] != '}' && s[*pos] != ']' &&
	       s[*pos] != ' ' && s[*pos] != '\t' && s[*pos] != '\r' && s[*pos] != '\n') {
		(*pos)++;
	}
	return 0;
}

int fg_json_get_raw(const char *json, size_t len, const char *key, const char **val_out, size_t *val_len_out) {
	if (!json || !key || !val_out || !val_len_out) return -1;
	size_t key_len = strlen(key);
	size_t pos = 0;
	skip_ws(json, len, &pos);
	if (pos >= len || json[pos] != '{') return -1;
	pos++;
	while (pos < len) {
		skip_ws(json, len, &pos);
		if (pos >= len) return -1;
		if (json[pos] == '}') return -1;
		if (json[pos] != '"') return -1;
		size_t kstart = pos + 1;
		if (skip_string(json, len, &pos) != 0) return -1;
		size_t kend = pos - 1;
		skip_ws(json, len, &pos);
		if (pos >= len || json[pos] != ':') return -1;
		pos++;
		skip_ws(json, len, &pos);
		size_t vstart = pos;
		if (skip_value(json, len, &pos) != 0) return -1;
		size_t vend = pos;
		if ((kend - kstart) == key_len && memcmp(json + kstart, key, key_len) == 0) {
			*val_out = json + vstart;
			*val_len_out = vend - vstart;
			return 0;
		}
		skip_ws(json, len, &pos);
		if (pos < len && json[pos] == ',') {
			pos++;
			continue;
		}
		if (pos < len && json[pos] == '}') return -1;
		return -1;
	}
	return -1;
}

int fg_json_get_string(const char *json, size_t len, const char *key, char *out, size_t out_cap) {
	const char *val = NULL;
	size_t vlen = 0;
	if (fg_json_get_raw(json, len, key, &val, &vlen) != 0) return -1;
	if (vlen < 2 || val[0] != '"' || val[vlen - 1] != '"') return -1;
	size_t j = 0;
	for (size_t i = 1; i + 1 < vlen; i++) {
		char c = val[i];
		if (c == '\\' && i + 2 < vlen) {
			i++;
			switch (val[i]) {
			case '"': c = '"'; break;
			case '\\': c = '\\'; break;
			case '/': c = '/'; break;
			case 'n': c = '\n'; break;
			case 'r': c = '\r'; break;
			case 't': c = '\t'; break;
			default: c = val[i]; break;
			}
		}
		if (j + 1 >= out_cap) return -1;
		out[j++] = c;
	}
	out[j] = '\0';
	return 0;
}

int fg_json_get_int64(const char *json, size_t len, const char *key, int64_t *out) {
	const char *val = NULL;
	size_t vlen = 0;
	if (fg_json_get_raw(json, len, key, &val, &vlen) != 0) return -1;
	if (vlen == 0 || vlen >= 64) return -1;
	if (val[0] != '-' && (val[0] < '0' || val[0] > '9')) return -1;
	char buf[64];
	memcpy(buf, val, vlen);
	buf[vlen] = '\0';
	char *end = NULL;
	errno = 0;
	long long v = strtoll(buf, &end, 10);
	if (errno != 0 || !end || *end != '\0') return -1;
	*out = (int64_t)v;
	return 0;
}

int fg_json_get_double(const char *json, size_t len, const char *key, double *out) {
	const char *val = NULL;
	size_t vlen = 0;
	if (fg_json_get_raw(json, len, key, &val, &vlen) != 0) return -1;
	if (vlen == 0 || vlen >= 64) return -1;
	// Strict JSON number: must start with '-' or digit; reject NaN, Inf, hex floats.
	if (val[0] != '-' && (val[0] < '0' || val[0] > '9')) return -1;
	for (size_t i = 0; i < vlen; i++) {
		char c = val[i];
		if (!((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')) {
			return -1;
		}
	}
	char buf[64];
	memcpy(buf, val, vlen);
	buf[vlen] = '\0';
	char *end = NULL;
	errno = 0;
	double v = strtod(buf, &end);
	if (errno != 0 || !end || *end != '\0' || !isfinite(v)) return -1;
	*out = v;
	return 0;
}

int fg_json_get_bool(const char *json, size_t len, const char *key, bool *out) {
	const char *val = NULL;
	size_t vlen = 0;
	if (fg_json_get_raw(json, len, key, &val, &vlen) != 0) return -1;
	if (vlen == 4 && memcmp(val, "true", 4) == 0) {
		*out = true;
		return 0;
	}
	if (vlen == 5 && memcmp(val, "false", 5) == 0) {
		*out = false;
		return 0;
	}
	return -1;
}

size_t fg_json_escape(const char *in, char *out, size_t out_cap) {
	if (!in || !out || out_cap == 0) return 0;
	size_t j = 0;
	for (const unsigned char *p = (const unsigned char *)in; *p; p++) {
		unsigned char c = *p;
		const char *esc = NULL;
		if (c == '"') esc = "\\\"";
		else if (c == '\\') esc = "\\\\";
		else if (c == '\n') esc = "\\n";
		else if (c == '\r') esc = "\\r";
		else if (c == '\t') esc = "\\t";
		if (esc) {
			size_t elen = strlen(esc);
			if (j + elen >= out_cap) break;
			memcpy(out + j, esc, elen);
			j += elen;
		} else if (c < 0x20u) {
			if (j + 6 >= out_cap) break;
			snprintf(out + j, out_cap - j, "\\u%04x", (unsigned)c);
			j += 6;
		} else {
			if (j + 1 >= out_cap) break;
			out[j++] = (char)c;
		}
	}
	out[j] = '\0';
	return j;
}
