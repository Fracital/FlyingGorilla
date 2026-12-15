/*
 * src/c/main.c - Thin standalone CLI wrapper for local dev/testing of libflyinggorilla.a.
 */
#include "flyinggorilla/fg.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

int main(int argc, char **argv) {
	const char *redis_host = getenv("FG_REDIS_HOST");
	const char *redis_pass = getenv("FG_REDIS_PASSWORD");
	const char *pg_url = getenv("FG_PG_URL");
	const char *req_path = (argc > 1 && argv[1][0]) ? argv[1] : "/healthz";
	const char *req_method = (argc > 2 && argv[2][0]) ? argv[2] : "GET";

	fg_redis_client *redis = redis_host ? fg_redis_client_new_tcp(redis_host, 6379, redis_pass, 1, 500) : NULL;
	fg_pg_pool *pg = pg_url ? fg_pg_pool_new_libpq(pg_url, 4, 2) : NULL;

	fg_config cfg;
	fg_config_defaults(&cfg);
	cfg.allow_dev_defaults = 1;
	fg_config_from_env(&cfg);

	fg_host_env env = {
		.redis = redis,
		.pg = pg,
		.now_ms = NULL,
		.wall_sec = NULL,
		.clock_ud = NULL,
	};

	char err[256] = "";
	fg_ctx *fg = fg_new(&cfg, &env, err, sizeof(err));
	if (!fg) {
		fprintf(stderr, "fg-standalone: init failed: %s\n", err);
		fg_pg_pool_free(pg);
		fg_redis_client_free(redis);
		return 1;
	}

	fg_http_req req = {
		.method = req_method,
		.path = req_path,
		.query = "",
		.host = "localhost",
		.client_ip = "127.0.0.1",
		.headers = NULL,
		.header_count = 0,
		.body = NULL,
		.body_len = 0,
	};
	fg_http_resp resp;
	fg_http_resp_init(&resp);
	int handled = fg_on_http(fg, &req, &resp);
	printf("fg-standalone: abi=%u handled=%d status=%d body=%.*s\n",
	       FG_ABI_VERSION, handled, resp.status, (int)resp.body_len,
	       resp.body ? (const char *)resp.body : "");
	fg_http_resp_free(&resp);

	fg_free(fg);
	fg_pg_pool_free(pg);
	fg_redis_client_free(redis);
	return 0;
}
