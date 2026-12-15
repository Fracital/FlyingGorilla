/*
 * src/c/gorillaeye.c - GorillaEye input codecs (legacy RLE + adaptive binary raw/RLE/ZigZag
 * delta bit-packed), input heuristics, and hardened segment validator.
 */
#include "internal.h"

#include <math.h>
#include <stdlib.h>
#include <string.h>

#define BIN_VER     1U
#define BIN_RAW     0U
#define BIN_RLE     1U
#define BIN_DELTA   2U
#define BIN_HDR     4U
#define DELTA_BLOCK 8U

static inline uint32_t zigzag_enc(int v) {
	uint32_t u = (uint32_t)v;
	return (u << 1) ^ (uint32_t)(-(int32_t)(v < 0));
}

static inline int zigzag_dec(uint32_t v) {
	return (int)((v >> 1) ^ (uint32_t)(-(int32_t)(v & 1u)));
}

static int bit_width(uint32_t v) {
	int w = 0;
	while (v > 0) {
		w++;
		v >>= 1;
	}
	return w;
}

static size_t rle_payload_size(const int8_t *inputs, size_t count) {
	size_t sz = 0;
	for (size_t i = 0; i < count;) {
		size_t run = 1;
		while (i + run < count && inputs[i + run] == inputs[i] && run < 255) run++;
		sz += 2;
		i += run;
	}
	return sz;
}

static void encode_rle_payload(uint8_t *dst, const int8_t *inputs, size_t count) {
	size_t off = 0;
	for (size_t i = 0; i < count;) {
		size_t run = 1;
		while (i + run < count && inputs[i + run] == inputs[i] && run < 255) run++;
		dst[off++] = (uint8_t)run;
		dst[off++] = (uint8_t)inputs[i];
		i += run;
	}
}

static int delta_block_width(const int8_t *inputs, size_t start, size_t cnt) {
	uint32_t mx = 0;
	for (size_t i = 0; i < cnt; i++) {
		int d = (int)inputs[start + i] - (int)inputs[start + i - 1];
		uint32_t z = zigzag_enc(d);
		if (z > mx) mx = z;
	}
	return bit_width(mx);
}

static size_t delta_payload_size(const int8_t *inputs, size_t count) {
	size_t sz = 1;
	for (size_t start = 1; start < count; start += DELTA_BLOCK) {
		size_t cnt = (count - start < DELTA_BLOCK) ? (count - start) : DELTA_BLOCK;
		int w = delta_block_width(inputs, start, cnt);
		sz += 1 + (cnt * (size_t)w + 7) / 8;
	}
	return sz;
}

static void write_packed_bits(uint8_t *dst, size_t bit_off, int width, uint32_t value) {
	for (int b = 0; b < width; b++) {
		if (value & (1u << b)) {
			dst[(bit_off + (size_t)b) / 8] |= (uint8_t)(1u << ((bit_off + (size_t)b) % 8));
		}
	}
}

static uint32_t read_packed_bits(const uint8_t *src, size_t bit_off, int width) {
	uint32_t v = 0;
	for (int b = 0; b < width; b++) {
		if (src[(bit_off + (size_t)b) / 8] & (1u << ((bit_off + (size_t)b) % 8))) {
			v |= (1u << b);
		}
	}
	return v;
}

static void encode_delta_payload(uint8_t *dst, const int8_t *inputs, size_t count) {
	dst[0] = (uint8_t)inputs[0];
	size_t off = 1;
	for (size_t start = 1; start < count; start += DELTA_BLOCK) {
		size_t cnt = (count - start < DELTA_BLOCK) ? (count - start) : DELTA_BLOCK;
		int w = delta_block_width(inputs, start, cnt);
		dst[off++] = (uint8_t)(((cnt - 1) << 4) | (size_t)w);
		size_t bcnt = (cnt * (size_t)w + 7) / 8;
		if (bcnt > 0) memset(dst + off, 0, bcnt);
		size_t boff = 0;
		for (size_t i = 0; i < cnt; i++) {
			int d = (int)inputs[start + i] - (int)inputs[start + i - 1];
			write_packed_bits(dst + off, boff, w, zigzag_enc(d));
			boff += (size_t)w;
		}
		off += bcnt;
	}
}

static void select_codec(const int8_t *inputs, size_t count, uint8_t *codec_out, size_t *size_out) {
	size_t raw_sz = BIN_HDR + count;
	size_t rle_sz = BIN_HDR + rle_payload_size(inputs, count);
	size_t del_sz = BIN_HDR + delta_payload_size(inputs, count);
	uint8_t codec = BIN_RAW;
	size_t best = raw_sz;
	if (rle_sz < best) { codec = BIN_RLE; best = rle_sz; }
	if (del_sz < best) { codec = BIN_DELTA; best = del_sz; }
	*codec_out = codec;
	*size_out = best;
}

int fg_ge_encode_binary_inputs(const int8_t *inputs, size_t count, uint8_t *out, size_t out_cap, size_t *out_len) {
	if (!inputs || count == 0 || count > 65535 || !out) return -1;
	for (size_t i = 0; i < count; i++) {
		if (inputs[i] < -100 || inputs[i] > 100) return -1;
	}
	uint8_t codec = 0;
	size_t sz = 0;
	select_codec(inputs, count, &codec, &sz);
	if (sz > out_cap) return -1;
	out[0] = BIN_VER;
	out[1] = codec;
	out[2] = (uint8_t)(count >> 8);
	out[3] = (uint8_t)(count & 0xffu);
	if (codec == BIN_RAW) {
		memcpy(out + BIN_HDR, inputs, count);
	} else if (codec == BIN_RLE) {
		encode_rle_payload(out + BIN_HDR, inputs, count);
	} else {
		encode_delta_payload(out + BIN_HDR, inputs, count);
	}
	if (out_len) *out_len = sz;
	return 0;
}

static int decode_raw(int8_t *dst, size_t count, const uint8_t *p, size_t plen) {
	if (plen != count) return -1;
	for (size_t i = 0; i < count; i++) {
		int8_t v = (int8_t)p[i];
		if (v < -100 || v > 100) return -1;
		dst[i] = v;
	}
	return 0;
}

static int decode_rle(int8_t *dst, size_t count, const uint8_t *p, size_t plen) {
	if (plen == 0 || (plen & 1u) != 0) return -1;
	size_t off = 0;
	int prev_cnt = 0;
	int8_t prev_val = 0;
	for (size_t i = 0; i < plen; i += 2) {
		int c = (int)p[i];
		int8_t v = (int8_t)p[i + 1];
		if (c == 0 || v < -100 || v > 100 || off + (size_t)c > count) return -1;
		if (i > 0 && v == prev_val && prev_cnt != 255) return -1;
		for (int r = 0; r < c; r++) dst[off++] = v;
		prev_cnt = c;
		prev_val = v;
	}
	return off == count ? 0 : -1;
}

static int decode_delta(int8_t *dst, size_t count, const uint8_t *p, size_t plen) {
	if (plen == 0) return -1;
	int8_t first = (int8_t)p[0];
	if (first < -100 || first > 100) return -1;
	dst[0] = first;
	size_t ioff = 1, poff = 1;
	while (ioff < count) {
		if (poff >= plen) return -1;
		uint8_t hdr = p[poff++];
		size_t cnt = (size_t)(hdr >> 4) + 1;
		int w = (int)(hdr & 0x0fu);
		size_t exp = (count - ioff < DELTA_BLOCK) ? (count - ioff) : DELTA_BLOCK;
		if (cnt != exp || w > 9) return -1;
		size_t bcnt = (cnt * (size_t)w + 7) / 8;
		if (poff + bcnt > plen) return -1;
		uint32_t mx = 0;
		for (size_t i = 0; i < cnt; i++) {
			uint32_t val = read_packed_bits(p + poff, i * (size_t)w, w);
			if (val > mx) mx = val;
			int next = (int)dst[ioff - 1] + zigzag_dec(val);
			if (next < -100 || next > 100) return -1;
			dst[ioff++] = (int8_t)next;
		}
		if (bit_width(mx) != w) return -1;
		size_t total_bits = cnt * (size_t)w;
		if (bcnt > 0 && (total_bits % 8) != 0) {
			uint8_t mask = (uint8_t)(0xffu << (total_bits % 8));
			if ((p[poff + bcnt - 1] & mask) != 0) return -1;
		}
		poff += bcnt;
	}
	return poff == plen ? 0 : -1;
}

int fg_ge_decode_binary_inputs(const uint8_t *encoded, size_t len, int max_ticks,
                               int8_t *out, size_t out_cap, size_t *out_count) {
	if (!encoded || len < BIN_HDR || !out || max_ticks <= 0) return -1;
	if (encoded[0] != BIN_VER) return -1;
	size_t ticks = ((size_t)encoded[2] << 8) | (size_t)encoded[3];
	if (ticks == 0 || ticks > (size_t)max_ticks || ticks > out_cap) return -1;
	const uint8_t *payload = encoded + BIN_HDR;
	size_t plen = len - BIN_HDR;
	int rc = -1;
	if (encoded[1] == BIN_RAW) rc = decode_raw(out, ticks, payload, plen);
	else if (encoded[1] == BIN_RLE) rc = decode_rle(out, ticks, payload, plen);
	else if (encoded[1] == BIN_DELTA) rc = decode_delta(out, ticks, payload, plen);
	if (rc != 0) return -1;
	uint8_t exp_codec = 0;
	size_t exp_sz = 0;
	select_codec(out, ticks, &exp_codec, &exp_sz);
	if (encoded[1] != exp_codec || len != exp_sz) return -1;
	if (out_count) *out_count = ticks;
	return 0;
}

int fg_ge_encode_inputs_adaptive(const int8_t *inputs, size_t count, char *out, size_t out_cap) {
	if (!inputs || count == 0 || !out) return -1;
	size_t rle_raw = rle_payload_size(inputs, count);
	size_t leg_b64 = (rle_raw * 4 + 2) / 3;
	uint8_t codec = 0;
	size_t bin_sz = 0;
	select_codec(inputs, count, &codec, &bin_sz);
	size_t adapt_b64 = 1 + (bin_sz * 4 + 2) / 3;

	uint8_t stack_buf[1024];
	if (adapt_b64 < leg_b64) {
		uint8_t *tmp = (bin_sz <= sizeof(stack_buf)) ? stack_buf : malloc(bin_sz);
		if (!tmp) return -1;
		size_t blen = 0;
		int rc = -1;
		if (fg_ge_encode_binary_inputs(inputs, count, tmp, bin_sz, &blen) == 0 && out_cap >= adapt_b64 + 1) {
			out[0] = '~';
			size_t n = fg_b64_std_raw_encode(tmp, blen, out + 1, out_cap - 1);
			if (n > 0) rc = 0;
		}
		if (tmp != stack_buf) free(tmp);
		return rc;
	}
	uint8_t *tmp = (rle_raw <= sizeof(stack_buf)) ? stack_buf : malloc(rle_raw);
	if (!tmp) return -1;
	encode_rle_payload(tmp, inputs, count);
	size_t n = fg_b64_std_raw_encode(tmp, rle_raw, out, out_cap);
	if (tmp != stack_buf) free(tmp);
	return n > 0 ? 0 : -1;
}

int fg_ge_decode_inputs(const char *encoded, size_t len, int segment_ticks,
                        int8_t *out, size_t out_cap, size_t *out_count) {
	if (!encoded || len == 0 || segment_ticks <= 0 || !out) return -1;
	uint8_t raw[4096];
	size_t raw_len = 0;
	if (encoded[0] == '~') {
		if (fg_b64_std_raw_decode(encoded + 1, len - 1, raw, sizeof(raw), &raw_len) != 0) return -1;
		return fg_ge_decode_binary_inputs(raw, raw_len, segment_ticks, out, out_cap, out_count);
	}
	if (fg_b64_std_raw_decode(encoded, len, raw, sizeof(raw), &raw_len) != 0) return -1;
	if (raw_len == 0 || (raw_len & 1u) != 0) return -1;
	size_t n = 0;
	for (size_t i = 0; i < raw_len; i += 2) {
		int c = (int)raw[i];
		int8_t v = (int8_t)raw[i + 1];
		if (c == 0 || v < -100 || v > 100) return -1;
		if (n + (size_t)c > (size_t)segment_ticks || n + (size_t)c > out_cap) return -1;
		for (int r = 0; r < c; r++) out[n++] = v;
	}
	if (n == 0) return -1;
	if (out_count) *out_count = n;
	return 0;
}

const char *fg_ge_inspect_inputs(const int8_t *inputs, size_t count, fg_ge_heuristics limits) {
	if (!inputs || count == 0) return FG_GE_REASON_BAD_INPUTS;
	size_t changes = 0;
	size_t shortest = count;
	size_t hold = 1;
	for (size_t i = 1; i < count; i++) {
		if (inputs[i] != inputs[i - 1]) {
			changes++;
			if (hold < shortest) shortest = hold;
			hold = 1;
		} else {
			hold++;
		}
	}
	if ((float)changes / (float)count > limits.max_change_rate) return FG_GE_REASON_INPUT_FLOOD;
	if (changes > 0 && limits.min_hold_ticks > 1 && (int)shortest < limits.min_hold_ticks) {
		return FG_GE_REASON_INPUT_FLOOD;
	}
	return NULL;
}

static fg_ge_verdict make_reject(const char *reason, fg_sim_state st) {
	fg_ge_verdict v;
	memset(&v, 0, sizeof(v));
	v.accepted = false;
	v.reason = reason;
	v.server_state = st;
	v.settled = true;
	return v;
}

fg_ge_verdict fg_ge_validate(const fg_ge_validator *v, const fg_ge_run *run, const fg_sim_level *level,
                             fg_sim_state state, const fg_ge_segment *seg,
                             int64_t run_age_ms, int64_t now_sec) {
	if (!v || !v->config || !run || !level || !seg || run->tick_rate <= 0 || run->segment_ticks <= 0) {
		return make_reject(FG_GE_REASON_BAD_INPUTS, state);
	}
	if (now_sec > run->expires_at_sec) return make_reject(FG_GE_REASON_EXPIRED, state);
	if (seg->index < 0 || seg->index >= run->max_segments) return make_reject(FG_GE_REASON_BUDGET, state);
	if (seg->input_count > (size_t)run->segment_ticks || (seg->input_count == 0 && !seg->final)) {
		return make_reject(FG_GE_REASON_BAD_INPUTS, state);
	}
	if (!seg->final && seg->input_count != (size_t)run->segment_ticks) {
		return make_reject(FG_GE_REASON_BAD_INPUTS, state);
	}
	int64_t end_tick = (int64_t)state.tick + (int64_t)seg->input_count;
	if (end_tick > (int64_t)run->max_ticks) {
		return make_reject(FG_GE_REASON_BUDGET, state);
	}
	if (seg->input_count > 0) {
		const char *why = fg_ge_inspect_inputs(seg->inputs, seg->input_count, v->limits);
		if (why) return make_reject(why, state);
	}
	double played_ms = ((double)end_tick / (double)run->tick_rate) * 1000.0;
	if ((double)run_age_ms < played_ms * (double)v->min_pacing_ratio) {
		return make_reject(FG_GE_REASON_TOO_FAST, state);
	}

	fg_sim_state srv = fg_sim_advance_grace(v->config, level, state, seg->inputs, seg->input_count, NULL);

	// Use 64-bit arithmetic to prevent signed 32-bit overflow bypassing total_pickups.
	if (seg->client_state.bananas < 0 || seg->client_state.diamonds < 0) {
		return make_reject(FG_GE_REASON_REWARD_MISMATCH, srv);
	}
	int64_t banana_gain = (int64_t)seg->client_state.bananas - (int64_t)state.bananas;
	int64_t diamond_gain = (int64_t)seg->client_state.diamonds - (int64_t)state.diamonds;
	int64_t total_pickups = (int64_t)seg->client_state.bananas + (int64_t)seg->client_state.diamonds;
	if (banana_gain < 0 || diamond_gain < 0 || total_pickups > end_tick) {
		return make_reject(FG_GE_REASON_REWARD_MISMATCH, srv);
	}

	float coef_gain = (float)banana_gain;
	if (seg->banana_pick_count > 0 && seg->banana_picks) {
		float max_z = srv.pos_z > state.pos_z ? srv.pos_z : state.pos_z;
		max_z += v->config->player_max_z + v->tolerance;
		size_t n = seg->banana_pick_count;
		if ((int64_t)n > banana_gain) n = (size_t)banana_gain;
		coef_gain = fg_sim_sum_banana_coefs(seg->banana_picks, n, max_z) + (float)(banana_gain - (int64_t)n);
	}
	srv.bananas = seg->client_state.bananas;
	srv.diamonds = seg->client_state.diamonds;
	if (seg->input_count == 0 && !seg->client_state.alive) srv.alive = false;

	// Never trust client-reported invincible flag alone: require server-tracked active window
	// or a newly earned banana threshold (10 bananas per immunity).
	if (!srv.alive && seg->client_state.alive) {
		bool active_imm = state.tick < state.immunity_until_tick;
		if (!active_imm && seg->client_state.bananas / 10 <= state.immunities) {
			return make_reject(FG_GE_REASON_DEATH_DETECTED, srv);
		}
		fg_sim_state imm = fg_sim_advance_immune(v->config, level, state, seg->inputs, seg->input_count);
		if (!imm.alive) return make_reject(FG_GE_REASON_DEATH_DETECTED, srv);
		imm.bananas = seg->client_state.bananas;
		imm.diamonds = seg->client_state.diamonds;
		if (active_imm) {
			imm.immunities = state.immunities;
			imm.immunity_until_tick = state.immunity_until_tick;
		} else {
			imm.immunities = state.immunities + 1;
			imm.immunity_until_tick = state.tick + 8 * run->tick_rate;
		}
		srv = imm;
	}
	srv.invincible = (srv.tick < srv.immunity_until_tick);

	if (srv.alive && !seg->client_state.alive) {
		srv.alive = false;
		return (fg_ge_verdict){ true, NULL, srv, seg->index + 1, true, coef_gain };
	}
	if (!srv.alive && !seg->client_state.alive && seg->final) {
		return (fg_ge_verdict){ true, NULL, srv, seg->index + 1, true, coef_gain };
	}
	if (seg->final && seg->client_state.cleared && srv.alive && !srv.cleared &&
	    fabs((double)(level->goal_z - srv.pos_z)) <= (double)v->tolerance) {
		srv.cleared = true;
	}
	if (!fg_sim_matches(&srv, &seg->client_state, v->tolerance)) {
		return make_reject(FG_GE_REASON_REPLAY_MISMATCH, srv);
	}
	if (seg->final && !srv.cleared && srv.alive) {
		return make_reject(FG_GE_REASON_REPLAY_MISMATCH, srv);
	}
	return (fg_ge_verdict){ true, NULL, srv, seg->index + 1, srv.cleared || !srv.alive, coef_gain };
}
