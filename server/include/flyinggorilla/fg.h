/*
 * flyinggorilla/fg.h - Flying Gorilla C11 backend static library (libflyinggorilla.a)
 * and holyWisp App Integration ABI (HW_APP_ABI_VERSION 1) core API.
 *
 * Designed to run both standalone and in-process inside holyWisp (`use flyinggorilla;`)
 * sharing holyWisp's Redis and Postgres connection pools without duplicating them and
 * without destroying borrowed pools in .destroy.
 */
#ifndef FLYINGGORILLA_FG_H
#define FLYINGGORILLA_FG_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define FG_ABI_VERSION        1U
#define FG_MAX_HEADERS        16
#define FG_MAX_HEADER_LINE    256
#define FG_MAX_BANNED_IPS     256
#define FG_MAX_WS_PEERS       512
#define FG_WS_MAX_FRAME_BYTES 65536U

// ---- Shared Redis client wrapper (borrows holyWisp hw_app_redis when hosted) -----------------

typedef void (*fg_redis_pubsub_cb)(const char *channel, const char *msg, size_t msg_len, void *ud);

typedef struct fg_redis_ops {
	int (*hmget)(void *impl, const char *key, const char *const *fields, size_t field_count,
	             char **vals_out, size_t *lens_out);
	int (*get)(void *impl, const char *key, char **val_out, size_t *len_out);
	int (*set)(void *impl, const char *key, const void *val, size_t len, uint64_t ttl_ms);
	int (*del)(void *impl, const char *key);
	int (*publish)(void *impl, const char *channel, const void *msg, size_t len);
	int (*subscribe)(void *impl, const char *channel, fg_redis_pubsub_cb cb, void *ud, void **sub_out);
	void (*unsubscribe)(void *impl, void *sub);
	void (*destroy)(void *impl);
} fg_redis_ops;

typedef struct fg_redis_client {
	void *impl;
	const fg_redis_ops *ops;
	int owns_impl;
} fg_redis_client;

fg_redis_client *fg_redis_client_new_tcp(const char *host, uint16_t port, const char *password,
                                         int db, int timeout_ms);
fg_redis_client *fg_redis_client_wrap(void *impl, const fg_redis_ops *ops, int owns_impl);
void fg_redis_client_free(fg_redis_client *rc);

// ---- Shared Postgres pool wrapper (borrows holyWisp hw_app_pg_pool when hosted) --------------

typedef struct fg_pg_row {
	char **cols;
	size_t col_count;
} fg_pg_row;

typedef struct fg_pg_result {
	fg_pg_row *rows;
	size_t row_count;
	size_t col_count;
	char err[256];
} fg_pg_result;

void fg_pg_result_free(fg_pg_result *res);

typedef struct fg_pg_pool_ops {
	int (*exec_params)(void *impl, const char *sql, int nparams, const char *const *params,
	                   fg_pg_result *out);
	void (*stats)(void *impl, size_t *active_out, size_t *idle_out, size_t *max_out);
	void (*destroy)(void *impl);
} fg_pg_pool_ops;

typedef struct fg_pg_pool {
	void *impl;
	const fg_pg_pool_ops *ops;
	int owns_impl;
} fg_pg_pool;

fg_pg_pool *fg_pg_pool_new_libpq(const char *conninfo, size_t max_conns, int connect_timeout_s);
fg_pg_pool *fg_pg_pool_wrap(void *impl, const fg_pg_pool_ops *ops, int owns_impl);
void fg_pg_pool_free(fg_pg_pool *pool);

// ---- HTTP / WebSocket carrier types (collision-free with holywisp/app.h) ---------------------

typedef struct fg_http_header {
	const char *name;
	const char *value;
} fg_http_header;

typedef struct fg_http_req {
	const char *method;
	const char *path;
	const char *query;
	const char *host;
	const char *client_ip; // Verified peer IP from holyWisp (never spoofed X-Real-IP)
	const fg_http_header *headers;
	size_t header_count;
	const uint8_t *body;
	size_t body_len;
} fg_http_req;

typedef struct fg_http_resp {
	int status;
	char content_type[128];
	char extra_headers[FG_MAX_HEADERS][FG_MAX_HEADER_LINE];
	size_t extra_header_count;
	uint8_t *body;
	size_t body_len;
	size_t body_cap;
} fg_http_resp;

void fg_http_resp_init(fg_http_resp *resp);
void fg_http_resp_free(fg_http_resp *resp);
int fg_http_resp_add_header(fg_http_resp *resp, const char *name, const char *value);
int fg_http_resp_set_body(fg_http_resp *resp, const void *data, size_t len);
int fg_http_resp_set_json(fg_http_resp *resp, int status, const char *json);

enum fg_ws_opcode {
	FG_WS_OPEN = 0,
	FG_WS_TEXT = 1,
	FG_WS_BINARY = 2,
	FG_WS_CLOSE = 8,
	FG_WS_PING = 9,
	FG_WS_PONG = 10
};

typedef struct fg_ws_frame {
	enum fg_ws_opcode opcode;
	const uint8_t *data;
	size_t len;
} fg_ws_frame;

typedef struct fg_ws_conn fg_ws_conn;

typedef int (*fg_ws_send_fn)(fg_ws_conn *conn, enum fg_ws_opcode opcode, const uint8_t *data, size_t len);
typedef void (*fg_ws_close_fn)(fg_ws_conn *conn, uint16_t code, const char *reason);

struct fg_ws_conn {
	uint64_t conn_id;
	const char *path;
	const char *query;
	const char *client_ip;
	const char *bearer_token;
	fg_ws_send_fn send;
	fg_ws_close_fn close;
	void *transport_ud;
	void *app_ud;
};

// ---- Host environment & configuration --------------------------------------------------------

typedef struct fg_host_env {
	fg_redis_client *redis; // Borrowed when hosted in holyWisp
	fg_pg_pool *pg;         // Borrowed when hosted in holyWisp
	uint64_t (*now_ms)(void *clock_ud);
	int64_t (*wall_sec)(void *clock_ud);
	void *clock_ud;
} fg_host_env;

typedef struct fg_config {
	char token_secret_hex[256];
	char run_secret[256];
	char sim_config_path[512];
	char loot_config_path[512];
	char banned_ips_csv[2048];
	int rate_per_minute;
	int rate_capacity;
	int access_ttl_sec;
	int refresh_ttl_sec;
	int run_ttl_sec;
	int expose_product_http; // 1 = expose /v1/* and /v2/* over HTTP as well as /socket
	int allow_dev_defaults;  // 0 = fail closed unless secrets are configured; 1 = dev/test fallback
	float sim_tolerance;
} fg_config;

void fg_config_defaults(fg_config *cfg);
void fg_config_from_env(fg_config *cfg);
void fg_config_apply_arg(fg_config *cfg, const char *arg);

// ---- Telemetry & lifecycle -------------------------------------------------------------------

typedef struct fg_telemetry {
	uint64_t http_requests;
	uint64_t ws_commands;
	uint64_t rate_limited;
	uint64_t banned_rejects;
	uint64_t runs_started;
	uint64_t segments_accepted;
	uint64_t segments_rejected;
	uint64_t reloads;
} fg_telemetry;

typedef struct fg_ctx fg_ctx;

fg_ctx *fg_new(const fg_config *cfg, const fg_host_env *env, char *err, size_t err_cap);
void fg_free(fg_ctx *ctx);

int fg_reload(fg_ctx *ctx, const char *arg_override, char *err, size_t err_cap);
int fg_on_http(fg_ctx *ctx, const fg_http_req *req, fg_http_resp *resp);
int fg_on_ws(fg_ctx *ctx, fg_ws_conn *conn, const fg_ws_frame *frame);
void fg_get_telemetry(fg_ctx *ctx, fg_telemetry *out);

#ifdef __cplusplus
}
#endif

#endif
