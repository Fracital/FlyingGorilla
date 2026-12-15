/*
 * src/c/internal.h - Internal types and declarations for Flying Gorilla C11 backend.
 */
#ifndef FG_INTERNAL_H
#define FG_INTERNAL_H

#include "flyinggorilla/fg.h"

#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

// ---- Crypto & encoding (crypto.c) ------------------------------------------------------------

void fg_sha256(const uint8_t *data, size_t len, uint8_t out[32]);
void fg_sha256_two(const uint8_t *a, size_t alen, const uint8_t *b, size_t blen, uint8_t out[32]);
void fg_hmac_sha256(const uint8_t *key, size_t key_len, const uint8_t *data, size_t len, uint8_t out[32]);
void fg_hmac_sha256_two(const uint8_t *key, size_t key_len, const uint8_t *a, size_t alen,
                        const uint8_t *b, size_t blen, uint8_t out[32]);
int fg_ct_equal(const uint8_t *a, const uint8_t *b, size_t len);
void fg_hex_encode(const uint8_t *in, size_t len, char *out);
int fg_hex_decode(const char *hex, uint8_t *out, size_t max_out, size_t *out_len);
int fg_random_bytes(uint8_t *out, size_t len);
int fg_uuid_v4(char out[37]);
int fg_valid_id(const char *s, size_t max_len);
int fg_valid_uuid(const char *s);

size_t fg_b64_std_raw_encode(const uint8_t *in, size_t len, char *out, size_t out_cap);
int fg_b64_std_raw_decode(const char *in, size_t len, uint8_t *out, size_t out_cap, size_t *out_len);
size_t fg_b64_url_raw_encode(const uint8_t *in, size_t len, char *out, size_t out_cap);
int fg_b64_url_raw_decode(const char *in, size_t len, uint8_t *out, size_t out_cap, size_t *out_len);

// Growable string builder (crypto.c)
typedef struct fg_strbuf {
	char *data;
	size_t len;
	size_t cap;
	int oom;
} fg_strbuf;

void fg_sb_init(fg_strbuf *sb, size_t initial_cap);
void fg_sb_free(fg_strbuf *sb);
int fg_sb_append_n(fg_strbuf *sb, const char *s, size_t n);
int fg_sb_append(fg_strbuf *sb, const char *s);
int fg_sb_appendf(fg_strbuf *sb, const char *fmt, ...) __attribute__((format(printf, 2, 3)));
int fg_sb_append_json_str(fg_strbuf *sb, const char *s);

// Minimal strict JSON helpers (crypto.c)
typedef int (*fg_json_iter_cb)(const char *key, size_t key_len, const char *val, size_t val_len, void *ud);
int fg_json_iter_object(const char *json, size_t len, fg_json_iter_cb cb, void *ud);
int fg_json_get_string(const char *json, size_t len, const char *key, char *out, size_t out_cap);
int fg_json_get_int64(const char *json, size_t len, const char *key, int64_t *out);
int fg_json_get_double(const char *json, size_t len, const char *key, double *out);
int fg_json_get_bool(const char *json, size_t len, const char *key, bool *out);
int fg_json_get_raw(const char *json, size_t len, const char *key, const char **val_out, size_t *val_len_out);
int fg_json_unquote_string(const char *val, size_t vlen, char *out, size_t out_cap);
size_t fg_json_escape(const char *in, char *out, size_t out_cap);

// Password, username, Argon2id & WebAuthn/COSE verification (crypto.c)
typedef struct fg_argon2_params {
	uint32_t time;
	uint32_t memory_kib;
	uint8_t threads;
	uint32_t key_len;
	uint32_t salt_len;
} fg_argon2_params;

int fg_username_normalize(const char *in, char out[32]);
int fg_password_validate(const char *pw, char *err_msg, size_t err_cap);
int fg_argon2id_hash(const char *pw, const fg_argon2_params *params, char *out, size_t out_cap);
int fg_argon2id_verify(const char *pw, const char *phc, const fg_argon2_params *cur, bool *rehash_out);
void fg_argon2id_dummy(const char *pw, const fg_argon2_params *params);

typedef struct fg_passkey_config {
	bool enabled;
	char rp_id[256];
	char display_name[128];
	char origins[8][256];
	size_t origin_count;
} fg_passkey_config;

typedef struct fg_webauthn_att_out {
	uint8_t cred_id[256];
	size_t cred_id_len;
	uint8_t cose_key[512];
	size_t cose_key_len;
	uint8_t aaguid[16];
	uint32_t sign_count;
	char fmt[32];
} fg_webauthn_att_out;

int fg_webauthn_verify_attestation(const fg_passkey_config *cfg, const char *expected_challenge,
                                   const char *client_data_b64u, const char *att_obj_b64u,
                                   fg_webauthn_att_out *out, char *err_msg, size_t err_cap);
int fg_webauthn_verify_assertion(const fg_passkey_config *cfg, const char *expected_challenge,
                                 const char *client_data_b64u, const char *auth_data_b64u,
                                 const char *sig_b64u, const uint8_t *cose_key, size_t cose_key_len,
                                 uint32_t *sign_count_out, char *err_msg, size_t err_cap);

// ---- Deterministic PRNG (fgrand.c) -----------------------------------------------------------

typedef struct fg_rand {
	uint64_t state;
} fg_rand;

void fg_rand_init(fg_rand *g, uint64_t seed);
uint64_t fg_rand_seed(const uint8_t *secret, size_t secret_len, const char *label, const char *run_id);
uint64_t fg_rand_next_u64(fg_rand *g);
uint32_t fg_rand_next_u32(fg_rand *g);
int fg_rand_range(fg_rand *g, int min_val, int max_val);
float fg_rand_next_float(fg_rand *g);

// ---- Sharded rate limiting & IP ban table (rate_limit.c) -------------------------------------

#define FG_RL_SHARDS 16U

typedef struct fg_rate_window {
	char ip[64];
	uint64_t start_ms;
	int count;
	uint8_t state; // 0 = empty, 1 = occupied, 2 = tombstone
} fg_rate_window;

typedef struct fg_rate_shard {
	pthread_mutex_t mu;
	fg_rate_window *table;
	size_t cap; // power of 2
	size_t used;
	uint64_t last_sweep_ms;
} fg_rate_shard;

typedef struct fg_rate_limiter {
	fg_rate_shard shards[FG_RL_SHARDS];
	_Atomic int rate_per_minute;
	pthread_rwlock_t ban_lock;
	char banned_ips[FG_MAX_BANNED_IPS][64];
	_Atomic size_t banned_count;
} fg_rate_limiter;

int fg_rate_limiter_init(fg_rate_limiter *rl, int rate_per_minute, int capacity);
void fg_rate_limiter_free(fg_rate_limiter *rl);
void fg_rate_limiter_reconfigure(fg_rate_limiter *rl, int rate_per_minute, int capacity, const char *banned_csv);
int fg_rate_limiter_is_banned(fg_rate_limiter *rl, const char *ip);
int fg_rate_limiter_allow(fg_rate_limiter *rl, const char *ip, uint64_t now_ms);

// ---- Simulation (sim.c) ----------------------------------------------------------------------

#define FG_SIM_MAX_PARTS     64
#define FG_SIM_MAX_BANDS     16
#define FG_SIM_MAX_BOXES     16
#define FG_SIM_MAX_COLLIDERS 16
#define FG_SIM_MAX_OBSTACLES 64

enum fg_motion_kind {
	FG_MOTION_STATIC = 0,
	FG_MOTION_HAMMER = 1,
	FG_MOTION_NOBIRU = 2,
	FG_MOTION_MOVEBLOCK = 3
};

enum fg_collider_kind {
	FG_COLLIDER_BOX = 0,
	FG_COLLIDER_SPHERE = 1,
	FG_COLLIDER_CAPSULE = 2
};

typedef struct fg_sim_motion {
	enum fg_motion_kind kind;
	float pivot_x;
	float pivot_y;
	float direction;
	float move_dx;
	float move_dy;
} fg_sim_motion;

typedef struct fg_sim_band {
	float z_offset;
	float z_depth;
	float min_x;
	float max_x;
	float min_y;
	float max_y;
	fg_sim_motion motion;
} fg_sim_band;

typedef struct fg_sim_part {
	char id[64];
	bool animated;
	fg_sim_band bands[FG_SIM_MAX_BANDS];
	size_t band_count;
} fg_sim_part;

typedef struct fg_sim_player_box {
	float min_x, max_x;
	float min_y, max_y;
	float min_z, max_z;
} fg_sim_player_box;

typedef struct fg_sim_player_collider {
	enum fg_collider_kind kind;
	float centre_x, centre_y, centre_z;
	float radius;
	float half_length;
	float half_x, half_y, half_z;
	char direction; // 'x', 'y', 'z'
} fg_sim_player_collider;

typedef struct fg_sim_config {
	int tick_rate;
	float obstacle_interval;
	float start_delay_chunk_distance;
	float camera_start_z;
	float start_player_z;
	float player_half_width;
	float player_min_y;
	float player_max_y;
	float player_min_z;
	float player_max_z;
	fg_sim_player_box player_boxes[FG_SIM_MAX_BOXES];
	size_t player_box_count;
	fg_sim_player_collider player_colliders[FG_SIM_MAX_COLLIDERS];
	size_t player_collider_count;
	int background_count;
	int river_color_count;
	float level_mode_speed[6];
	fg_sim_part seed_parts[FG_SIM_MAX_PARTS];
	size_t seed_part_count;
	uint8_t hash[32];
	char hash_hex[65];
	float hull_min_z;
	float hull_max_z;
	bool valid;
} fg_sim_config;

typedef struct fg_sim_obstacle {
	int part_index;
	float pos_z;
	bool is_goal;
} fg_sim_obstacle;

typedef struct fg_sim_level {
	uint64_t seed;
	int level;
	int length;
	int use_max_parts;
	float start_speed;
	float goal_z;
	int background_num;
	int river_color;
	fg_sim_obstacle obstacles[FG_SIM_MAX_OBSTACLES];
	size_t obstacle_count;
	bool static_move_blocks;
} fg_sim_level;

typedef struct fg_sim_state {
	int tick;
	float pos_x;
	float pos_z;
	float speed;
	float score;
	int bananas;
	int diamonds;
	bool alive;
	bool cleared;
	bool invincible;
	int immunities;
	int immunity_until_tick;
} fg_sim_state;

int fg_sim_config_load_json(const char *json, size_t len, fg_sim_config *out);
int fg_sim_config_load_file(const char *path, fg_sim_config *out);
void fg_sim_config_default_minimal(fg_sim_config *out);
int fg_sim_config_validate(const fg_sim_config *cfg);
void fg_sim_config_hash(const fg_sim_config *cfg, uint8_t out[32]);

int fg_sim_level_length(int level);
int fg_sim_use_max_seed_parts(int level, int parts_len);
float fg_sim_level_start_speed(int level, const float table[6]);
int fg_sim_generate_level(const fg_sim_config *cfg, uint64_t seed, int level, fg_sim_level *out);
fg_sim_state fg_sim_new_state(const fg_sim_config *cfg, const fg_sim_level *level);
fg_sim_state fg_sim_step_grace(const fg_sim_config *cfg, const fg_sim_level *level,
                               fg_sim_state state, int8_t input, bool immune, bool *grace_out);
fg_sim_state fg_sim_advance_grace(const fg_sim_config *cfg, const fg_sim_level *level,
                                  fg_sim_state state, const int8_t *inputs, size_t count, bool *grace_out);
fg_sim_state fg_sim_advance_immune(const fg_sim_config *cfg, const fg_sim_level *level,
                                   fg_sim_state state, const int8_t *inputs, size_t count);
int fg_sim_max_ticks(const fg_sim_config *cfg, const fg_sim_level *level);
bool fg_sim_matches(const fg_sim_state *server, const fg_sim_state *client, float tolerance);
float fg_sim_banana_coef_at(float pos_z);
float fg_sim_sum_banana_coefs(const float *picks, size_t count, float max_z);

// ---- GorillaEye inputs & validation (gorillaeye.c) -------------------------------------------

#define FG_GE_REASON_REPLAY_MISMATCH "replay_mismatch"
#define FG_GE_REASON_DEATH_DETECTED  "death_detected"
#define FG_GE_REASON_INPUT_FLOOD     "input_flood"
#define FG_GE_REASON_TOO_FAST        "too_fast"
#define FG_GE_REASON_EXPIRED         "expired"
#define FG_GE_REASON_REWARD_MISMATCH "reward_mismatch"
#define FG_GE_REASON_OUT_OF_ORDER    "segment_out_of_order"
#define FG_GE_REASON_CONFLICT        "segment_conflict"
#define FG_GE_REASON_BUDGET          "run_budget_exceeded"
#define FG_GE_REASON_STATE_LOST      "run_state_lost"
#define FG_GE_REASON_CONFIG_CHANGED  "run_config_changed"
#define FG_GE_REASON_BAD_INPUTS      "invalid_inputs"

typedef struct fg_ge_heuristics {
	float max_change_rate;
	int min_hold_ticks;
} fg_ge_heuristics;

typedef struct fg_ge_run {
	char run_id[64];
	char account_id[64];
	char mode[16];
	int level;
	uint64_t seed;
	int tick_rate;
	int segment_ticks;
	int max_ticks;
	int max_segments;
	int64_t expires_at_sec;
} fg_ge_run;

typedef struct fg_ge_segment {
	int index;
	const int8_t *inputs;
	size_t input_count;
	fg_sim_state client_state;
	bool final;
	const float *banana_picks;
	size_t banana_pick_count;
} fg_ge_segment;

typedef struct fg_ge_verdict {
	bool accepted;
	const char *reason;
	fg_sim_state server_state;
	int next_segment;
	bool settled;
	float banana_coef_gain;
} fg_ge_verdict;

typedef struct fg_ge_validator {
	const fg_sim_config *config;
	fg_ge_heuristics limits;
	float min_pacing_ratio;
	float tolerance;
} fg_ge_validator;

int fg_ge_encode_binary_inputs(const int8_t *inputs, size_t count, uint8_t *out, size_t out_cap, size_t *out_len);
int fg_ge_decode_binary_inputs(const uint8_t *encoded, size_t len, int max_ticks,
                               int8_t *out, size_t out_cap, size_t *out_count);
int fg_ge_encode_inputs_adaptive(const int8_t *inputs, size_t count, char *out, size_t out_cap);
int fg_ge_decode_inputs(const char *encoded, size_t len, int segment_ticks,
                        int8_t *out, size_t out_cap, size_t *out_count);
const char *fg_ge_inspect_inputs(const int8_t *inputs, size_t count, fg_ge_heuristics limits);
fg_ge_verdict fg_ge_validate(const fg_ge_validator *v, const fg_ge_run *run, const fg_sim_level *level,
                             fg_sim_state state, const fg_ge_segment *seg,
                             int64_t run_age_ms, int64_t now_sec);

// ---- Loot config (loot.c) --------------------------------------------------------------------

#define FG_LOOT_MAX_ALLOWED 64
#define FG_LOOT_MAX_TABLES  16
#define FG_LOOT_MAX_REWARDS 16

typedef struct fg_loot_reward {
	char item_id[64];
	int quantity;
	int64_t weight;
} fg_loot_reward;

typedef struct fg_loot_table {
	char container_id[64];
	char key_id[64];
	fg_loot_reward rewards[FG_LOOT_MAX_REWARDS];
	size_t reward_count;
	int64_t total_weight;
} fg_loot_table;

typedef struct fg_loot_config {
	char source[256];
	char revision[128];
	char allowed_ids[FG_LOOT_MAX_ALLOWED][64];
	size_t allowed_count;
	fg_loot_table tables[FG_LOOT_MAX_TABLES];
	size_t table_count;
	bool loaded;
} fg_loot_config;

int fg_loot_valid_id(const char *s);
int fg_loot_load_json(const char *json, size_t len, fg_loot_config *out);
int fg_loot_load_file(const char *path, fg_loot_config *out);
const fg_loot_table *fg_loot_find_table(const fg_loot_config *cfg, const char *container_id);
const fg_loot_reward *fg_loot_draw(const fg_loot_table *table, uint64_t rand_u64);

// ---- Auth & tokens (auth.c) ------------------------------------------------------------------

typedef struct fg_principal {
	char account_id[64];
	char session_id[64];
	bool is_anonymous;
} fg_principal;

typedef struct fg_token_mgr {
	uint8_t signing_key[64];
	size_t signing_key_len;
	char key_id[16];
	int access_ttl_sec;
	int refresh_ttl_sec;
} fg_token_mgr;

int fg_token_mgr_init(fg_token_mgr *tm, const char *secret_hex, int access_ttl_sec, int refresh_ttl_sec);
int fg_token_mint_access(const fg_token_mgr *tm, const fg_principal *p, int64_t now_sec,
                         char *out_token, size_t out_cap, int64_t *exp_out);
int fg_token_verify_access(const fg_token_mgr *tm, const char *token, int64_t now_sec,
                           fg_redis_client *redis, fg_principal *out);
int fg_token_new_refresh(char *out_plain, size_t plain_cap, uint8_t out_digest[32]);
void fg_token_refresh_digest(const char *plain, uint8_t out_digest[32]);
void fg_ip_digest(const char *ip, uint8_t out_digest[32]);
int fg_session_revoke(fg_redis_client *redis, const char *session_id, int ttl_sec);
int fg_account_revoke_all(fg_redis_client *redis, const char *account_id, int64_t now_sec, int ttl_sec);

// ---- WebSocket binary framing & gateway (fg_ws.c) --------------------------------------------

#define FG_WS_BIN_HEADER_LEN 14U
#define FG_WS_BIN_VERSION    2U
#define FG_WS_BIN_COMMAND    1U
#define FG_WS_BIN_REPLY      2U
#define FG_WS_BIN_EVENT      3U

int fg_ws_encode_binary_frame(uint8_t kind, uint32_t seq, const uint8_t *payload, size_t payload_len,
                              uint8_t *out, size_t out_cap, size_t *out_len);
int fg_ws_decode_binary_frame(const uint8_t *frame, size_t frame_len, uint32_t *seq_out,
                              uint8_t *kind_out, const uint8_t **payload_out, size_t *payload_len_out);

typedef struct fg_ws_peer {
	uint64_t conn_id;
	fg_ws_conn *conn;
	char account_id[64];
	char bearer[1024];
	bool is_v2;
	bool in_use;
} fg_ws_peer;

typedef struct fg_play_lock {
	char account_id[64];
	uint64_t conn_id;
	bool in_use;
} fg_play_lock;

// ---- InfiniCoin & Snapshot types -------------------------------------------------------------

typedef struct fg_bignum {
	double base;
	long long k_power;
} fg_bignum;

typedef struct fg_wallet {
	fg_bignum gold;
	fg_bignum diamond;
	fg_bignum banana;
} fg_wallet;

typedef struct fg_player_snapshot {
	char display_name[64];
	char username[64];
	bool is_anonymous;
	int cleared_level;
	int endless_best;
	int slot_machine_level;
	int player_rank;
	int chest_progress;
	fg_wallet wallet;
	int selected_skin_id;
	int selected_wing_id;
	int slot_jackpot_remaining;
} fg_player_snapshot;

// ---- Main context (fg_api.c) -----------------------------------------------------------------

#define FG_ACCT_LOCK_SHARDS 64U

struct fg_ctx {
	pthread_rwlock_t cfg_lock;
	fg_config cfg;
	fg_host_env env;
	fg_sim_config *sim;
	fg_loot_config *loot;
	fg_token_mgr tokens;
	fg_argon2_params argon2;
	fg_passkey_config passkeys;
	uint8_t run_secret[256];
	size_t run_secret_len;
	fg_rate_limiter limiter;

	pthread_mutex_t run_mu; // Serializes in-flight segment state transitions per process
	pthread_mutex_t ws_mu;
	pthread_mutex_t acct_mu[FG_ACCT_LOCK_SHARDS];
	fg_ws_peer peers[FG_MAX_WS_PEERS];
	fg_play_lock locks[FG_MAX_WS_PEERS];

	// Lock-free telemetry counters
	_Atomic uint64_t http_requests;
	_Atomic uint64_t ws_commands;
	_Atomic uint64_t rate_limited;
	_Atomic uint64_t banned_rejects;
	_Atomic uint64_t runs_started;
	_Atomic uint64_t segments_accepted;
	_Atomic uint64_t segments_rejected;
	_Atomic uint64_t reloads;

	// Cached /readyz probe (1s TTL) to prevent unauthenticated PG pool exhaustion
	_Atomic uint64_t ready_checked_ms;
	_Atomic int ready_ok;
};

uint64_t fg_now_ms(const fg_ctx *ctx);
int64_t fg_wall_sec(const fg_ctx *ctx);
int fg_on_http_internal(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                        bool from_socket, const fg_principal *pre_verified);

// Shared HTTP/PG/snapshot helpers (fg_api.c)
int fg_write_err(fg_http_resp *resp, int status, const char *code, const char *msg);
const char *fg_get_header(const fg_http_req *req, const char *name);
void fg_acct_lock(fg_ctx *ctx, const char *account_id);
void fg_acct_unlock(fg_ctx *ctx, const char *account_id);
int fg_pg_exec(fg_ctx *ctx, const char *sql, int nparams, const char *const *params, fg_pg_result *out);
bool fg_pg_is_unique_violation(const fg_pg_result *res, const char *constraint_hint);
int fg_device_key_digest_hex(const char *dkey, char hex_out[65]);
void fg_random_gorilla_name(char *out, size_t cap);
void fg_load_snapshot(fg_ctx *ctx, const char *acct_id, bool is_anon_hint, fg_player_snapshot *snap);
int fg_issue_session_tokens(fg_ctx *ctx, const char *acct_id, bool is_anon, const char *user_agent,
                            const char *cip, char *out_access, size_t access_cap,
                            char *out_refresh, size_t refresh_cap, int *out_expires_in,
                            char out_sess_id[37]);
int fg_emit_account_response(fg_http_resp *resp, const char *acct_id, const char *display_name,
                             const char *username, bool is_anon, const char *created_at,
                             const char *access_tok, const char *refresh_plain, int expires_in,
                             const char *sess_id, bool include_created, bool created, const char *cip);

// InfiniCoin & skins helpers (fg_economy.c)
bool fg_bignum_valid(fg_bignum v);
fg_bignum fg_bignum_normalize(fg_bignum v);
int fg_bignum_cmp(fg_bignum l, fg_bignum r);
fg_bignum fg_bignum_add(fg_bignum l, fg_bignum r);
int fg_bignum_sub(fg_bignum l, fg_bignum r, fg_bignum *out);
fg_bignum fg_bignum_scale(fg_bignum v, double factor);
fg_bignum fg_gatcha_cost_for_owned(int owned_gorillas);
void fg_append_skins_sb(fg_ctx *ctx, const char *acct_id, int sel_skin, int sel_wing, fg_strbuf *sb);
void fg_append_wallet_sb(const fg_wallet *w, fg_strbuf *sb);
void fg_idempotency_key_hash_hex(const char *key, char hex_out[65]);

// Sub-routers (fg_accounts.c & fg_economy.c)
// Return 1 if handled, 0 if path did not match.
int fg_accounts_handle_public(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                              const char *path, const char *cip);
int fg_accounts_handle_authed(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                              const char *path, const fg_principal *pr, const char *cip);
int fg_economy_handle_public(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                             const char *path);
int fg_economy_handle_authed(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp,
                             const char *path, const fg_principal *pr);

#endif
