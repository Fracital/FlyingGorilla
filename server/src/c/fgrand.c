/*
 * src/c/fgrand.c - Deterministic splitmix64 PRNG shared with the Unity client.
 * Bit-identical to server/internal/fgrand/rand.go and Assets/Scripts/Assembly-CSharp/FgRandom.cs.
 */
#include "internal.h"

#include <stdio.h>
#include <string.h>

void fg_rand_init(fg_rand *g, uint64_t seed) {
	g->state = seed;
}

uint64_t fg_rand_seed(const uint8_t *secret, size_t secret_len, const char *label, const char *run_id) {
	char msg[256];
	int n = snprintf(msg, sizeof(msg), "fg-api/%s/v1:%s", label ? label : "", run_id ? run_id : "");
	if (n < 0) n = 0;
	size_t msg_len = (size_t)n < sizeof(msg) ? (size_t)n : sizeof(msg) - 1;
	uint8_t mac[32];
	fg_hmac_sha256(secret, secret_len, (const uint8_t *)msg, msg_len, mac);
	return ((uint64_t)mac[0] << 56) | ((uint64_t)mac[1] << 48) | ((uint64_t)mac[2] << 40) |
	       ((uint64_t)mac[3] << 32) | ((uint64_t)mac[4] << 24) | ((uint64_t)mac[5] << 16) |
	       ((uint64_t)mac[6] << 8) | (uint64_t)mac[7];
}

uint64_t fg_rand_next_u64(fg_rand *g) {
	g->state += UINT64_C(0x9E3779B97F4A7C15);
	uint64_t v = g->state;
	v = (v ^ (v >> 30)) * UINT64_C(0xBF58476D1CE4E5B9);
	v = (v ^ (v >> 27)) * UINT64_C(0x94D049BB133111EB);
	return v ^ (v >> 31);
}

uint32_t fg_rand_next_u32(fg_rand *g) {
	return (uint32_t)(fg_rand_next_u64(g) >> 32);
}

int fg_rand_range(fg_rand *g, int min_val, int max_val) {
	if (max_val <= min_val) return min_val;
	uint32_t bound = (uint32_t)(max_val - min_val);
	uint32_t threshold = (uint32_t)((UINT64_C(1) << 32) % (uint64_t)bound);
	for (;;) {
		uint32_t draw = fg_rand_next_u32(g);
		if (draw >= threshold) {
			return min_val + (int)(draw % bound);
		}
	}
}

float fg_rand_next_float(fg_rand *g) {
	return (float)(fg_rand_next_u64(g) >> 40) / 16777216.0f;
}
