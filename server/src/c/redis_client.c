/*
 * src/c/redis_client.c - Standalone TCP RESP2 client for fg-standalone + non-owning wrapper
 * for holyWisp's borrowed hw_app_redis.
 */
#include "flyinggorilla/fg.h"

#include <arpa/inet.h>
#include <errno.h>
#include <netdb.h>
#include <pthread.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/socket.h>
#include <sys/time.h>
#include <unistd.h>

fg_redis_client *fg_redis_client_wrap(void *impl, const fg_redis_ops *ops, int owns_impl) {
	if (!ops) return NULL;
	fg_redis_client *rc = calloc(1, sizeof(*rc));
	if (!rc) return NULL;
	rc->impl = impl;
	rc->ops = ops;
	rc->owns_impl = owns_impl ? 1 : 0;
	return rc;
}

void fg_redis_client_free(fg_redis_client *rc) {
	if (!rc) return;
	if (rc->owns_impl && rc->ops && rc->ops->destroy) {
		rc->ops->destroy(rc->impl);
	}
	free(rc);
}

typedef struct tcp_redis {
	pthread_mutex_t mu;
	char host[128];
	uint16_t port;
	char password[128];
	int db;
	int timeout_ms;
	int fd;
} tcp_redis;

static void tcp_close(tcp_redis *r) {
	if (r->fd >= 0) {
		close(r->fd);
		r->fd = -1;
	}
}

static int tcp_write_all(int fd, const void *buf, size_t len) {
	const uint8_t *p = (const uint8_t *)buf;
	while (len > 0) {
		ssize_t w = send(fd, p, len, MSG_NOSIGNAL);
		if (w < 0) {
			if (errno == EINTR) continue;
			return -1;
		}
		p += (size_t)w;
		len -= (size_t)w;
	}
	return 0;
}

static int tcp_read_line(int fd, char *out, size_t cap) {
	size_t n = 0;
	while (n + 1 < cap) {
		char c = 0;
		ssize_t r = recv(fd, &c, 1, 0);
		if (r <= 0) {
			if (r < 0 && errno == EINTR) continue;
			return -1;
		}
		out[n++] = c;
		if (n >= 2 && out[n - 2] == '\r' && out[n - 1] == '\n') {
			out[n - 2] = '\0';
			return (int)(n - 2);
		}
	}
	return -1;
}

static int tcp_read_exact(int fd, void *buf, size_t len) {
	uint8_t *p = (uint8_t *)buf;
	while (len > 0) {
		ssize_t r = recv(fd, p, len, 0);
		if (r <= 0) {
			if (r < 0 && errno == EINTR) continue;
			return -1;
		}
		p += (size_t)r;
		len -= (size_t)r;
	}
	return 0;
}

static int tcp_send_cmd(int fd, int argc, const char *const *argv, const size_t *lens) {
	char hdr[64];
	int n = snprintf(hdr, sizeof(hdr), "*%d\r\n", argc);
	if (n <= 0 || tcp_write_all(fd, hdr, (size_t)n) != 0) return -1;
	for (int i = 0; i < argc; i++) {
		size_t l = lens ? lens[i] : strlen(argv[i]);
		n = snprintf(hdr, sizeof(hdr), "$%zu\r\n", l);
		if (n <= 0 || tcp_write_all(fd, hdr, (size_t)n) != 0) return -1;
		if (l > 0 && tcp_write_all(fd, argv[i], l) != 0) return -1;
		if (tcp_write_all(fd, "\r\n", 2) != 0) return -1;
	}
	return 0;
}

static int tcp_connect_locked(tcp_redis *r) {
	if (r->fd >= 0) return 0;
	struct addrinfo hints;
	memset(&hints, 0, sizeof(hints));
	hints.ai_socktype = SOCK_STREAM;
	char port_str[16];
	snprintf(port_str, sizeof(port_str), "%u", (unsigned)r->port);
	struct addrinfo *res = NULL;
	if (getaddrinfo(r->host, port_str, &hints, &res) != 0 || !res) return -1;
	int fd = -1;
	for (struct addrinfo *it = res; it; it = it->ai_next) {
		fd = socket(it->ai_family, it->ai_socktype, it->ai_protocol);
		if (fd < 0) continue;
		struct timeval tv;
		tv.tv_sec = r->timeout_ms / 1000;
		tv.tv_usec = (r->timeout_ms % 1000) * 1000;
		setsockopt(fd, SOL_SOCKET, SO_RCVTIMEO, &tv, sizeof(tv));
		setsockopt(fd, SOL_SOCKET, SO_SNDTIMEO, &tv, sizeof(tv));
		if (connect(fd, it->ai_addr, it->ai_addrlen) == 0) break;
		close(fd);
		fd = -1;
	}
	freeaddrinfo(res);
	if (fd < 0) return -1;
	r->fd = fd;

	char line[256];
	if (r->password[0]) {
		const char *argv[2] = { "AUTH", r->password };
		if (tcp_send_cmd(fd, 2, argv, NULL) != 0 || tcp_read_line(fd, line, sizeof(line)) < 0 || line[0] != '+') {
			tcp_close(r);
			return -1;
		}
	}
	if (r->db > 0) {
		char db_str[16];
		snprintf(db_str, sizeof(db_str), "%d", r->db);
		const char *argv[2] = { "SELECT", db_str };
		if (tcp_send_cmd(fd, 2, argv, NULL) != 0 || tcp_read_line(fd, line, sizeof(line)) < 0 || line[0] != '+') {
			tcp_close(r);
			return -1;
		}
	}
	return 0;
}

static int tcp_get(void *impl, const char *key, char **val_out, size_t *len_out) {
	tcp_redis *r = (tcp_redis *)impl;
	if (!r || !key || !val_out) return -1;
	*val_out = NULL;
	if (len_out) *len_out = 0;
	pthread_mutex_lock(&r->mu);
	if (tcp_connect_locked(r) != 0) {
		pthread_mutex_unlock(&r->mu);
		return -1;
	}
	const char *argv[2] = { "GET", key };
	char line[256];
	if (tcp_send_cmd(r->fd, 2, argv, NULL) != 0 || tcp_read_line(r->fd, line, sizeof(line)) < 0) {
		tcp_close(r);
		pthread_mutex_unlock(&r->mu);
		return -1;
	}
	if (line[0] != '$') {
		tcp_close(r);
		pthread_mutex_unlock(&r->mu);
		return -1;
	}
	char *endp = NULL;
	errno = 0;
	long blen = strtol(line + 1, &endp, 10);
	if (errno != 0 || !endp || *endp != '\0' || blen > (16L * 1024L * 1024L)) {
		tcp_close(r);
		pthread_mutex_unlock(&r->mu);
		return -1;
	}
	if (blen < 0) {
		pthread_mutex_unlock(&r->mu);
		return 0;
	}
	char *buf = malloc((size_t)blen + 1);
	if (!buf) {
		tcp_close(r);
		pthread_mutex_unlock(&r->mu);
		return -1;
	}
	char crlf[2];
	if ((blen > 0 && tcp_read_exact(r->fd, buf, (size_t)blen) != 0) || tcp_read_exact(r->fd, crlf, 2) != 0) {
		free(buf);
		tcp_close(r);
		pthread_mutex_unlock(&r->mu);
		return -1;
	}
	buf[blen] = '\0';
	*val_out = buf;
	if (len_out) *len_out = (size_t)blen;
	pthread_mutex_unlock(&r->mu);
	return 1;
}

static int tcp_set(void *impl, const char *key, const void *val, size_t len, uint64_t ttl_ms) {
	tcp_redis *r = (tcp_redis *)impl;
	if (!r || !key || (!val && len > 0)) return -1;
	pthread_mutex_lock(&r->mu);
	if (tcp_connect_locked(r) != 0) {
		pthread_mutex_unlock(&r->mu);
		return -1;
	}
	char ttl_str[32];
	const char *argv[5] = { "SET", key, (const char *)val, "PX", ttl_str };
	size_t lens[5] = { 3, strlen(key), len, 2, 0 };
	int argc = 3;
	if (ttl_ms > 0) {
		snprintf(ttl_str, sizeof(ttl_str), "%llu", (unsigned long long)ttl_ms);
		lens[4] = strlen(ttl_str);
		argc = 5;
	}
	char line[256];
	if (tcp_send_cmd(r->fd, argc, argv, lens) != 0 || tcp_read_line(r->fd, line, sizeof(line)) < 0 || line[0] != '+') {
		tcp_close(r);
		pthread_mutex_unlock(&r->mu);
		return -1;
	}
	pthread_mutex_unlock(&r->mu);
	return 0;
}

static int tcp_del(void *impl, const char *key) {
	tcp_redis *r = (tcp_redis *)impl;
	if (!r || !key) return -1;
	pthread_mutex_lock(&r->mu);
	if (tcp_connect_locked(r) != 0) {
		pthread_mutex_unlock(&r->mu);
		return -1;
	}
	const char *argv[2] = { "DEL", key };
	char line[256];
	if (tcp_send_cmd(r->fd, 2, argv, NULL) != 0 || tcp_read_line(r->fd, line, sizeof(line)) < 0 || line[0] != ':') {
		tcp_close(r);
		pthread_mutex_unlock(&r->mu);
		return -1;
	}
	int deleted = (int)strtol(line + 1, NULL, 10);
	pthread_mutex_unlock(&r->mu);
	return deleted;
}

static void tcp_destroy(void *impl) {
	tcp_redis *r = (tcp_redis *)impl;
	if (!r) return;
	tcp_close(r);
	pthread_mutex_destroy(&r->mu);
	free(r);
}

static const fg_redis_ops TCP_REDIS_OPS = {
	.hmget = NULL,
	.get = tcp_get,
	.set = tcp_set,
	.del = tcp_del,
	.publish = NULL,
	.subscribe = NULL,
	.unsubscribe = NULL,
	.destroy = tcp_destroy,
};

fg_redis_client *fg_redis_client_new_tcp(const char *host, uint16_t port, const char *password,
                                         int db, int timeout_ms) {
	tcp_redis *r = calloc(1, sizeof(*r));
	if (!r) return NULL;
	if (pthread_mutex_init(&r->mu, NULL) != 0) {
		free(r);
		return NULL;
	}
	snprintf(r->host, sizeof(r->host), "%s", (host && *host) ? host : "127.0.0.1");
	r->port = port ? port : 6379;
	if (password && *password) snprintf(r->password, sizeof(r->password), "%s", password);
	r->db = db >= 0 ? db : 0;
	r->timeout_ms = timeout_ms > 0 ? timeout_ms : 500;
	r->fd = -1;
	fg_redis_client *rc = fg_redis_client_wrap(r, &TCP_REDIS_OPS, 1);
	if (!rc) {
		tcp_destroy(r);
		return NULL;
	}
	return rc;
}
