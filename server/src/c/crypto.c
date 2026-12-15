/*
 * src/c/crypto.c - Pure C11 SHA-256, zero-alloc two-chunk HMAC-SHA256, Base64 (std & url, raw),
 * hex, CSPRNG UUIDv4, constant-time compare, identifier validation, and strict JSON extractors.
 */
#include "internal.h"

#include <ctype.h>
#include <dlfcn.h>
#include <errno.h>
#include <fcntl.h>
#include <math.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <strings.h>
#include <unistd.h>

#if defined(FG_HAVE_OPENSSL) && FG_HAVE_OPENSSL
#include <openssl/bn.h>
#include <openssl/core_names.h>
#include <openssl/evp.h>
#include <openssl/kdf.h>
#include <openssl/param_build.h>
#endif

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

int fg_valid_uuid(const char *s) {
	if (!s || strlen(s) != 36) return 0;
	for (size_t i = 0; i < 36; i++) {
		if (i == 8 || i == 13 || i == 18 || i == 23) {
			if (s[i] != '-') return 0;
		} else if (hex_nibble(s[i]) < 0) {
			return 0;
		}
	}
	return 1;
}

void fg_sb_init(fg_strbuf *sb, size_t initial_cap) {
	memset(sb, 0, sizeof(*sb));
	if (initial_cap < 64) initial_cap = 64;
	sb->data = malloc(initial_cap);
	if (!sb->data) {
		sb->oom = 1;
		return;
	}
	sb->cap = initial_cap;
	sb->data[0] = '\0';
}

void fg_sb_free(fg_strbuf *sb) {
	if (!sb) return;
	free(sb->data);
	sb->data = NULL;
	sb->len = 0;
	sb->cap = 0;
	sb->oom = 0;
}

static int sb_ensure(fg_strbuf *sb, size_t extra) {
	if (!sb || sb->oom) return -1;
	if (extra > SIZE_MAX - sb->len - 1) {
		sb->oom = 1;
		return -1;
	}
	size_t needed = sb->len + extra + 1;
	if (needed <= sb->cap) return 0;
	size_t ncap = sb->cap ? sb->cap : 64;
	while (ncap < needed) {
		if (ncap > SIZE_MAX / 2) {
			ncap = needed;
			break;
		}
		ncap *= 2;
	}
	char *nb = realloc(sb->data, ncap);
	if (!nb) {
		sb->oom = 1;
		return -1;
	}
	sb->data = nb;
	sb->cap = ncap;
	return 0;
}

int fg_sb_append_n(fg_strbuf *sb, const char *s, size_t n) {
	if (n == 0) return (sb && !sb->oom) ? 0 : -1;
	if (!s || sb_ensure(sb, n) != 0) return -1;
	memcpy(sb->data + sb->len, s, n);
	sb->len += n;
	sb->data[sb->len] = '\0';
	return 0;
}

int fg_sb_append(fg_strbuf *sb, const char *s) {
	if (!s) return 0;
	return fg_sb_append_n(sb, s, strlen(s));
}

int fg_sb_appendf(fg_strbuf *sb, const char *fmt, ...) {
	if (!sb || sb->oom) return -1;
	va_list ap, ap2;
	va_start(ap, fmt);
	va_copy(ap2, ap);
	int n = vsnprintf(NULL, 0, fmt, ap);
	va_end(ap);
	if (n < 0) {
		va_end(ap2);
		sb->oom = 1;
		return -1;
	}
	if (sb_ensure(sb, (size_t)n) != 0) {
		va_end(ap2);
		return -1;
	}
	vsnprintf(sb->data + sb->len, sb->cap - sb->len, fmt, ap2);
	va_end(ap2);
	sb->len += (size_t)n;
	return 0;
}

int fg_sb_append_json_str(fg_strbuf *sb, const char *s) {
	if (!sb || sb->oom) return -1;
	if (fg_sb_append_n(sb, "\"", 1) != 0) return -1;
	if (s) {
		for (const unsigned char *p = (const unsigned char *)s; *p; p++) {
			unsigned char c = *p;
			if (c == '"') {
				if (fg_sb_append_n(sb, "\\\"", 2) != 0) return -1;
			} else if (c == '\\') {
				if (fg_sb_append_n(sb, "\\\\", 2) != 0) return -1;
			} else if (c == '\n') {
				if (fg_sb_append_n(sb, "\\n", 2) != 0) return -1;
			} else if (c == '\r') {
				if (fg_sb_append_n(sb, "\\r", 2) != 0) return -1;
			} else if (c == '\t') {
				if (fg_sb_append_n(sb, "\\t", 2) != 0) return -1;
			} else if (c < 0x20u) {
				if (fg_sb_appendf(sb, "\\u%04x", (unsigned)c) != 0) return -1;
			} else {
				if (fg_sb_append_n(sb, (const char *)&c, 1) != 0) return -1;
			}
		}
	}
	return fg_sb_append_n(sb, "\"", 1);
}

int fg_json_iter_object(const char *json, size_t len, fg_json_iter_cb cb, void *ud) {
	if (!json || !cb) return -1;
	size_t pos = 0;
	skip_ws(json, len, &pos);
	if (pos >= len || json[pos] != '{') return -1;
	pos++;
	skip_ws(json, len, &pos);
	if (pos < len && json[pos] == '}') {
		pos++;
		skip_ws(json, len, &pos);
		return (pos == len) ? 0 : -1;
	}
	while (pos < len) {
		skip_ws(json, len, &pos);
		if (pos >= len || json[pos] != '"') return -1;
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
		int cbrc = cb(json + kstart, kend - kstart, json + vstart, vend - vstart, ud);
		if (cbrc != 0) return cbrc;
		skip_ws(json, len, &pos);
		if (pos < len && json[pos] == ',') {
			pos++;
			continue;
		}
		if (pos < len && json[pos] == '}') {
			pos++;
			skip_ws(json, len, &pos);
			return (pos == len) ? 0 : -1;
		}
		return -1;
	}
	return -1;
}

static int parse_hex4(const char *p, uint32_t *out) {
	uint32_t v = 0;
	for (int i = 0; i < 4; i++) {
		int nib = hex_nibble(p[i]);
		if (nib < 0) return -1;
		v = (v << 4) | (uint32_t)nib;
	}
	*out = v;
	return 0;
}

static int append_utf8(char *out, size_t out_cap, size_t *j, uint32_t cp) {
	if (cp <= 0x7Fu) {
		if (*j + 1 >= out_cap) return -1;
		out[(*j)++] = (char)cp;
	} else if (cp <= 0x7FFu) {
		if (*j + 2 >= out_cap) return -1;
		out[(*j)++] = (char)(0xC0u | (cp >> 6));
		out[(*j)++] = (char)(0x80u | (cp & 0x3Fu));
	} else if (cp <= 0xFFFFu) {
		if (*j + 3 >= out_cap) return -1;
		out[(*j)++] = (char)(0xE0u | (cp >> 12));
		out[(*j)++] = (char)(0x80u | ((cp >> 6) & 0x3Fu));
		out[(*j)++] = (char)(0x80u | (cp & 0x3Fu));
	} else if (cp <= 0x10FFFFu) {
		if (*j + 4 >= out_cap) return -1;
		out[(*j)++] = (char)(0xF0u | (cp >> 18));
		out[(*j)++] = (char)(0x80u | ((cp >> 12) & 0x3Fu));
		out[(*j)++] = (char)(0x80u | ((cp >> 6) & 0x3Fu));
		out[(*j)++] = (char)(0x80u | (cp & 0x3Fu));
	} else {
		return -1;
	}
	return 0;
}

int fg_json_unquote_string(const char *val, size_t vlen, char *out, size_t out_cap) {
	if (!val || !out || out_cap == 0) return -1;
	if (vlen < 2 || val[0] != '"' || val[vlen - 1] != '"') return -1;
	size_t j = 0;
	for (size_t i = 1; i + 1 < vlen; i++) {
		char c = val[i];
		if (c == '\\') {
			if (i + 2 >= vlen) return -1;
			i++;
			switch (val[i]) {
			case '"': c = '"'; break;
			case '\\': c = '\\'; break;
			case '/': c = '/'; break;
			case 'b': c = '\b'; break;
			case 'f': c = '\f'; break;
			case 'n': c = '\n'; break;
			case 'r': c = '\r'; break;
			case 't': c = '\t'; break;
			case 'u': {
				if (i + 4 >= vlen - 1) return -1;
				uint32_t cp = 0;
				if (parse_hex4(val + i + 1, &cp) != 0) return -1;
				i += 4;
				if (cp >= 0xD800u && cp <= 0xDBFFu && i + 6 < vlen - 1 &&
				    val[i + 1] == '\\' && val[i + 2] == 'u') {
					uint32_t lo = 0;
					if (parse_hex4(val + i + 3, &lo) == 0 && lo >= 0xDC00u && lo <= 0xDFFFu) {
						cp = 0x10000u + (((cp - 0xD800u) << 10) | (lo - 0xDC00u));
						i += 6;
					}
				}
				if (append_utf8(out, out_cap, &j, cp) != 0) return -1;
				continue;
			}
			default: c = val[i]; break;
			}
		}
		if (j + 1 >= out_cap) return -1;
		out[j++] = c;
	}
	out[j] = '\0';
	return 0;
}

int fg_json_get_string(const char *json, size_t len, const char *key, char *out, size_t out_cap) {
	const char *val = NULL;
	size_t vlen = 0;
	if (fg_json_get_raw(json, len, key, &val, &vlen) != 0) return -1;
	return fg_json_unquote_string(val, vlen, out, out_cap);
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

// ---- Username & Password validation + Argon2id -----------------------------------------------

static const char *COMMON_PASSWORDS[] = {
	"password", "password1", "password12", "password123",
	"1234567890", "12345678901", "123456789012",
	"qwertyuiop", "letmein123", "iloveyou123",
	"adminadmin", "welcome123", "flyinggorilla",
	"gorillagorilla", "changeme123", "passw0rd123",
};

static const char *RESERVED_USERNAMES[] = {
	"admin", "administrator", "root", "system", "support",
	"moderator", "staff", "official", "pinbit", "flyinggorilla",
	"gorillaeye", "api", "null", "undefined", "anonymous",
	"me", "self",
};

int fg_username_normalize(const char *in, char out[32]) {
	if (!in || !out) return -1;
	size_t len = strlen(in);
	size_t start = 0;
	while (start < len && (in[start] == ' ' || in[start] == '\t' || in[start] == '\r' || in[start] == '\n')) {
		start++;
	}
	while (len > start && (in[len - 1] == ' ' || in[len - 1] == '\t' || in[len - 1] == '\r' || in[len - 1] == '\n')) {
		len--;
	}
	size_t n = len - start;
	if (n < 3 || n > 20) return -1;
	for (size_t i = 0; i < n; i++) {
		char c = in[start + i];
		if (c >= 'A' && c <= 'Z') c = (char)(c - 'A' + 'a');
		if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')) return -1;
		out[i] = c;
	}
	out[n] = '\0';
	for (size_t i = 0; i < sizeof(RESERVED_USERNAMES) / sizeof(RESERVED_USERNAMES[0]); i++) {
		if (strcmp(out, RESERVED_USERNAMES[i]) == 0) return -2;
	}
	return 0;
}

static size_t utf8_rune_count(const char *s, size_t byte_len, int *has_control) {
	size_t runes = 0;
	const unsigned char *p = (const unsigned char *)s;
	size_t i = 0;
	*has_control = 0;
	while (i < byte_len) {
		unsigned char b = p[i];
		if (b < 0x80u) {
			if (b < 0x20u || b == 0x7Fu) *has_control = 1;
			i += 1;
		} else if ((b & 0xE0u) == 0xC0u && i + 1 < byte_len) {
			uint32_t cp = ((uint32_t)(b & 0x1Fu) << 6) | (uint32_t)(p[i + 1] & 0x3Fu);
			if (cp >= 0x80u && cp <= 0x9Fu) *has_control = 1;
			i += 2;
		} else if ((b & 0xF0u) == 0xE0u && i + 2 < byte_len) {
			i += 3;
		} else if ((b & 0xF8u) == 0xF0u && i + 3 < byte_len) {
			i += 4;
		} else {
			i += 1;
		}
		runes++;
	}
	return runes;
}

int fg_password_validate(const char *pw, char *err_msg, size_t err_cap) {
	if (!pw) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "password must be at least 10 characters");
		return -1;
	}
	size_t blen = strlen(pw);
	if (blen > 128) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "password must be at most 128 characters");
		return -1;
	}
	int has_ctrl = 0;
	size_t runes = utf8_rune_count(pw, blen, &has_ctrl);
	if (runes < 10) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "password must be at least 10 characters");
		return -1;
	}
	if (has_ctrl) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "password must not contain control characters");
		return -1;
	}
	for (size_t i = 0; i < sizeof(COMMON_PASSWORDS) / sizeof(COMMON_PASSWORDS[0]); i++) {
		if (strcasecmp(pw, COMMON_PASSWORDS[i]) == 0) {
			if (err_msg && err_cap) snprintf(err_msg, err_cap, "password is too common");
			return -1;
		}
	}
	return 0;
}

static int argon2id_raw_dlopen(const uint8_t *pw, size_t pw_len, const uint8_t *salt, size_t salt_len,
                               uint32_t t_cost, uint32_t m_cost, uint32_t lanes,
                               uint8_t *out, size_t out_len) {
	typedef int (*argon2id_hash_raw_fn)(uint32_t t_cost, uint32_t m_cost, uint32_t parallelism,
	                                    const void *pwd, size_t pwdlen, const void *salt, size_t saltlen,
	                                    void *hash, size_t hashlen);
	static pthread_mutex_t dl_mu = PTHREAD_MUTEX_INITIALIZER;
	static argon2id_hash_raw_fn fn = NULL;
	static int dl_tried = 0;

	pthread_mutex_lock(&dl_mu);
	if (!dl_tried) {
		dl_tried = 1;
		void *h = dlopen("libargon2.so.1", RTLD_LAZY);
		if (!h) h = dlopen("libargon2.so", RTLD_LAZY);
		if (h) {
			union {
				void *p;
				argon2id_hash_raw_fn f;
			} sym;
			sym.p = dlsym(h, "argon2id_hash_raw");
			fn = sym.f;
		}
	}
	argon2id_hash_raw_fn local_fn = fn;
	pthread_mutex_unlock(&dl_mu);

	if (!local_fn) return -1;
	return local_fn(t_cost, m_cost, lanes, pw, pw_len, salt, salt_len, out, out_len) == 0 ? 0 : -1;
}

static int argon2id_derive(const char *pw, const uint8_t *salt, size_t salt_len,
                           uint32_t t_cost, uint32_t m_cost, uint32_t lanes,
                           uint8_t *out, size_t out_len) {
	if (!pw || !salt || salt_len == 0 || !out || out_len == 0) return -1;
	size_t pw_len = strlen(pw);
#if defined(FG_HAVE_OPENSSL) && FG_HAVE_OPENSSL
	EVP_KDF *kdf = EVP_KDF_fetch(NULL, "ARGON2ID", NULL);
	if (kdf) {
		EVP_KDF_CTX *kctx = EVP_KDF_CTX_new(kdf);
		EVP_KDF_free(kdf);
		if (!kctx) return -1;
		uint8_t *pw_copy = malloc(pw_len ? pw_len : 1);
		uint8_t *salt_copy = malloc(salt_len);
		if (!pw_copy || !salt_copy) {
			free(pw_copy);
			free(salt_copy);
			EVP_KDF_CTX_free(kctx);
			return -1;
		}
		if (pw_len > 0) memcpy(pw_copy, pw, pw_len);
		memcpy(salt_copy, salt, salt_len);
		uint32_t version = 0x13u;
		uint32_t t_val = t_cost;
		uint32_t m_val = m_cost;
		uint32_t l_val = lanes;
		OSSL_PARAM params[7];
		params[0] = OSSL_PARAM_construct_octet_string(OSSL_KDF_PARAM_PASSWORD, pw_copy, pw_len);
		params[1] = OSSL_PARAM_construct_octet_string(OSSL_KDF_PARAM_SALT, salt_copy, salt_len);
		params[2] = OSSL_PARAM_construct_uint32(OSSL_KDF_PARAM_ITER, &t_val);
		params[3] = OSSL_PARAM_construct_uint32(OSSL_KDF_PARAM_ARGON2_MEMCOST, &m_val);
		params[4] = OSSL_PARAM_construct_uint32(OSSL_KDF_PARAM_ARGON2_LANES, &l_val);
		params[5] = OSSL_PARAM_construct_uint32(OSSL_KDF_PARAM_ARGON2_VERSION, &version);
		params[6] = OSSL_PARAM_construct_end();
		int rc = EVP_KDF_derive(kctx, out, out_len, params);
		if (pw_len > 0) memset(pw_copy, 0, pw_len);
		free(pw_copy);
		free(salt_copy);
		EVP_KDF_CTX_free(kctx);
		return (rc == 1) ? 0 : -1;
	}
#endif
	return argon2id_raw_dlopen((const uint8_t *)pw, pw_len, salt, salt_len, t_cost, m_cost, lanes, out, out_len);
}

int fg_argon2id_hash(const char *pw, const fg_argon2_params *params, char *out, size_t out_cap) {
	if (!pw || !params || !out || out_cap < 128) return -1;
	char msg[128];
	if (fg_password_validate(pw, msg, sizeof(msg)) != 0) return -2;

	uint32_t salt_len = params->salt_len ? params->salt_len : 16;
	uint32_t key_len = params->key_len ? params->key_len : 32;
	if (salt_len > 64 || key_len > 64) return -1;

	uint8_t salt[64];
	uint8_t key[64];
	if (fg_random_bytes(salt, salt_len) != 0) return -1;
	if (argon2id_derive(pw, salt, salt_len, params->time, params->memory_kib, params->threads,
	                    key, key_len) != 0) {
		return -1;
	}
	char salt_b64[128], key_b64[128];
	size_t sl = fg_b64_std_raw_encode(salt, salt_len, salt_b64, sizeof(salt_b64));
	size_t kl = fg_b64_std_raw_encode(key, key_len, key_b64, sizeof(key_b64));
	memset(key, 0, sizeof(key));
	if (sl == 0 || kl == 0) return -1;
	int n = snprintf(out, out_cap, "$argon2id$v=19$m=%u,t=%u,p=%u$%s$%s",
	                 (unsigned)params->memory_kib, (unsigned)params->time, (unsigned)params->threads,
	                 salt_b64, key_b64);
	return (n > 0 && (size_t)n < out_cap) ? 0 : -1;
}

int fg_argon2id_verify(const char *pw, const char *phc, const fg_argon2_params *cur, bool *rehash_out) {
	if (rehash_out) *rehash_out = false;
	if (!pw || !phc) return -1;
	if (strncmp(phc, "$argon2id$v=19$", 15) != 0) return -1;
	const char *p = phc + 15;
	unsigned long m = 0, t = 0, lanes = 0;
	char *end = NULL;
	if (strncmp(p, "m=", 2) != 0) return -1;
	m = strtoul(p + 2, &end, 10);
	if (!end || strncmp(end, ",t=", 3) != 0) return -1;
	t = strtoul(end + 3, &end, 10);
	if (!end || strncmp(end, ",p=", 3) != 0) return -1;
	lanes = strtoul(end + 3, &end, 10);
	if (!end || *end != '$') return -1;
	if (m == 0 || m > 4194304 || t == 0 || t > 64 || lanes == 0 || lanes > 255) return -1;

	const char *salt_b64 = end + 1;
	const char *dollar2 = strchr(salt_b64, '$');
	if (!dollar2 || dollar2 == salt_b64 || strchr(dollar2 + 1, '$') != NULL) return -1;
	const char *hash_b64 = dollar2 + 1;
	if (!*hash_b64) return -1;

	uint8_t salt[128], expected[128], actual[128];
	size_t salt_len = 0, exp_len = 0;
	if (fg_b64_std_raw_decode(salt_b64, (size_t)(dollar2 - salt_b64), salt, sizeof(salt), &salt_len) != 0 ||
	    salt_len == 0) {
		return -1;
	}
	if (fg_b64_std_raw_decode(hash_b64, strlen(hash_b64), expected, sizeof(expected), &exp_len) != 0 ||
	    exp_len == 0) {
		return -1;
	}
	if (argon2id_derive(pw, salt, salt_len, (uint32_t)t, (uint32_t)m, (uint32_t)lanes,
	                    actual, exp_len) != 0) {
		return -1;
	}
	int eq = fg_ct_equal(actual, expected, exp_len);
	memset(actual, 0, sizeof(actual));
	if (!eq) return -1;
	if (rehash_out && cur) {
		if ((uint32_t)m < cur->memory_kib || (uint32_t)t < cur->time || (uint32_t)exp_len < cur->key_len) {
			*rehash_out = true;
		}
	}
	return 0;
}

void fg_argon2id_dummy(const char *pw, const fg_argon2_params *params) {
	if (!pw || !params) return;
	uint8_t salt[16] = {0};
	uint8_t out[32];
	uint32_t sl = (params->salt_len > 0 && params->salt_len <= sizeof(salt)) ? params->salt_len : 16;
	uint32_t kl = (params->key_len > 0 && params->key_len <= sizeof(out)) ? params->key_len : 32;
	(void)argon2id_derive(pw, salt, sl, params->time ? params->time : 3,
	                      params->memory_kib ? params->memory_kib : 65536,
	                      params->threads ? params->threads : 4, out, kl);
	memset(out, 0, sizeof(out));
}

// ---- WebAuthn CBOR / COSE / OpenSSL verification ---------------------------------------------

typedef struct cbor_reader {
	const uint8_t *buf;
	size_t len;
	size_t pos;
} cbor_reader;

static int cbor_read_uint(cbor_reader *r, uint8_t *major_out, uint64_t *val_out) {
	if (r->pos >= r->len) return -1;
	uint8_t b = r->buf[r->pos++];
	*major_out = (uint8_t)(b >> 5);
	uint8_t info = (uint8_t)(b & 0x1Fu);
	if (info < 24) {
		*val_out = info;
		return 0;
	}
	if (info == 24) {
		if (r->pos + 1 > r->len) return -1;
		*val_out = r->buf[r->pos++];
		return 0;
	}
	if (info == 25) {
		if (r->pos + 2 > r->len) return -1;
		*val_out = ((uint64_t)r->buf[r->pos] << 8) | r->buf[r->pos + 1];
		r->pos += 2;
		return 0;
	}
	if (info == 26) {
		if (r->pos + 4 > r->len) return -1;
		*val_out = ((uint64_t)r->buf[r->pos] << 24) | ((uint64_t)r->buf[r->pos + 1] << 16) |
		           ((uint64_t)r->buf[r->pos + 2] << 8) | r->buf[r->pos + 3];
		r->pos += 4;
		return 0;
	}
	if (info == 27) {
		if (r->pos + 8 > r->len) return -1;
		uint64_t v = 0;
		for (int i = 0; i < 8; i++) v = (v << 8) | r->buf[r->pos + (size_t)i];
		*val_out = v;
		r->pos += 8;
		return 0;
	}
	return -1; // Indefinite length or reserved rejected
}

static int cbor_skip_item(cbor_reader *r, int depth) {
	if (depth > 16) return -1;
	uint8_t major = 0;
	uint64_t val = 0;
	if (cbor_read_uint(r, &major, &val) != 0) return -1;
	switch (major) {
	case 0:
	case 1:
	case 7:
		return 0;
	case 2:
	case 3:
		if (val > r->len - r->pos) return -1;
		r->pos += (size_t)val;
		return 0;
	case 4:
		if (val > 256) return -1;
		for (uint64_t i = 0; i < val; i++) {
			if (cbor_skip_item(r, depth + 1) != 0) return -1;
		}
		return 0;
	case 5:
		if (val > 256) return -1;
		for (uint64_t i = 0; i < val; i++) {
			if (cbor_skip_item(r, depth + 1) != 0) return -1;
			if (cbor_skip_item(r, depth + 1) != 0) return -1;
		}
		return 0;
	case 6:
		return cbor_skip_item(r, depth + 1);
	default:
		return -1;
	}
}

typedef struct cose_key_parsed {
	int64_t kty;
	int64_t alg;
	int64_t crv;
	const uint8_t *x;
	size_t x_len;
	const uint8_t *y;
	size_t y_len;
	const uint8_t *n;
	size_t n_len;
	const uint8_t *e;
	size_t e_len;
} cose_key_parsed;

static int cbor_read_int(cbor_reader *r, int64_t *out) {
	uint8_t major = 0;
	uint64_t uval = 0;
	if (cbor_read_uint(r, &major, &uval) != 0) return -1;
	if (major == 0) {
		if (uval > (uint64_t)INT64_MAX) return -1;
		*out = (int64_t)uval;
		return 0;
	}
	if (major == 1) {
		if (uval > (uint64_t)INT64_MAX) return -1;
		*out = -1 - (int64_t)uval;
		return 0;
	}
	return -1;
}

static int parse_cose_key(const uint8_t *buf, size_t len, cose_key_parsed *out, size_t *consumed_out) {
	memset(out, 0, sizeof(*out));
	cbor_reader r = { .buf = buf, .len = len, .pos = 0 };
	uint8_t major = 0;
	uint64_t pairs = 0;
	if (cbor_read_uint(&r, &major, &pairs) != 0 || major != 5 || pairs > 32) return -1;
	for (uint64_t i = 0; i < pairs; i++) {
		int64_t label = 0;
		if (cbor_read_int(&r, &label) != 0) return -1;
		if (label == 1) {
			if (cbor_read_int(&r, &out->kty) != 0) return -1;
		} else if (label == 3) {
			if (cbor_read_int(&r, &out->alg) != 0) return -1;
		} else if (label == -1) {
			if (out->kty == 3) {
				uint8_t vm = 0;
				uint64_t vl = 0;
				if (cbor_read_uint(&r, &vm, &vl) != 0 || vm != 2 || vl > r.len - r.pos) return -1;
				out->n = r.buf + r.pos;
				out->n_len = (size_t)vl;
				r.pos += (size_t)vl;
			} else {
				if (cbor_read_int(&r, &out->crv) != 0) return -1;
			}
		} else if (label == -2) {
			uint8_t vm = 0;
			uint64_t vl = 0;
			if (cbor_read_uint(&r, &vm, &vl) != 0 || vm != 2 || vl > r.len - r.pos) return -1;
			if (out->kty == 3) {
				out->e = r.buf + r.pos;
				out->e_len = (size_t)vl;
			} else {
				out->x = r.buf + r.pos;
				out->x_len = (size_t)vl;
			}
			r.pos += (size_t)vl;
		} else if (label == -3) {
			uint8_t vm = 0;
			uint64_t vl = 0;
			if (cbor_read_uint(&r, &vm, &vl) != 0 || vm != 2 || vl > r.len - r.pos) return -1;
			out->y = r.buf + r.pos;
			out->y_len = (size_t)vl;
			r.pos += (size_t)vl;
		} else {
			if (cbor_skip_item(&r, 0) != 0) return -1;
		}
	}
	if (consumed_out) *consumed_out = r.pos;
	if (out->kty == 2 && out->alg == -7 && out->crv == 1 && out->x_len == 32 && out->y_len == 32) return 0;
	if (out->kty == 1 && out->alg == -8 && out->crv == 6 && out->x_len == 32) return 0;
	if (out->kty == 3 && out->alg == -257 && out->n_len >= 128 && out->e_len >= 1) return 0;
	return -1;
}

static int verify_client_data(const fg_passkey_config *cfg, const char *expected_type,
                              const char *expected_challenge, const char *client_data_b64u,
                              uint8_t client_hash_out[32], char *err_msg, size_t err_cap) {
	uint8_t raw[2048];
	size_t raw_len = 0;
	if (!client_data_b64u ||
	    fg_b64_url_raw_decode(client_data_b64u, strlen(client_data_b64u), raw, sizeof(raw) - 1, &raw_len) != 0) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Invalid clientDataJSON encoding");
		return -1;
	}
	raw[raw_len] = '\0';

	char type[64] = "", challenge[256] = "", origin[256] = "";
	if (fg_json_get_string((const char *)raw, raw_len, "type", type, sizeof(type)) != 0 ||
	    strcmp(type, expected_type) != 0) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Invalid WebAuthn ceremony type");
		return -1;
	}
	if (fg_json_get_string((const char *)raw, raw_len, "challenge", challenge, sizeof(challenge)) != 0 ||
	    strcmp(challenge, expected_challenge) != 0) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "WebAuthn challenge mismatch");
		return -1;
	}
	if (fg_json_get_string((const char *)raw, raw_len, "origin", origin, sizeof(origin)) != 0) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Missing WebAuthn origin");
		return -1;
	}
	bool origin_ok = false;
	for (size_t i = 0; i < cfg->origin_count; i++) {
		if (strcmp(origin, cfg->origins[i]) == 0) {
			origin_ok = true;
			break;
		}
	}
	if (!origin_ok) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "WebAuthn origin not allowed");
		return -1;
	}
	bool cross_origin = false;
	if (fg_json_get_bool((const char *)raw, raw_len, "crossOrigin", &cross_origin) == 0 && cross_origin) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Cross-origin WebAuthn rejected");
		return -1;
	}
	fg_sha256(raw, raw_len, client_hash_out);
	return 0;
}

int fg_webauthn_verify_attestation(const fg_passkey_config *cfg, const char *expected_challenge,
                                   const char *client_data_b64u, const char *att_obj_b64u,
                                   fg_webauthn_att_out *out, char *err_msg, size_t err_cap) {
	if (!cfg || !cfg->enabled || !expected_challenge || !out) return -1;
	memset(out, 0, sizeof(*out));
	uint8_t cd_hash[32];
	if (verify_client_data(cfg, "webauthn.create", expected_challenge, client_data_b64u,
	                       cd_hash, err_msg, err_cap) != 0) {
		return -1;
	}
	uint8_t att_raw[8192];
	size_t att_len = 0;
	if (!att_obj_b64u ||
	    fg_b64_url_raw_decode(att_obj_b64u, strlen(att_obj_b64u), att_raw, sizeof(att_raw), &att_len) != 0) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Invalid attestationObject encoding");
		return -1;
	}

	cbor_reader r = { .buf = att_raw, .len = att_len, .pos = 0 };
	uint8_t major = 0;
	uint64_t pairs = 0;
	if (cbor_read_uint(&r, &major, &pairs) != 0 || major != 5 || pairs > 16) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Invalid attestationObject CBOR");
		return -1;
	}
	const uint8_t *auth_data = NULL;
	size_t auth_len = 0;
	snprintf(out->fmt, sizeof(out->fmt), "none");
	for (uint64_t i = 0; i < pairs; i++) {
		uint8_t km = 0;
		uint64_t kl = 0;
		if (cbor_read_uint(&r, &km, &kl) != 0 || km != 3 || kl > r.len - r.pos) return -1;
		const char *key = (const char *)(r.buf + r.pos);
		r.pos += (size_t)kl;
		if (kl == 3 && memcmp(key, "fmt", 3) == 0) {
			uint8_t vm = 0;
			uint64_t vl = 0;
			if (cbor_read_uint(&r, &vm, &vl) != 0 || vm != 3 || vl > r.len - r.pos) return -1;
			size_t cp = vl < sizeof(out->fmt) - 1 ? (size_t)vl : sizeof(out->fmt) - 1;
			memcpy(out->fmt, r.buf + r.pos, cp);
			out->fmt[cp] = '\0';
			r.pos += (size_t)vl;
		} else if (kl == 8 && memcmp(key, "authData", 8) == 0) {
			uint8_t vm = 0;
			uint64_t vl = 0;
			if (cbor_read_uint(&r, &vm, &vl) != 0 || vm != 2 || vl > r.len - r.pos) return -1;
			auth_data = r.buf + r.pos;
			auth_len = (size_t)vl;
			r.pos += (size_t)vl;
		} else {
			if (cbor_skip_item(&r, 0) != 0) return -1;
		}
	}

	if (!auth_data || auth_len < 55) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Attestation authData too short");
		return -1;
	}
	uint8_t expected_rp_hash[32];
	fg_sha256((const uint8_t *)cfg->rp_id, strlen(cfg->rp_id), expected_rp_hash);
	if (!fg_ct_equal(auth_data, expected_rp_hash, 32)) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Attestation RP ID hash mismatch");
		return -1;
	}
	uint8_t flags = auth_data[32];
	if ((flags & 0x01u) == 0 || (flags & 0x40u) == 0) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Attestation missing UP or AT flag");
		return -1;
	}
	out->sign_count = ((uint32_t)auth_data[33] << 24) | ((uint32_t)auth_data[34] << 16) |
	                  ((uint32_t)auth_data[35] << 8) | (uint32_t)auth_data[36];
	memcpy(out->aaguid, auth_data + 37, 16);
	uint16_t cid_len = (uint16_t)(((uint16_t)auth_data[53] << 8) | (uint16_t)auth_data[54]);
	if (cid_len == 0 || cid_len > sizeof(out->cred_id) || (size_t)55 + cid_len >= auth_len) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Invalid attested credentialId length");
		return -1;
	}
	memcpy(out->cred_id, auth_data + 55, cid_len);
	out->cred_id_len = cid_len;

	const uint8_t *cose_ptr = auth_data + 55 + cid_len;
	size_t cose_avail = auth_len - (55 + cid_len);
	cose_key_parsed parsed_key;
	size_t cose_used = 0;
	if (parse_cose_key(cose_ptr, cose_avail, &parsed_key, &cose_used) != 0 ||
	    cose_used == 0 || cose_used > sizeof(out->cose_key)) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Unsupported or malformed COSE public key");
		return -1;
	}
	memcpy(out->cose_key, cose_ptr, cose_used);
	out->cose_key_len = cose_used;
	return 0;
}

int fg_webauthn_verify_assertion(const fg_passkey_config *cfg, const char *expected_challenge,
                                 const char *client_data_b64u, const char *auth_data_b64u,
                                 const char *sig_b64u, const uint8_t *cose_key, size_t cose_key_len,
                                 uint32_t *sign_count_out, char *err_msg, size_t err_cap) {
	if (!cfg || !cfg->enabled || !expected_challenge || !cose_key || cose_key_len == 0) return -1;
	uint8_t cd_hash[32];
	if (verify_client_data(cfg, "webauthn.get", expected_challenge, client_data_b64u,
	                       cd_hash, err_msg, err_cap) != 0) {
		return -1;
	}
	uint8_t auth_data[1024], sig[1024];
	size_t auth_len = 0, sig_len = 0;
	if (!auth_data_b64u ||
	    fg_b64_url_raw_decode(auth_data_b64u, strlen(auth_data_b64u), auth_data, sizeof(auth_data), &auth_len) != 0 ||
	    auth_len < 37) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Invalid authenticatorData");
		return -1;
	}
	if (!sig_b64u ||
	    fg_b64_url_raw_decode(sig_b64u, strlen(sig_b64u), sig, sizeof(sig), &sig_len) != 0 ||
	    sig_len == 0) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Invalid assertion signature encoding");
		return -1;
	}

	uint8_t expected_rp_hash[32];
	fg_sha256((const uint8_t *)cfg->rp_id, strlen(cfg->rp_id), expected_rp_hash);
	if (!fg_ct_equal(auth_data, expected_rp_hash, 32)) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Assertion RP ID hash mismatch");
		return -1;
	}
	if ((auth_data[32] & 0x01u) == 0) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "User presence flag missing");
		return -1;
	}
	uint32_t sc = ((uint32_t)auth_data[33] << 24) | ((uint32_t)auth_data[34] << 16) |
	              ((uint32_t)auth_data[35] << 8) | (uint32_t)auth_data[36];
	if (sign_count_out) *sign_count_out = sc;

	cose_key_parsed key;
	if (parse_cose_key(cose_key, cose_key_len, &key, NULL) != 0) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Stored COSE public key invalid");
		return -1;
	}

#if defined(FG_HAVE_OPENSSL) && FG_HAVE_OPENSSL
	uint8_t msg[1056];
	memcpy(msg, auth_data, auth_len);
	memcpy(msg + auth_len, cd_hash, 32);
	size_t msg_len = auth_len + 32;

	EVP_PKEY *pkey = NULL;
	const EVP_MD *md = EVP_sha256();
	if (key.kty == 2 && key.alg == -7) {
		uint8_t pub[65];
		pub[0] = 0x04u;
		memcpy(pub + 1, key.x, 32);
		memcpy(pub + 33, key.y, 32);
		char grp[] = "prime256v1";
		OSSL_PARAM params[3];
		params[0] = OSSL_PARAM_construct_utf8_string(OSSL_PKEY_PARAM_GROUP_NAME, grp, 0);
		params[1] = OSSL_PARAM_construct_octet_string(OSSL_PKEY_PARAM_PUB_KEY, pub, sizeof(pub));
		params[2] = OSSL_PARAM_construct_end();
		EVP_PKEY_CTX *pctx = EVP_PKEY_CTX_new_from_name(NULL, "EC", NULL);
		if (pctx) {
			if (EVP_PKEY_fromdata_init(pctx) == 1) {
				(void)EVP_PKEY_fromdata(pctx, &pkey, EVP_PKEY_PUBLIC_KEY, params);
			}
			EVP_PKEY_CTX_free(pctx);
		}
	} else if (key.kty == 1 && key.alg == -8) {
		pkey = EVP_PKEY_new_raw_public_key(EVP_PKEY_ED25519, NULL, key.x, 32);
		md = NULL;
	} else if (key.kty == 3 && key.alg == -257) {
		BIGNUM *bn_n = BN_bin2bn(key.n, (int)key.n_len, NULL);
		BIGNUM *bn_e = BN_bin2bn(key.e, (int)key.e_len, NULL);
		OSSL_PARAM_BLD *bld = OSSL_PARAM_BLD_new();
		if (bn_n && bn_e && bld &&
		    OSSL_PARAM_BLD_push_BN(bld, OSSL_PKEY_PARAM_RSA_N, bn_n) == 1 &&
		    OSSL_PARAM_BLD_push_BN(bld, OSSL_PKEY_PARAM_RSA_E, bn_e) == 1) {
			OSSL_PARAM *params = OSSL_PARAM_BLD_to_param(bld);
			EVP_PKEY_CTX *pctx = EVP_PKEY_CTX_new_from_name(NULL, "RSA", NULL);
			if (params && pctx) {
				if (EVP_PKEY_fromdata_init(pctx) == 1) {
					(void)EVP_PKEY_fromdata(pctx, &pkey, EVP_PKEY_PUBLIC_KEY, params);
				}
			}
			EVP_PKEY_CTX_free(pctx);
			OSSL_PARAM_free(params);
		}
		OSSL_PARAM_BLD_free(bld);
		BN_free(bn_n);
		BN_free(bn_e);
	}

	if (!pkey) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "Could not construct WebAuthn verifier key");
		return -1;
	}
	EVP_MD_CTX *mctx = EVP_MD_CTX_new();
	int vrc = 0;
	if (mctx && EVP_DigestVerifyInit(mctx, NULL, md, NULL, pkey) == 1) {
		vrc = EVP_DigestVerify(mctx, sig, sig_len, msg, msg_len);
	}
	EVP_MD_CTX_free(mctx);
	EVP_PKEY_free(pkey);
	if (vrc != 1) {
		if (err_msg && err_cap) snprintf(err_msg, err_cap, "WebAuthn signature verification failed");
		return -1;
	}
	return 0;
#else
	if (err_msg && err_cap) snprintf(err_msg, err_cap, "OpenSSL unavailable for WebAuthn verification");
	return -1;
#endif
}
