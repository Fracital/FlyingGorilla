/*
 * src/c/loot.c - Fail-closed loot table loader and weighted draw (mirrors server/internal/loot).
 */
#include "internal.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

int fg_loot_valid_id(const char *s) {
	if (!s || !*s) return 0;
	size_t n = 0;
	for (const char *p = s; *p; p++, n++) {
		char c = *p;
		if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
		      (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.')) {
			return 0;
		}
	}
	return n > 0 && n <= 128;
}

static int is_allowed(const fg_loot_config *cfg, const char *id) {
	for (size_t i = 0; i < cfg->allowed_count; i++) {
		if (strcmp(cfg->allowed_ids[i], id) == 0) return 1;
	}
	return 0;
}

static int next_arr_item(const char *arr, size_t len, size_t *pos, const char **out, size_t *out_len) {
	while (*pos < len && (arr[*pos] == ' ' || arr[*pos] == '\t' || arr[*pos] == '\r' || arr[*pos] == '\n' ||
	                      arr[*pos] == ',' || arr[*pos] == '[')) {
		(*pos)++;
	}
	if (*pos >= len || arr[*pos] == ']') return 0;
	size_t start = *pos;
	if (arr[*pos] == '"') {
		(*pos)++;
		while (*pos < len && arr[*pos] != '"') {
			if (arr[*pos] == '\\') {
				if (*pos + 1 >= len) return 0;
				(*pos) += 2;
				continue;
			}
			(*pos)++;
		}
		if (*pos >= len) return 0;
		(*pos)++;
	} else if (arr[*pos] == '{') {
		int depth = 0;
		bool in_str = false;
		while (*pos < len) {
			char c = arr[*pos];
			if (in_str) {
				if (c == '\\') {
					if (*pos + 1 >= len) return 0;
					(*pos) += 2;
					continue;
				}
				if (c == '"') in_str = false;
			} else {
				if (c == '"') in_str = true;
				else if (c == '{') depth++;
				else if (c == '}') {
					depth--;
					(*pos)++;
					if (depth == 0) break;
					continue;
				}
			}
			(*pos)++;
		}
		if (depth != 0 || in_str) return 0;
	} else {
		return 0;
	}
	*out = arr + start;
	*out_len = *pos - start;
	return 1;
}

int fg_loot_load_json(const char *json, size_t len, fg_loot_config *out) {
	if (!json || len == 0 || len > (1u << 20) || !out) return -1;
	memset(out, 0, sizeof(*out));
	if (fg_json_get_string(json, len, "source", out->source, sizeof(out->source)) != 0 || !out->source[0]) return -1;
	if (fg_json_get_string(json, len, "revision", out->revision, sizeof(out->revision)) != 0 ||
	    !fg_loot_valid_id(out->revision)) {
		return -1;
	}

	const char *arr = NULL;
	size_t arr_len = 0;
	if (fg_json_get_raw(json, len, "allowed_item_ids", &arr, &arr_len) != 0) return -1;
	size_t pos = 0;
	const char *el = NULL;
	size_t elen = 0;
	while (next_arr_item(arr, arr_len, &pos, &el, &elen)) {
		if (elen < 2 || el[0] != '"' || el[elen - 1] != '"' || out->allowed_count >= FG_LOOT_MAX_ALLOWED) return -1;
		size_t slen = elen - 2;
		if (slen >= sizeof(out->allowed_ids[0])) return -1;
		char id[64];
		memcpy(id, el + 1, slen);
		id[slen] = '\0';
		if (!fg_loot_valid_id(id) || is_allowed(out, id)) return -1;
		snprintf(out->allowed_ids[out->allowed_count++], sizeof(out->allowed_ids[0]), "%s", id);
	}
	if (out->allowed_count == 0) return -1;

	if (fg_json_get_raw(json, len, "tables", &arr, &arr_len) != 0) return -1;
	pos = 0;
	while (next_arr_item(arr, arr_len, &pos, &el, &elen)) {
		if (out->table_count >= FG_LOOT_MAX_TABLES) return -1;
		fg_loot_table *t = &out->tables[out->table_count];
		if (fg_json_get_string(el, elen, "container_id", t->container_id, sizeof(t->container_id)) != 0) return -1;
		if (!is_allowed(out, t->container_id)) return -1;
		if (fg_loot_find_table(out, t->container_id) != NULL) return -1;
		t->key_id[0] = '\0';
		fg_json_get_string(el, elen, "key_id", t->key_id, sizeof(t->key_id));
		if (t->key_id[0] && (!is_allowed(out, t->key_id) || strcmp(t->key_id, t->container_id) == 0)) return -1;

		const char *rarr = NULL;
		size_t rlen = 0;
		if (fg_json_get_raw(el, elen, "rewards", &rarr, &rlen) != 0) return -1;
		size_t rpos = 0;
		const char *rel = NULL;
		size_t relen = 0;
		while (next_arr_item(rarr, rlen, &rpos, &rel, &relen)) {
			if (t->reward_count >= FG_LOOT_MAX_REWARDS) return -1;
			fg_loot_reward *rw = &t->rewards[t->reward_count];
			if (fg_json_get_string(rel, relen, "item_id", rw->item_id, sizeof(rw->item_id)) != 0) return -1;
			int64_t qty = 0, w = 0;
			if (fg_json_get_int64(rel, relen, "quantity", &qty) != 0) return -1;
			if (fg_json_get_int64(rel, relen, "weight", &w) != 0) return -1;
			if ((strcmp(rw->item_id, "gold_x2") != 0 && strcmp(rw->item_id, "diamond_x2") != 0) ||
			    !is_allowed(out, rw->item_id) ||
			    strcmp(rw->item_id, t->container_id) == 0 ||
			    (t->key_id[0] && strcmp(rw->item_id, t->key_id) == 0) ||
			    qty < 1 || qty > 2147483647 || w < 1 || w > 1000000000) {
				return -1;
			}
			for (size_t k = 0; k < t->reward_count; k++) {
				if (strcmp(t->rewards[k].item_id, rw->item_id) == 0) return -1;
			}
			rw->quantity = (int)qty;
			rw->weight = w;
			t->total_weight += w;
			t->reward_count++;
		}
		if (t->reward_count == 0) return -1;
		out->table_count++;
	}
	if (out->table_count == 0) return -1;
	out->loaded = true;
	return 0;
}

int fg_loot_load_file(const char *path, fg_loot_config *out) {
	if (!path || !*path || !out) return -1;
	FILE *f = fopen(path, "rb");
	if (!f) return -1;
	if (fseek(f, 0, SEEK_END) != 0) {
		fclose(f);
		return -1;
	}
	long sz = ftell(f);
	if (sz <= 0 || sz > (1 << 20)) {
		fclose(f);
		return -1;
	}
	rewind(f);
	char *buf = malloc((size_t)sz + 1);
	if (!buf) {
		fclose(f);
		return -1;
	}
	size_t nread = fread(buf, 1, (size_t)sz, f);
	fclose(f);
	buf[nread] = '\0';
	int rc = fg_loot_load_json(buf, nread, out);
	free(buf);
	return rc;
}

const fg_loot_table *fg_loot_find_table(const fg_loot_config *cfg, const char *container_id) {
	if (!cfg || !container_id) return NULL;
	for (size_t i = 0; i < cfg->table_count; i++) {
		if (strcmp(cfg->tables[i].container_id, container_id) == 0) return &cfg->tables[i];
	}
	return NULL;
}

const fg_loot_reward *fg_loot_draw(const fg_loot_table *table, uint64_t rand_u64) {
	if (!table || table->reward_count == 0 || table->total_weight <= 0) return NULL;
	int64_t pick = (int64_t)(rand_u64 % (uint64_t)table->total_weight);
	int64_t acc = 0;
	for (size_t i = 0; i < table->reward_count; i++) {
		acc += table->rewards[i].weight;
		if (pick < acc) return &table->rewards[i];
	}
	return &table->rewards[table->reward_count - 1];
}
