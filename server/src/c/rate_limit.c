/*
 * src/c/rate_limit.c - Sharded O(1) open-addressed hash table rate limiter and
 * lock-free fast-path IP ban table driven by holyWisp's verified req->client_ip.
 */
#include "internal.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static uint64_t fnv1a_64(const char *s) {
	uint64_t h = UINT64_C(14695981039346656037);
	for (const unsigned char *p = (const unsigned char *)s; *p; p++) {
		h ^= (uint64_t)*p;
		h *= UINT64_C(1099511628211);
	}
	return h;
}

static size_t next_pow2(size_t n) {
	size_t p = 16;
	while (p < n && p < (1u << 20)) p <<= 1;
	return p;
}

static void parse_banned_ips_locked(fg_rate_limiter *rl, const char *csv) {
	size_t cnt = 0;
	if (csv && *csv) {
		const char *p = csv;
		while (*p && cnt < FG_MAX_BANNED_IPS) {
			while (*p == ' ' || *p == '\t' || *p == ',') p++;
			if (!*p) break;
			const char *end = p;
			while (*end && *end != ',' && *end != ' ' && *end != '\t') end++;
			size_t n = (size_t)(end - p);
			if (n > 0 && n < sizeof(rl->banned_ips[0])) {
				memcpy(rl->banned_ips[cnt], p, n);
				rl->banned_ips[cnt][n] = '\0';
				cnt++;
			}
			p = end;
		}
	}
	atomic_store_explicit(&rl->banned_count, cnt, memory_order_release);
}

int fg_rate_limiter_init(fg_rate_limiter *rl, int rate_per_minute, int capacity) {
	memset(rl, 0, sizeof(*rl));
	if (pthread_rwlock_init(&rl->ban_lock, NULL) != 0) return -1;
	if (rate_per_minute < 1) rate_per_minute = 120;
	if (capacity < 64) capacity = 4096;
	atomic_store_explicit(&rl->rate_per_minute, rate_per_minute, memory_order_relaxed);
	atomic_store_explicit(&rl->banned_count, 0, memory_order_relaxed);

	size_t per_shard = next_pow2(((size_t)capacity + FG_RL_SHARDS - 1) / FG_RL_SHARDS * 2);
	for (size_t s = 0; s < FG_RL_SHARDS; s++) {
		if (pthread_mutex_init(&rl->shards[s].mu, NULL) != 0) {
			for (size_t j = 0; j < s; j++) {
				free(rl->shards[j].table);
				pthread_mutex_destroy(&rl->shards[j].mu);
			}
			pthread_rwlock_destroy(&rl->ban_lock);
			return -1;
		}
		rl->shards[s].table = calloc(per_shard, sizeof(*rl->shards[s].table));
		if (!rl->shards[s].table) {
			pthread_mutex_destroy(&rl->shards[s].mu);
			for (size_t j = 0; j < s; j++) {
				free(rl->shards[j].table);
				pthread_mutex_destroy(&rl->shards[j].mu);
			}
			pthread_rwlock_destroy(&rl->ban_lock);
			return -1;
		}
		rl->shards[s].cap = per_shard;
	}
	return 0;
}

void fg_rate_limiter_free(fg_rate_limiter *rl) {
	if (!rl) return;
	for (size_t s = 0; s < FG_RL_SHARDS; s++) {
		free(rl->shards[s].table);
		rl->shards[s].table = NULL;
		pthread_mutex_destroy(&rl->shards[s].mu);
	}
	pthread_rwlock_destroy(&rl->ban_lock);
}

void fg_rate_limiter_reconfigure(fg_rate_limiter *rl, int rate_per_minute, int capacity, const char *banned_csv) {
	if (!rl) return;
	if (rate_per_minute >= 1) {
		atomic_store_explicit(&rl->rate_per_minute, rate_per_minute, memory_order_relaxed);
	}
	(void)capacity;
	pthread_rwlock_wrlock(&rl->ban_lock);
	parse_banned_ips_locked(rl, banned_csv);
	pthread_rwlock_unlock(&rl->ban_lock);
}

int fg_rate_limiter_is_banned(fg_rate_limiter *rl, const char *ip) {
	if (!rl || !ip || !*ip) return 0;
	if (atomic_load_explicit(&rl->banned_count, memory_order_acquire) == 0) return 0;
	pthread_rwlock_rdlock(&rl->ban_lock);
	size_t cnt = atomic_load_explicit(&rl->banned_count, memory_order_relaxed);
	int banned = 0;
	for (size_t i = 0; i < cnt; i++) {
		if (strcmp(rl->banned_ips[i], ip) == 0) {
			banned = 1;
			break;
		}
	}
	pthread_rwlock_unlock(&rl->ban_lock);
	return banned;
}

int fg_rate_limiter_allow(fg_rate_limiter *rl, const char *ip, uint64_t now_ms) {
	if (!rl) return 1;
	// Normalize/truncate key to <= 63 bytes before hashing so lookup and insert always agree.
	char kbuf[64];
	snprintf(kbuf, sizeof(kbuf), "%s", (ip && *ip) ? ip : "unknown");
	uint64_t h = fnv1a_64(kbuf);
	fg_rate_shard *sh = &rl->shards[h & (FG_RL_SHARDS - 1)];
	int limit = atomic_load_explicit(&rl->rate_per_minute, memory_order_relaxed);

	pthread_mutex_lock(&sh->mu);
	if (!sh->table || sh->cap == 0) {
		pthread_mutex_unlock(&sh->mu);
		return 1;
	}
	if (sh->used > 0 && now_ms >= sh->last_sweep_ms && (now_ms - sh->last_sweep_ms) >= 60000u) {
		for (size_t i = 0; i < sh->cap; i++) {
			if (sh->table[i].state == 1 && now_ms >= sh->table[i].start_ms &&
			    (now_ms - sh->table[i].start_ms) >= 60000u) {
				sh->table[i].state = 2;
				if (sh->used > 0) sh->used--;
			}
		}
		sh->last_sweep_ms = now_ms;
	}

	size_t mask = sh->cap - 1;
	size_t idx = (size_t)(h >> 4) & mask;
	size_t first_free = sh->cap;
	for (size_t probe = 0; probe < sh->cap; probe++) {
		size_t pos = (idx + probe) & mask;
		fg_rate_window *w = &sh->table[pos];
		if (w->state == 0) {
			if (first_free == sh->cap) first_free = pos;
			break;
		}
		if (w->state == 2) {
			if (first_free == sh->cap) first_free = pos;
			continue;
		}
		if (strcmp(w->ip, kbuf) == 0) {
			if (now_ms >= w->start_ms && (now_ms - w->start_ms) >= 60000u) {
				w->start_ms = now_ms;
				w->count = 0;
			}
			if (w->count >= limit) {
				pthread_mutex_unlock(&sh->mu);
				return 0;
			}
			w->count++;
			pthread_mutex_unlock(&sh->mu);
			return 1;
		}
	}

	if (first_free == sh->cap || sh->used * 4 >= sh->cap * 3) {
		// Evict expired slots on demand before rejecting.
		for (size_t i = 0; i < sh->cap; i++) {
			if (sh->table[i].state == 1 && now_ms >= sh->table[i].start_ms &&
			    (now_ms - sh->table[i].start_ms) >= 60000u) {
				sh->table[i].state = 2;
				if (sh->used > 0) sh->used--;
				if (first_free == sh->cap) first_free = i;
			}
		}
	}
	if (first_free == sh->cap) {
		pthread_mutex_unlock(&sh->mu);
		return 0;
	}
	fg_rate_window *w = &sh->table[first_free];
	snprintf(w->ip, sizeof(w->ip), "%s", kbuf);
	w->start_ms = now_ms;
	w->count = 1;
	w->state = 1;
	sh->used++;
	pthread_mutex_unlock(&sh->mu);
	return 1;
}
