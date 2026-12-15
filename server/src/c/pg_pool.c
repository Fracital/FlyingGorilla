/*
 * src/c/pg_pool.c - Bounded libpq Postgres pool for standalone mode + non-owning wrapper
 * for holyWisp's borrowed hw_app_pg_pool.
 */
#include "flyinggorilla/fg.h"

#include <pthread.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#if defined(FG_HAVE_LIBPQ) && FG_HAVE_LIBPQ
#include <libpq-fe.h>
#endif

void fg_pg_result_free(fg_pg_result *res) {
	if (!res) return;
	if (res->rows) {
		for (size_t i = 0; i < res->row_count; i++) {
			if (res->rows[i].cols) {
				for (size_t c = 0; c < res->rows[i].col_count; c++) {
					free(res->rows[i].cols[c]);
				}
				free(res->rows[i].cols);
			}
		}
		free(res->rows);
	}
	res->rows = NULL;
	res->row_count = 0;
	res->col_count = 0;
}

fg_pg_pool *fg_pg_pool_wrap(void *impl, const fg_pg_pool_ops *ops, int owns_impl) {
	if (!ops) return NULL;
	fg_pg_pool *pool = calloc(1, sizeof(*pool));
	if (!pool) return NULL;
	pool->impl = impl;
	pool->ops = ops;
	pool->owns_impl = owns_impl ? 1 : 0;
	return pool;
}

void fg_pg_pool_free(fg_pg_pool *pool) {
	if (!pool) return;
	if (pool->owns_impl && pool->ops && pool->ops->destroy) {
		pool->ops->destroy(pool->impl);
	}
	free(pool);
}

#if defined(FG_HAVE_LIBPQ) && FG_HAVE_LIBPQ

typedef struct libpq_pool {
	pthread_mutex_t mu;
	char conninfo[1024];
	PGconn **conns;
	int *busy;
	size_t max_conns;
	size_t active;
} libpq_pool;

static PGconn *pool_acquire(libpq_pool *p, size_t *slot_out) {
	pthread_mutex_lock(&p->mu);
	for (size_t i = 0; i < p->max_conns; i++) {
		if (!p->busy[i]) {
			p->busy[i] = 1;
			p->active++;
			PGconn *c = p->conns[i];
			p->conns[i] = NULL;
			pthread_mutex_unlock(&p->mu);
			if (!c || PQstatus(c) != CONNECTION_OK) {
				if (c) PQfinish(c);
				c = PQconnectdb(p->conninfo);
			}
			if (!c || PQstatus(c) != CONNECTION_OK) {
				if (c) PQfinish(c);
				pthread_mutex_lock(&p->mu);
				p->busy[i] = 0;
				p->active--;
				pthread_mutex_unlock(&p->mu);
				return NULL;
			}
			*slot_out = i;
			return c;
		}
	}
	pthread_mutex_unlock(&p->mu);
	return NULL;
}

static void pool_release(libpq_pool *p, size_t slot, PGconn *c) {
	if (c && PQstatus(c) != CONNECTION_OK) {
		PQfinish(c);
		c = NULL;
	}
	pthread_mutex_lock(&p->mu);
	p->conns[slot] = c;
	p->busy[slot] = 0;
	if (p->active > 0) p->active--;
	pthread_mutex_unlock(&p->mu);
}

static int libpq_exec_params(void *impl, const char *sql, int nparams, const char *const *params,
                             fg_pg_result *out) {
	libpq_pool *p = (libpq_pool *)impl;
	if (!p || !sql || !out) return -1;
	memset(out, 0, sizeof(*out));
	size_t slot = 0;
	PGconn *c = pool_acquire(p, &slot);
	if (!c) {
		snprintf(out->err, sizeof(out->err), "postgres connection unavailable");
		return -1;
	}
	PGresult *r = PQexecParams(c, sql, nparams, NULL, params, NULL, NULL, 0);
	if (!r) {
		snprintf(out->err, sizeof(out->err), "%s", PQerrorMessage(c));
		pool_release(p, slot, c);
		return -1;
	}
	ExecStatusType st = PQresultStatus(r);
	if (st != PGRES_TUPLES_OK && st != PGRES_COMMAND_OK) {
		snprintf(out->err, sizeof(out->err), "%s", PQresultErrorMessage(r));
		PQclear(r);
		pool_release(p, slot, c);
		return -1;
	}
	if (st == PGRES_TUPLES_OK) {
		int nrows = PQntuples(r);
		int ncols = PQnfields(r);
		out->col_count = (size_t)ncols;
		if (nrows > 0) {
			out->rows = calloc((size_t)nrows, sizeof(*out->rows));
			if (!out->rows) {
				PQclear(r);
				pool_release(p, slot, c);
				return -1;
			}
			out->row_count = (size_t)nrows;
			for (int i = 0; i < nrows; i++) {
				out->rows[i].col_count = (size_t)ncols;
				out->rows[i].cols = calloc((size_t)ncols, sizeof(char *));
				if (!out->rows[i].cols) {
					fg_pg_result_free(out);
					PQclear(r);
					pool_release(p, slot, c);
					return -1;
				}
				for (int j = 0; j < ncols; j++) {
					if (!PQgetisnull(r, i, j)) {
						out->rows[i].cols[j] = strdup(PQgetvalue(r, i, j));
						if (!out->rows[i].cols[j]) {
							fg_pg_result_free(out);
							PQclear(r);
							pool_release(p, slot, c);
							return -1;
						}
					}
				}
			}
		}
	}
	PQclear(r);
	pool_release(p, slot, c);
	return 0;
}

static void libpq_stats(void *impl, size_t *active_out, size_t *idle_out, size_t *max_out) {
	libpq_pool *p = (libpq_pool *)impl;
	if (!p) return;
	pthread_mutex_lock(&p->mu);
	size_t idle = 0;
	for (size_t i = 0; i < p->max_conns; i++) {
		if (!p->busy[i] && p->conns[i]) idle++;
	}
	if (active_out) *active_out = p->active;
	if (idle_out) *idle_out = idle;
	if (max_out) *max_out = p->max_conns;
	pthread_mutex_unlock(&p->mu);
}

static void libpq_destroy(void *impl) {
	libpq_pool *p = (libpq_pool *)impl;
	if (!p) return;
	for (size_t i = 0; i < p->max_conns; i++) {
		if (p->conns[i]) PQfinish(p->conns[i]);
	}
	free(p->conns);
	free(p->busy);
	pthread_mutex_destroy(&p->mu);
	free(p);
}

static const fg_pg_pool_ops LIBPQ_OPS = {
	.exec_params = libpq_exec_params,
	.stats = libpq_stats,
	.destroy = libpq_destroy,
};

fg_pg_pool *fg_pg_pool_new_libpq(const char *conninfo, size_t max_conns, int connect_timeout_s) {
	if (!conninfo || !*conninfo) return NULL;
	if (max_conns == 0) max_conns = 8;
	if (max_conns > 64) max_conns = 64;
	(void)connect_timeout_s;

	libpq_pool *p = calloc(1, sizeof(*p));
	if (!p) return NULL;
	if (pthread_mutex_init(&p->mu, NULL) != 0) {
		free(p);
		return NULL;
	}
	snprintf(p->conninfo, sizeof(p->conninfo), "%s", conninfo);
	p->max_conns = max_conns;
	p->conns = calloc(max_conns, sizeof(*p->conns));
	p->busy = calloc(max_conns, sizeof(*p->busy));
	if (!p->conns || !p->busy) {
		free(p->conns);
		free(p->busy);
		pthread_mutex_destroy(&p->mu);
		free(p);
		return NULL;
	}
	fg_pg_pool *wrap = fg_pg_pool_wrap(p, &LIBPQ_OPS, 1);
	if (!wrap) {
		libpq_destroy(p);
		return NULL;
	}
	return wrap;
}

#else

fg_pg_pool *fg_pg_pool_new_libpq(const char *conninfo, size_t max_conns, int connect_timeout_s) {
	(void)conninfo;
	(void)max_conns;
	(void)connect_timeout_s;
	return NULL;
}

#endif
