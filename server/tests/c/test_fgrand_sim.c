/*
 * tests/c/test_fgrand_sim.c - Verifies splitmix64 parity against fgrand-parity.json,
 * sim-v1.json loading, GorillaEye physics, banana tier coefficients, and adaptive binary
 * input codecs (raw, RLE, ZigZag delta bit-packed).
 */
#include "internal.h"
#include "test.h"

#include <math.h>
#include <stdio.h>

static void test_fgrand_parity(void) {
	fg_rand rng;
	fg_rand_init(&rng, UINT64_C(81985529216486895));
	static const uint64_t EXP_U64[5] = {
		UINT64_C(1547611027431991965),
		UINT64_C(15380727978956804243),
		UINT64_C(3427440727199435966),
		UINT64_C(11733030637320693740),
		UINT64_C(90156556503711752),
	};
	for (int i = 0; i < 5; i++) {
		uint64_t v = fg_rand_next_u64(&rng);
		CHECK(v == EXP_U64[i], "u64 mismatch at %d: %llu", i, (unsigned long long)v);
	}

	fg_rand_init(&rng, UINT64_C(81985529216486895));
	static const int EXP_RANGE[8] = { 6, 2, 0, 2, 1, 1, 4, 1 };
	for (int i = 0; i < 8; i++) {
		CHECK_EQ(fg_rand_range(&rng, 0, 7), EXP_RANGE[i]);
	}

	const uint8_t secret[] = "0123456789abcdef0123456789abcdef";
	uint64_t s1 = fg_rand_seed(secret, 32, "level", "acct1:1");
	uint64_t s2 = fg_rand_seed(secret, 32, "level", "acct1:1");
	uint64_t s3 = fg_rand_seed(secret, 32, "level", "acct1:2");
	CHECK(s1 == s2 && s1 != s3, "seed determinism");
}

static void test_sim_v1_and_replay(void) {
	char path[512];
	snprintf(path, sizeof(path), "%s/config/sim-v1.json", FG_SOURCE_DIR);
	fg_sim_config cfg;
	CHECK_EQ(fg_sim_config_load_file(path, &cfg), 0);
	CHECK_EQ(cfg.tick_rate, 60);
	CHECK(cfg.seed_part_count >= 15, "loaded seed parts: %zu", cfg.seed_part_count);

	fg_sim_level lvl;
	CHECK_EQ(fg_sim_generate_level(&cfg, UINT64_C(42), 1, &lvl), 0);
	CHECK_EQ(lvl.length, 7);
	CHECK(lvl.goal_z > cfg.start_player_z, "goal ahead of start");

	fg_sim_state st = fg_sim_new_state(&cfg, &lvl);
	CHECK(st.alive && !st.cleared, "initial state");
	int8_t holds[60];
	memset(holds, 0, sizeof(holds));
	fg_sim_state next = fg_sim_advance_grace(&cfg, &lvl, st, holds, 60, NULL);
	CHECK_EQ(next.tick, 60);
	CHECK(next.pos_z > st.pos_z, "moved forward");

	// Banana tiers
	CHECK(fg_sim_banana_coef_at(0.0f) == 1.0f, "tier 1");
	CHECK(fg_sim_banana_coef_at(1000.0f) == 2.0f, "tier 2");
	CHECK(fg_sim_banana_coef_at(2500.0f) == 3.0f, "tier 3");
	float picks[2] = { 500.0f, 50000.0f };
	CHECK(fg_sim_sum_banana_coefs(picks, 2, 1200.0f) == 3.0f, "clamped tier sum");
}

static void test_gorillaeye_codecs_and_validation(void) {
	// 1. Held input -> RLE
	int8_t held[300];
	memset(held, 25, sizeof(held));
	char enc[2048];
	CHECK_EQ(fg_ge_encode_inputs_adaptive(held, 300, enc, sizeof(enc)), 0);
	int8_t dec[300];
	size_t dec_n = 0;
	CHECK_EQ(fg_ge_decode_inputs(enc, strlen(enc), 300, dec, 300, &dec_n), 0);
	CHECK_EQ(dec_n, 300);
	CHECK(memcmp(held, dec, 300) == 0, "held roundtrip");

	// 2. Smooth ramp -> adaptive binary ZigZag delta (~ prefix)
	int8_t ramp[120];
	for (int i = 0; i < 120; i++) ramp[i] = (int8_t)((i % 50) - 25);
	CHECK_EQ(fg_ge_encode_inputs_adaptive(ramp, 120, enc, sizeof(enc)), 0);
	CHECK(enc[0] == '~', "expected adaptive binary codec");
	CHECK_EQ(fg_ge_decode_inputs(enc, strlen(enc), 300, dec, 300, &dec_n), 0);
	CHECK_EQ(dec_n, 120);
	CHECK(memcmp(ramp, dec, 120) == 0, "ramp roundtrip");

	// 3. Input flood heuristic
	int8_t spam[60];
	for (int i = 0; i < 60; i++) spam[i] = (i & 1) ? 50 : -50;
	fg_ge_heuristics lim = { .max_change_rate = 0.5f, .min_hold_ticks = 1 };
	CHECK_STR(fg_ge_inspect_inputs(spam, 60, lim), FG_GE_REASON_INPUT_FLOOD);

	// 4. Validator pacing & replay check on obstacle-free minimal config
	fg_sim_config min_cfg;
	fg_sim_config_default_minimal(&min_cfg);
	fg_sim_level lvl;
	CHECK_EQ(fg_sim_generate_level(&min_cfg, 1, 1, &lvl), 0);
	fg_sim_state st = fg_sim_new_state(&min_cfg, &lvl);
	fg_sim_state expected = fg_sim_advance_grace(&min_cfg, &lvl, st, held, 300, NULL);

	fg_ge_validator val = {
		.config = &min_cfg,
		.limits = lim,
		.min_pacing_ratio = 0.7f,
		.tolerance = 0.02f,
	};
	fg_ge_run run = {
		.level = 1,
		.seed = 1,
		.tick_rate = 60,
		.segment_ticks = 300,
		.max_ticks = fg_sim_max_ticks(&min_cfg, &lvl),
		.max_segments = 10,
		.expires_at_sec = 2000,
	};
	fg_ge_segment seg = {
		.index = 0,
		.inputs = held,
		.input_count = 300,
		.client_state = expected,
		.final = false,
	};
	// Too fast (100ms for 5000ms of gameplay)
	fg_ge_verdict v_fast = fg_ge_validate(&val, &run, &lvl, st, &seg, 100, 1000);
	CHECK(!v_fast.accepted, "must reject too_fast");
	CHECK_STR(v_fast.reason, FG_GE_REASON_TOO_FAST);

	// Honest pacing (5000ms)
	fg_ge_verdict v_ok = fg_ge_validate(&val, &run, &lvl, st, &seg, 5000, 1000);
	CHECK(v_ok.accepted, "must accept honest segment");
	CHECK_EQ(v_ok.next_segment, 1);

	// Red-team: signed 32-bit pickup overflow must be rejected
	fg_ge_segment seg_ovf = seg;
	seg_ovf.client_state.bananas = 1500000000;
	seg_ovf.client_state.diamonds = 1500000000;
	fg_ge_verdict v_ovf = fg_ge_validate(&val, &run, &lvl, st, &seg_ovf, 5000, 1000);
	CHECK(!v_ovf.accepted, "must reject 32-bit pickup overflow");
	CHECK_STR(v_ovf.reason, FG_GE_REASON_REWARD_MISMATCH);

	// Red-team: NaN / Inf in JSON double must be rejected
	double dv = 0.0;
	CHECK(fg_json_get_double("{\"x\":NaN}", 9, "x", &dv) != 0, "reject NaN");
	CHECK(fg_json_get_double("{\"x\":Infinity}", 14, "x", &dv) != 0, "reject Infinity");
	CHECK(fg_json_get_double("{\"x\":0x1p4}", 11, "x", &dv) != 0, "reject hex float");
}

int main(void) {
	RUN_CASE(test_fgrand_parity);
	RUN_CASE(test_sim_v1_and_replay);
	RUN_CASE(test_gorillaeye_codecs_and_validation);
	CHECK(g_checks > 0, "no checks ran");
	return 0;
}
