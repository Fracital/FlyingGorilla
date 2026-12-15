/*
 * src/c/hw_module.c - holyWisp one-line App Integration ABI (HW_APP_ABI_VERSION 1) entrypoint.
 *
 * Exports `const hw_app_module *hw_app_module_v1(void)` for both static bundling in
 * libflyinggorilla.a and dynamic loading as libhw_flyinggorilla.so via `use flyinggorilla;`.
 *
 * Directly reuses holyWisp's borrowed host->redis and host->pg pools without duplicating
 * connection pools and without destroying borrowed pools in .destroy.
 */
#include "flyinggorilla/fg.h"
#include "holywisp/app.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#if defined(__GNUC__) || defined(__clang__)
#define FG_EXPORT __attribute__((visibility("default")))
#else
#define FG_EXPORT
#endif

// ---- Non-owning forwarding adapters for borrowed host->redis and host->pg --------------------

static int adapt_redis_hmget(void *impl, const char *key, const char *const *fields,
                             size_t field_count, char **vals_out, size_t *lens_out) {
	hw_app_redis *r = (hw_app_redis *)impl;
	if (!r || !r->ops || !r->ops->hmget) return -1;
	return r->ops->hmget(r->impl, key, fields, field_count, vals_out, lens_out);
}

static int adapt_redis_get(void *impl, const char *key, char **val_out, size_t *len_out) {
	hw_app_redis *r = (hw_app_redis *)impl;
	if (!r || !r->ops || !r->ops->get) return -1;
	return r->ops->get(r->impl, key, val_out, len_out);
}

static int adapt_redis_set(void *impl, const char *key, const void *val, size_t len, uint64_t ttl_ms) {
	hw_app_redis *r = (hw_app_redis *)impl;
	if (!r || !r->ops || !r->ops->set) return -1;
	return r->ops->set(r->impl, key, val, len, ttl_ms);
}

static int adapt_redis_del(void *impl, const char *key) {
	hw_app_redis *r = (hw_app_redis *)impl;
	if (!r || !r->ops || !r->ops->del) return -1;
	return r->ops->del(r->impl, key);
}

static int adapt_redis_publish(void *impl, const char *channel, const void *msg, size_t len) {
	hw_app_redis *r = (hw_app_redis *)impl;
	if (!r || !r->ops || !r->ops->publish) return -1;
	return r->ops->publish(r->impl, channel, msg, len);
}

static int adapt_redis_subscribe(void *impl, const char *channel, fg_redis_pubsub_cb cb, void *ud,
                                 void **sub_out) {
	hw_app_redis *r = (hw_app_redis *)impl;
	if (!r || !r->ops || !r->ops->subscribe) return -1;
	return r->ops->subscribe(r->impl, channel, cb, ud, sub_out);
}

static void adapt_redis_unsubscribe(void *impl, void *sub) {
	hw_app_redis *r = (hw_app_redis *)impl;
	if (!r || !r->ops || !r->ops->unsubscribe) return;
	r->ops->unsubscribe(r->impl, sub);
}

static const fg_redis_ops ADAPT_REDIS_OPS = {
	.hmget = adapt_redis_hmget,
	.get = adapt_redis_get,
	.set = adapt_redis_set,
	.del = adapt_redis_del,
	.publish = adapt_redis_publish,
	.subscribe = adapt_redis_subscribe,
	.unsubscribe = adapt_redis_unsubscribe,
	.destroy = NULL, // Borrowed from holyWisp: never destroy host->redis
};

static void free_app_pg_res(hw_app_pg_result *app_res) {
	if (!app_res || !app_res->rows) return;
	for (size_t i = 0; i < app_res->row_count; i++) {
		for (size_t c = 0; c < app_res->rows[i].col_count; c++) {
			free(app_res->rows[i].cols[c]);
		}
		free(app_res->rows[i].cols);
	}
	free(app_res->rows);
	app_res->rows = NULL;
	app_res->row_count = 0;
}

static int adapt_pg_exec_params(void *impl, const char *sql, int nparams,
                                const char *const *params, fg_pg_result *out) {
	hw_app_pg_pool *p = (hw_app_pg_pool *)impl;
	if (!p || !p->ops || !p->ops->exec_params || !out) return -1;

	hw_app_pg_result app_res;
	memset(&app_res, 0, sizeof(app_res));
	int rc = p->ops->exec_params(p->impl, sql, nparams, params, &app_res);
	memset(out, 0, sizeof(*out));
	memcpy(out->err, app_res.err, sizeof(out->err));
	if (rc != 0) {
		free_app_pg_res(&app_res);
		return rc;
	}

	out->col_count = app_res.col_count;
	if (app_res.row_count > 0 && app_res.rows) {
		out->rows = calloc(app_res.row_count, sizeof(*out->rows));
		if (!out->rows) {
			free_app_pg_res(&app_res);
			return -1;
		}
		out->row_count = app_res.row_count;
		for (size_t i = 0; i < app_res.row_count; i++) {
			out->rows[i].cols = app_res.rows[i].cols;
			out->rows[i].col_count = app_res.rows[i].col_count;
		}
		free(app_res.rows);
	}
	return 0;
}

static void adapt_pg_stats(void *impl, size_t *active_out, size_t *idle_out, size_t *max_out) {
	hw_app_pg_pool *p = (hw_app_pg_pool *)impl;
	if (!p || !p->ops || !p->ops->stats) return;
	p->ops->stats(p->impl, active_out, idle_out, max_out);
}

static const fg_pg_pool_ops ADAPT_PG_OPS = {
	.exec_params = adapt_pg_exec_params,
	.stats = adapt_pg_stats,
	.destroy = NULL, // Borrowed from holyWisp: never destroy host->pg
};

// ---- Module state & hw_app_module callbacks --------------------------------------------------

typedef struct fg_mod_state {
	fg_redis_client *redis_wrap;
	fg_pg_pool *pg_wrap;
	fg_ctx *fg;
	char host_arg[1024];
} fg_mod_state;

static void *mod_init(const hw_app_host_ctx *host, char *err, size_t err_cap) {
	if (!host || host->abi_version != HW_APP_ABI_VERSION) {
		if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: unsupported hw_app ABI version");
		return NULL;
	}
	fg_mod_state *st = calloc(1, sizeof(*st));
	if (!st) {
		if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: out of memory");
		return NULL;
	}
	if (host->redis) {
		st->redis_wrap = fg_redis_client_wrap(host->redis, &ADAPT_REDIS_OPS, 0);
		if (!st->redis_wrap) {
			free(st);
			if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: failed to wrap host redis");
			return NULL;
		}
	}
	if (host->pg) {
		st->pg_wrap = fg_pg_pool_wrap(host->pg, &ADAPT_PG_OPS, 0);
		if (!st->pg_wrap) {
			fg_redis_client_free(st->redis_wrap);
			free(st);
			if (err && err_cap) snprintf(err, err_cap, "flyinggorilla: failed to wrap host pg pool");
			return NULL;
		}
	}

	fg_config cfg;
	fg_config_defaults(&cfg);
	fg_config_from_env(&cfg);
	if (host->arg && *host->arg) {
		snprintf(st->host_arg, sizeof(st->host_arg), "%s", host->arg);
		fg_config_apply_arg(&cfg, st->host_arg);
	}

	fg_host_env env = {
		.redis = st->redis_wrap,
		.pg = st->pg_wrap,
		.now_ms = host->now_ms,
		.wall_sec = host->wall_sec,
		.clock_ud = host->clock_ud,
	};
	st->fg = fg_new(&cfg, &env, err, err_cap);
	if (!st->fg) {
		fg_pg_pool_free(st->pg_wrap);
		fg_redis_client_free(st->redis_wrap);
		free(st);
		return NULL;
	}
	return st;
}

static int mod_on_http(void *state, const hw_app_http_req *req, hw_app_http_resp *resp) {
	fg_mod_state *st = (fg_mod_state *)state;
	if (!st || !st->fg || !req || !resp) return -1;

	fg_http_header hdrs[HW_APP_MAX_HEADERS];
	size_t hcount = req->header_count < HW_APP_MAX_HEADERS ? req->header_count : HW_APP_MAX_HEADERS;
	for (size_t i = 0; i < hcount; i++) {
		hdrs[i].name = req->headers[i].name;
		hdrs[i].value = req->headers[i].value;
	}
	fg_http_req freq = {
		.method = req->method,
		.path = req->path,
		.query = req->query ? req->query : "",
		.host = req->host ? req->host : "",
		.client_ip = req->client_ip ? req->client_ip : "",
		.headers = hcount > 0 ? hdrs : NULL,
		.header_count = hcount,
		.body = req->body,
		.body_len = req->body_len,
	};

	fg_http_resp fresp;
	fg_http_resp_init(&fresp);
	int rc = fg_on_http(st->fg, &freq, &fresp);
	if (rc == 1) {
		resp->status = fresp.status;
		snprintf(resp->content_type, sizeof(resp->content_type), "%s", fresp.content_type);
		resp->extra_header_count =
			fresp.extra_header_count < HW_APP_MAX_HEADERS ? fresp.extra_header_count : HW_APP_MAX_HEADERS;
		for (size_t i = 0; i < resp->extra_header_count; i++) {
			snprintf(resp->extra_headers[i], sizeof(resp->extra_headers[0]), "%s",
			         fresp.extra_headers[i]);
		}
		// Respect holyWisp's inline_body small-buffer optimization: never free(resp->inline_body).
		if (resp->body && resp->body != resp->inline_body) {
			free(resp->body);
			resp->body = NULL;
			resp->body_cap = 0;
		}
		if (fresp.body_len < HW_APP_INLINE_BODY) {
			resp->body = resp->inline_body;
			resp->body_cap = HW_APP_INLINE_BODY - 1;
			if (fresp.body_len > 0 && fresp.body) memcpy(resp->inline_body, fresp.body, fresp.body_len);
			resp->inline_body[fresp.body_len] = '\0';
			resp->body_len = fresp.body_len;
			fg_http_resp_free(&fresp);
		} else {
			resp->body = fresp.body;
			resp->body_len = fresp.body_len;
			resp->body_cap = fresp.body_cap;
			fresp.body = NULL;
		}
	} else {
		fg_http_resp_free(&fresp);
	}
	return rc;
}

typedef struct ws_bridge_ctx {
	hw_app_ws_conn *host_conn;
	fg_ws_conn fg_conn;
} ws_bridge_ctx;

static int ws_bridge_send(fg_ws_conn *c, enum fg_ws_opcode op, const uint8_t *data, size_t len) {
	ws_bridge_ctx *b = (ws_bridge_ctx *)c->transport_ud;
	if (!b || !b->host_conn || !b->host_conn->send) return -1;
	return b->host_conn->send(b->host_conn, (enum hw_app_ws_opcode)op, data, len);
}

static void ws_bridge_close(fg_ws_conn *c, uint16_t code, const char *reason) {
	ws_bridge_ctx *b = (ws_bridge_ctx *)c->transport_ud;
	if (!b || !b->host_conn || !b->host_conn->close) return;
	b->host_conn->close(b->host_conn, code, reason);
}

static int mod_on_ws(void *state, hw_app_ws_conn *conn, const hw_app_ws_frame *frame) {
	fg_mod_state *st = (fg_mod_state *)state;
	if (!st || !st->fg || !conn || !frame) return -1;

	// Only claim /socket and /fg/socket so we never clobber app_ud for other holyWisp modules.
	const char *p = conn->path ? conn->path : "";
	if (strcmp(p, "/socket") != 0 && strcmp(p, "/fg/socket") != 0) return 0;

	ws_bridge_ctx *b = (ws_bridge_ctx *)conn->app_ud;
	if (frame->opcode == HW_APP_WS_OPEN && !b) {
		b = calloc(1, sizeof(*b));
		if (!b) return -1;
		b->host_conn = conn;
		b->fg_conn.conn_id = conn->conn_id;
		b->fg_conn.path = conn->path;
		b->fg_conn.query = conn->query;
		b->fg_conn.client_ip = conn->client_ip;
		b->fg_conn.bearer_token = conn->bearer_token;
		b->fg_conn.send = ws_bridge_send;
		b->fg_conn.close = ws_bridge_close;
		b->fg_conn.transport_ud = b;
		conn->app_ud = b;
	}
	if (!b) return 0;

	fg_ws_frame fframe = {
		.opcode = (enum fg_ws_opcode)frame->opcode,
		.data = frame->data,
		.len = frame->len,
	};
	int rc = fg_on_ws(st->fg, &b->fg_conn, &fframe);
	if (frame->opcode == HW_APP_WS_CLOSE || rc == 0) {
		conn->app_ud = NULL;
		free(b);
	}
	return rc;
}

static int mod_on_reload(void *state, char *err, size_t err_cap) {
	fg_mod_state *st = (fg_mod_state *)state;
	if (!st || !st->fg) return -1;
	return fg_reload(st->fg, st->host_arg[0] ? st->host_arg : NULL, err, err_cap);
}

static void mod_destroy(void *state) {
	fg_mod_state *st = (fg_mod_state *)state;
	if (!st) return;
	fg_free(st->fg);
	// Free non-owning wrappers only; host->pg and host->redis stay owned by holyWisp.
	fg_pg_pool_free(st->pg_wrap);
	fg_redis_client_free(st->redis_wrap);
	free(st);
}

static const hw_app_module FG_MODULE = {
	.abi_version = HW_APP_ABI_VERSION,
	.name = "flyinggorilla",
	.default_mounts = {
		"/healthz",
		"/readyz",
		"/socket",
		"/v1/",
		"/v2/",
		"/fg/socket",
		"/fg/api/",
	},
	.default_mount_count = 7,
	.init = mod_init,
	.on_http = mod_on_http,
	.on_ws = mod_on_ws,
	.allow_domain = NULL,
	.on_reload = mod_on_reload,
	.destroy = mod_destroy,
};

FG_EXPORT const hw_app_module *hw_app_module_v1(void);

FG_EXPORT const hw_app_module *hw_app_module_v1(void) {
	return &FG_MODULE;
}
