/*
 * src/c/sim.c - Authoritative Flying Gorilla gameplay simulation (mirrors server/internal/sim).
 */
#include "internal.h"

#include <float.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#ifndef M_PI
#define M_PI 3.14159265358979323846
#endif

static inline float clampf(float v, float lo, float hi) {
	if (v < lo) return lo;
	if (v > hi) return hi;
	return v;
}

static inline int clampi(int v, int lo, int hi) {
	if (v < lo) return lo;
	if (v > hi) return hi;
	return v;
}

static inline float clamp01f(float v) { return clampf(v, 0.0f, 1.0f); }
static inline float minf(float a, float b) { return a < b ? a : b; }
static inline float maxf(float a, float b) { return a > b ? a : b; }
static inline float absf(float v) { return v < 0.0f ? -v : v; }

static int floor_to_int(float v) {
	int t = (int)v;
	if ((float)t > v) t--;
	return t;
}

static float lerpf(float a, float b, float t) {
	return a + (b - a) * clamp01f(t);
}

// ---- Config hash (matches sim.Config.Hash: "fg-api/sim-config/v2") ---------------------------

static int buf_append(uint8_t **buf, size_t *len, size_t *cap, const void *data, size_t n) {
	if (n == 0) return 0;
	if (*len + n > *cap) {
		size_t ncap = (*cap == 0) ? 4096 : (*cap * 2);
		while (ncap < *len + n) ncap *= 2;
		uint8_t *nb = realloc(*buf, ncap);
		if (!nb) return -1;
		*buf = nb;
		*cap = ncap;
	}
	memcpy(*buf + *len, data, n);
	*len += n;
	return 0;
}

static int buf_append_f32(uint8_t **buf, size_t *len, size_t *cap, float v) {
	uint32_t bits = 0;
	memcpy(&bits, &v, sizeof(bits));
	uint8_t be[4] = {
		(uint8_t)(bits >> 24), (uint8_t)(bits >> 16), (uint8_t)(bits >> 8), (uint8_t)bits
	};
	return buf_append(buf, len, cap, be, 4);
}

static int buf_append_i64(uint8_t **buf, size_t *len, size_t *cap, int64_t v) {
	uint64_t u = (uint64_t)v;
	uint8_t be[8] = {
		(uint8_t)(u >> 56), (uint8_t)(u >> 48), (uint8_t)(u >> 40), (uint8_t)(u >> 32),
		(uint8_t)(u >> 24), (uint8_t)(u >> 16), (uint8_t)(u >> 8), (uint8_t)u
	};
	return buf_append(buf, len, cap, be, 8);
}

static const char *motion_kind_str(enum fg_motion_kind k) {
	switch (k) {
	case FG_MOTION_HAMMER: return "hammer";
	case FG_MOTION_NOBIRU: return "nobiru";
	case FG_MOTION_MOVEBLOCK: return "moveblock";
	default: return "";
	}
}

static const char *collider_kind_str(enum fg_collider_kind k) {
	switch (k) {
	case FG_COLLIDER_SPHERE: return "sphere";
	case FG_COLLIDER_CAPSULE: return "capsule";
	default: return "box";
	}
}

static void precompute_hull_bounds(fg_sim_config *cfg) {
	if (cfg->player_box_count > 0) {
		float mn = cfg->player_boxes[0].min_z;
		float mx = cfg->player_boxes[0].max_z;
		for (size_t i = 1; i < cfg->player_box_count; i++) {
			mn = minf(mn, cfg->player_boxes[i].min_z);
			mx = maxf(mx, cfg->player_boxes[i].max_z);
		}
		cfg->hull_min_z = mn;
		cfg->hull_max_z = mx;
	} else {
		cfg->hull_min_z = cfg->player_min_z;
		cfg->hull_max_z = cfg->player_max_z;
	}
}

void fg_sim_config_hash(const fg_sim_config *cfg, uint8_t out[32]) {
	uint8_t *buf = NULL;
	size_t len = 0, cap = 0;
	static const char PREFIX[] = "fg-api/sim-config/v2";
	int err = 0;
	err |= buf_append(&buf, &len, &cap, PREFIX, sizeof(PREFIX) - 1);
	err |= buf_append_i64(&buf, &len, &cap, cfg->tick_rate);
	err |= buf_append_f32(&buf, &len, &cap, cfg->obstacle_interval);
	err |= buf_append_f32(&buf, &len, &cap, cfg->start_delay_chunk_distance);
	err |= buf_append_f32(&buf, &len, &cap, cfg->camera_start_z);
	err |= buf_append_f32(&buf, &len, &cap, cfg->start_player_z);
	err |= buf_append_f32(&buf, &len, &cap, cfg->player_half_width);
	err |= buf_append_f32(&buf, &len, &cap, cfg->player_min_y);
	err |= buf_append_f32(&buf, &len, &cap, cfg->player_max_y);
	err |= buf_append_f32(&buf, &len, &cap, cfg->player_min_z);
	err |= buf_append_f32(&buf, &len, &cap, cfg->player_max_z);
	err |= buf_append_i64(&buf, &len, &cap, (int64_t)cfg->player_box_count);
	for (size_t i = 0; i < cfg->player_box_count; i++) {
		const fg_sim_player_box *b = &cfg->player_boxes[i];
		err |= buf_append_f32(&buf, &len, &cap, b->min_x);
		err |= buf_append_f32(&buf, &len, &cap, b->max_x);
		err |= buf_append_f32(&buf, &len, &cap, b->min_y);
		err |= buf_append_f32(&buf, &len, &cap, b->max_y);
		err |= buf_append_f32(&buf, &len, &cap, b->min_z);
		err |= buf_append_f32(&buf, &len, &cap, b->max_z);
	}
	err |= buf_append_i64(&buf, &len, &cap, (int64_t)cfg->player_collider_count);
	for (size_t i = 0; i < cfg->player_collider_count; i++) {
		const fg_sim_player_collider *c = &cfg->player_colliders[i];
		const char *ks = collider_kind_str(c->kind);
		err |= buf_append(&buf, &len, &cap, ks, strlen(ks));
		err |= buf_append_f32(&buf, &len, &cap, c->centre_x);
		err |= buf_append_f32(&buf, &len, &cap, c->centre_y);
		err |= buf_append_f32(&buf, &len, &cap, c->centre_z);
		err |= buf_append_f32(&buf, &len, &cap, c->radius);
		err |= buf_append_f32(&buf, &len, &cap, c->half_length);
		err |= buf_append_f32(&buf, &len, &cap, c->half_x);
		err |= buf_append_f32(&buf, &len, &cap, c->half_y);
		err |= buf_append_f32(&buf, &len, &cap, c->half_z);
		if (c->direction) err |= buf_append(&buf, &len, &cap, &c->direction, 1);
	}
	err |= buf_append_i64(&buf, &len, &cap, cfg->background_count);
	err |= buf_append_i64(&buf, &len, &cap, cfg->river_color_count);
	for (int i = 0; i < 6; i++) err |= buf_append_f32(&buf, &len, &cap, cfg->level_mode_speed[i]);
	for (size_t i = 0; i < cfg->seed_part_count; i++) {
		const fg_sim_part *p = &cfg->seed_parts[i];
		err |= buf_append(&buf, &len, &cap, p->id, strlen(p->id));
		err |= buf_append_i64(&buf, &len, &cap, p->animated ? 1 : 0);
		err |= buf_append_i64(&buf, &len, &cap, (int64_t)p->band_count);
		for (size_t j = 0; j < p->band_count; j++) {
			const fg_sim_band *b = &p->bands[j];
			err |= buf_append_f32(&buf, &len, &cap, b->z_offset);
			err |= buf_append_f32(&buf, &len, &cap, b->z_depth);
			err |= buf_append_f32(&buf, &len, &cap, b->min_x);
			err |= buf_append_f32(&buf, &len, &cap, b->max_x);
			err |= buf_append_f32(&buf, &len, &cap, b->min_y);
			err |= buf_append_f32(&buf, &len, &cap, b->max_y);
			const char *ms = motion_kind_str(b->motion.kind);
			err |= buf_append(&buf, &len, &cap, ms, strlen(ms));
			err |= buf_append_f32(&buf, &len, &cap, b->motion.pivot_x);
			err |= buf_append_f32(&buf, &len, &cap, b->motion.pivot_y);
			err |= buf_append_f32(&buf, &len, &cap, b->motion.direction);
			err |= buf_append_f32(&buf, &len, &cap, b->motion.move_dx);
			err |= buf_append_f32(&buf, &len, &cap, b->motion.move_dy);
		}
	}
	if (err == 0 && buf) {
		fg_sha256(buf, len, out);
	} else {
		memset(out, 0, 32);
	}
	free(buf);
}

int fg_sim_config_validate(const fg_sim_config *cfg) {
	if (!cfg) return -1;
	if (!isfinite(cfg->obstacle_interval) || !isfinite(cfg->start_delay_chunk_distance) ||
	    !isfinite(cfg->camera_start_z) || !isfinite(cfg->start_player_z) ||
	    !isfinite(cfg->player_half_width) || !isfinite(cfg->player_min_y) ||
	    !isfinite(cfg->player_max_y) || !isfinite(cfg->player_min_z) || !isfinite(cfg->player_max_z)) {
		return -1;
	}
	if (cfg->tick_rate <= 0 || cfg->obstacle_interval <= 0.0f || cfg->player_half_width < 0.0f) return -1;
	if (cfg->player_max_y < cfg->player_min_y || cfg->player_max_z < cfg->player_min_z) return -1;
	for (int i = 0; i < 6; i++) {
		if (!isfinite(cfg->level_mode_speed[i]) || cfg->level_mode_speed[i] < 0.0f) return -1;
	}
	for (size_t i = 0; i < cfg->player_box_count; i++) {
		const fg_sim_player_box *b = &cfg->player_boxes[i];
		if (!isfinite(b->min_x) || !isfinite(b->max_x) || !isfinite(b->min_y) ||
		    !isfinite(b->max_y) || !isfinite(b->min_z) || !isfinite(b->max_z)) {
			return -1;
		}
		if (b->max_x < b->min_x || b->max_y < b->min_y || b->max_z < b->min_z) return -1;
	}
	for (size_t i = 0; i < cfg->player_collider_count; i++) {
		const fg_sim_player_collider *c = &cfg->player_colliders[i];
		if (!isfinite(c->centre_x) || !isfinite(c->centre_y) || !isfinite(c->centre_z)) return -1;
		if (c->kind == FG_COLLIDER_BOX) {
			if (!isfinite(c->half_x) || !isfinite(c->half_y) || !isfinite(c->half_z) ||
			    c->half_x < 0.0f || c->half_y < 0.0f || c->half_z < 0.0f) {
				return -1;
			}
		} else if (c->kind == FG_COLLIDER_SPHERE) {
			if (!isfinite(c->radius) || c->radius <= 0.0f) return -1;
		} else if (c->kind == FG_COLLIDER_CAPSULE) {
			if (!isfinite(c->radius) || !isfinite(c->half_length) || c->radius <= 0.0f || c->half_length < 0.0f) {
				return -1;
			}
			if (c->direction != 'x' && c->direction != 'y' && c->direction != 'z') return -1;
		} else {
			return -1;
		}
	}
	if (cfg->background_count < 1 || cfg->river_color_count < 1 || cfg->seed_part_count < 1) return -1;
	for (size_t i = 0; i < cfg->seed_part_count; i++) {
		for (size_t j = 0; j < cfg->seed_parts[i].band_count; j++) {
			const fg_sim_band *b = &cfg->seed_parts[i].bands[j];
			if (!isfinite(b->z_offset) || !isfinite(b->z_depth) || !isfinite(b->min_x) ||
			    !isfinite(b->max_x) || !isfinite(b->min_y) || !isfinite(b->max_y)) {
				return -1;
			}
			if (b->z_depth <= 0.0f || b->max_x < b->min_x || b->max_y < b->min_y) return -1;
		}
	}
	return 0;
}

void fg_sim_config_default_minimal(fg_sim_config *out) {
	memset(out, 0, sizeof(*out));
	out->tick_rate = 60;
	out->obstacle_interval = 14.0f;
	out->start_delay_chunk_distance = 40.0f;
	out->camera_start_z = -2.94f;
	out->start_player_z = -5.94f;
	out->player_half_width = 0.32315f;
	out->player_min_y = 0.66798f;
	out->player_max_y = 1.11398f;
	out->player_min_z = 0.64445f;
	out->player_max_z = 1.04789f;
	out->background_count = 8;
	out->river_color_count = 9;
	out->level_mode_speed[0] = 25.0f;
	out->level_mode_speed[1] = 30.0f;
	out->level_mode_speed[2] = 25.0f;
	out->level_mode_speed[3] = 30.0f;
	out->level_mode_speed[4] = 40.0f;
	out->level_mode_speed[5] = 60.0f;
	out->seed_part_count = 1;
	snprintf(out->seed_parts[0].id, sizeof(out->seed_parts[0].id), "StageParts_Empty");
	out->seed_parts[0].animated = false;
	out->seed_parts[0].band_count = 0;
	precompute_hull_bounds(out);
	fg_sim_config_hash(out, out->hash);
	fg_hex_encode(out->hash, 32, out->hash_hex);
	out->valid = true;
}

// ---- Bounds-safe JSON array iteration helper -------------------------------------------------

static int next_array_elem(const char *arr, size_t len, size_t *pos, const char **elem_out, size_t *elem_len_out) {
	while (*pos < len && (arr[*pos] == ' ' || arr[*pos] == '\t' || arr[*pos] == '\r' || arr[*pos] == '\n' ||
	                      arr[*pos] == ',' || arr[*pos] == '[')) {
		(*pos)++;
	}
	if (*pos >= len || arr[*pos] == ']') return 0;
	size_t start = *pos;
	if (arr[*pos] == '{' || arr[*pos] == '[') {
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
				else if (c == '{' || c == '[') depth++;
				else if (c == '}' || c == ']') {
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
		while (*pos < len && arr[*pos] != ',' && arr[*pos] != ']' &&
		       arr[*pos] != ' ' && arr[*pos] != '\t' && arr[*pos] != '\r' && arr[*pos] != '\n') {
			(*pos)++;
		}
	}
	*elem_out = arr + start;
	*elem_len_out = *pos - start;
	return 1;
}

static float get_f32_opt(const char *obj, size_t len, const char *key, float def) {
	double d = 0.0;
	if (fg_json_get_double(obj, len, key, &d) == 0) return (float)d;
	return def;
}

int fg_sim_config_load_json(const char *json, size_t len, fg_sim_config *out) {
	if (!json || !out) return -1;
	memset(out, 0, sizeof(*out));
	int64_t iv = 0;
	if (fg_json_get_int64(json, len, "tick_rate", &iv) != 0) return -1;
	out->tick_rate = (int)iv;
	out->obstacle_interval = get_f32_opt(json, len, "obstacle_interval", 0.0f);
	out->start_delay_chunk_distance = get_f32_opt(json, len, "start_delay_chunk_distance", 0.0f);
	out->camera_start_z = get_f32_opt(json, len, "camera_start_z", 0.0f);
	out->start_player_z = get_f32_opt(json, len, "start_player_z", 0.0f);
	out->player_half_width = get_f32_opt(json, len, "player_half_width", 0.0f);
	out->player_min_y = get_f32_opt(json, len, "player_min_y", 0.0f);
	out->player_max_y = get_f32_opt(json, len, "player_max_y", 0.0f);
	out->player_min_z = get_f32_opt(json, len, "player_min_z", 0.0f);
	out->player_max_z = get_f32_opt(json, len, "player_max_z", 0.0f);
	if (fg_json_get_int64(json, len, "background_count", &iv) == 0) out->background_count = (int)iv;
	if (fg_json_get_int64(json, len, "river_color_count", &iv) == 0) out->river_color_count = (int)iv;

	const char *arr = NULL;
	size_t arr_len = 0;
	if (fg_json_get_raw(json, len, "level_mode_speed", &arr, &arr_len) == 0) {
		size_t pos = 0;
		const char *el = NULL;
		size_t elen = 0;
		int idx = 0;
		while (idx < 6 && next_array_elem(arr, arr_len, &pos, &el, &elen)) {
			char tmp[32];
			if (elen < sizeof(tmp)) {
				memcpy(tmp, el, elen);
				tmp[elen] = '\0';
				double dv = strtod(tmp, NULL);
				out->level_mode_speed[idx] = isfinite(dv) ? (float)dv : -1.0f;
			}
			idx++;
		}
	}

	if (fg_json_get_raw(json, len, "player_boxes", &arr, &arr_len) == 0) {
		size_t pos = 0;
		const char *el = NULL;
		size_t elen = 0;
		while (out->player_box_count < FG_SIM_MAX_BOXES && next_array_elem(arr, arr_len, &pos, &el, &elen)) {
			fg_sim_player_box *b = &out->player_boxes[out->player_box_count++];
			b->min_x = get_f32_opt(el, elen, "min_x", 0.0f);
			b->max_x = get_f32_opt(el, elen, "max_x", 0.0f);
			b->min_y = get_f32_opt(el, elen, "min_y", 0.0f);
			b->max_y = get_f32_opt(el, elen, "max_y", 0.0f);
			b->min_z = get_f32_opt(el, elen, "min_z", 0.0f);
			b->max_z = get_f32_opt(el, elen, "max_z", 0.0f);
		}
	}

	if (fg_json_get_raw(json, len, "player_colliders", &arr, &arr_len) == 0) {
		size_t pos = 0;
		const char *el = NULL;
		size_t elen = 0;
		while (out->player_collider_count < FG_SIM_MAX_COLLIDERS &&
		       next_array_elem(arr, arr_len, &pos, &el, &elen)) {
			fg_sim_player_collider *c = &out->player_colliders[out->player_collider_count++];
			char kbuf[32] = "";
			if (fg_json_get_string(el, elen, "kind", kbuf, sizeof(kbuf)) == 0) {
				if (strcmp(kbuf, "sphere") == 0) c->kind = FG_COLLIDER_SPHERE;
				else if (strcmp(kbuf, "capsule") == 0) c->kind = FG_COLLIDER_CAPSULE;
				else c->kind = FG_COLLIDER_BOX;
			}
			c->centre_x = get_f32_opt(el, elen, "centre_x", 0.0f);
			c->centre_y = get_f32_opt(el, elen, "centre_y", 0.0f);
			c->centre_z = get_f32_opt(el, elen, "centre_z", 0.0f);
			c->radius = get_f32_opt(el, elen, "radius", 0.0f);
			c->half_length = get_f32_opt(el, elen, "half_length", 0.0f);
			c->half_x = get_f32_opt(el, elen, "half_x", 0.0f);
			c->half_y = get_f32_opt(el, elen, "half_y", 0.0f);
			c->half_z = get_f32_opt(el, elen, "half_z", 0.0f);
			char dbuf[8] = "";
			if (fg_json_get_string(el, elen, "direction", dbuf, sizeof(dbuf)) == 0 && dbuf[0]) {
				c->direction = dbuf[0];
			}
		}
	}

	if (fg_json_get_raw(json, len, "seed_parts", &arr, &arr_len) == 0) {
		size_t pos = 0;
		const char *el = NULL;
		size_t elen = 0;
		while (out->seed_part_count < FG_SIM_MAX_PARTS && next_array_elem(arr, arr_len, &pos, &el, &elen)) {
			fg_sim_part *p = &out->seed_parts[out->seed_part_count++];
			fg_json_get_string(el, elen, "id", p->id, sizeof(p->id));
			bool anim = false;
			if (fg_json_get_bool(el, elen, "animated", &anim) == 0) p->animated = anim;
			const char *barr = NULL;
			size_t barr_len = 0;
			if (fg_json_get_raw(el, elen, "bands", &barr, &barr_len) == 0) {
				size_t bpos = 0;
				const char *bel = NULL;
				size_t belen = 0;
				while (p->band_count < FG_SIM_MAX_BANDS &&
				       next_array_elem(barr, barr_len, &bpos, &bel, &belen)) {
					fg_sim_band *b = &p->bands[p->band_count++];
					b->z_offset = get_f32_opt(bel, belen, "z_offset", 0.0f);
					b->z_depth = get_f32_opt(bel, belen, "z_depth", 0.0f);
					b->min_x = get_f32_opt(bel, belen, "min_x", 0.0f);
					b->max_x = get_f32_opt(bel, belen, "max_x", 0.0f);
					b->min_y = get_f32_opt(bel, belen, "min_y", 0.0f);
					b->max_y = get_f32_opt(bel, belen, "max_y", 0.0f);
					const char *mraw = NULL;
					size_t mlen = 0;
					if (fg_json_get_raw(bel, belen, "motion", &mraw, &mlen) == 0) {
						char mk[32] = "";
						if (fg_json_get_string(mraw, mlen, "kind", mk, sizeof(mk)) == 0) {
							if (strcmp(mk, "hammer") == 0) b->motion.kind = FG_MOTION_HAMMER;
							else if (strcmp(mk, "nobiru") == 0) b->motion.kind = FG_MOTION_NOBIRU;
							else if (strcmp(mk, "moveblock") == 0) b->motion.kind = FG_MOTION_MOVEBLOCK;
							else b->motion.kind = FG_MOTION_STATIC;
						}
						b->motion.pivot_x = get_f32_opt(mraw, mlen, "pivot_x", 0.0f);
						b->motion.pivot_y = get_f32_opt(mraw, mlen, "pivot_y", 0.0f);
						b->motion.direction = get_f32_opt(mraw, mlen, "direction", 0.0f);
						b->motion.move_dx = get_f32_opt(mraw, mlen, "move_dx", 0.0f);
						b->motion.move_dy = get_f32_opt(mraw, mlen, "move_dy", 0.0f);
					}
				}
			}
		}
	}

	if (fg_sim_config_validate(out) != 0) return -1;
	precompute_hull_bounds(out);
	fg_sim_config_hash(out, out->hash);
	fg_hex_encode(out->hash, 32, out->hash_hex);
	out->valid = true;
	return 0;
}

int fg_sim_config_load_file(const char *path, fg_sim_config *out) {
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
	int rc = fg_sim_config_load_json(buf, nread, out);
	free(buf);
	return rc;
}

// ---- Level generation ------------------------------------------------------------------------

int fg_sim_level_length(int level) {
	return floor_to_int(clamp01f((float)level * 0.05f) * 24.0f + 6.0f);
}

int fg_sim_use_max_seed_parts(int level, int parts_len) {
	float ratio = clamp01f((float)level / 36.0f);
	return clampi(floor_to_int(ratio * ((float)(parts_len + 1) - 4.0f) + 4.0f), 0, parts_len - 1);
}

float fg_sim_level_start_speed(int level, const float table[6]) {
	int first_idx = clampi(level / 10, 0, 5);
	int next_idx = clampi(level / 10 + 1, 0, 5);
	return lerpf(table[first_idx], table[next_idx], clamp01f((float)(level % 10) * 0.1f));
}

int fg_sim_generate_level(const fg_sim_config *cfg, uint64_t seed, int level, fg_sim_level *out) {
	if (!cfg || !out || level < 1) return -1;
	if (!cfg->valid && fg_sim_config_validate(cfg) != 0) return -1;
	memset(out, 0, sizeof(*out));
	fg_rand rng;
	fg_rand_init(&rng, seed);
	int bg = fg_rand_range(&rng, 0, cfg->background_count);
	int river = fg_rand_range(&rng, 0, cfg->river_color_count);

	int length = fg_sim_level_length(level);
	int use_max = fg_sim_use_max_seed_parts(level, (int)cfg->seed_part_count);
	float speed = clampf(fg_sim_level_start_speed(level, cfg->level_mode_speed), 0.0f, 50.0f);
	float step = cfg->obstacle_interval * clampf(speed / 50.0f, 1.0f, 10.0f);
	float head = cfg->camera_start_z + cfg->start_delay_chunk_distance;

	if ((size_t)(length + 1) > FG_SIM_MAX_OBSTACLES) return -1;
	for (int progress = 0; progress <= length; progress++) {
		fg_sim_obstacle *obs = &out->obstacles[out->obstacle_count++];
		obs->pos_z = head;
		if (progress < length) {
			int pick = fg_rand_range(&rng, 0, use_max + 1);
			obs->part_index = clampi(pick, 0, (int)cfg->seed_part_count - 1);
			obs->is_goal = false;
		} else {
			obs->part_index = -1;
			obs->is_goal = true;
		}
		head += step;
	}
	out->seed = seed;
	out->level = level;
	out->length = length;
	out->use_max_parts = use_max;
	out->start_speed = speed;
	out->goal_z = out->obstacles[out->obstacle_count - 1].pos_z;
	out->background_num = bg;
	out->river_color = river;
	return 0;
}

fg_sim_state fg_sim_new_state(const fg_sim_config *cfg, const fg_sim_level *level) {
	fg_sim_state st;
	memset(&st, 0, sizeof(st));
	st.pos_x = 0.0f;
	st.pos_z = cfg->start_player_z;
	st.speed = level->start_speed;
	st.alive = true;
	return st;
}

// ---- Physics & collisions --------------------------------------------------------------------

typedef struct band_box {
	float min_x, max_x, min_y, max_y;
} band_box;

static band_box pose_at(const fg_sim_band *band, float rel_z, float closing_speed,
                        bool static_move_blocks, bool *uncertain_out) {
	band_box box = { band->min_x, band->max_x, band->min_y, band->max_y };
	*uncertain_out = false;
	switch (band->motion.kind) {
	case FG_MOTION_HAMMER: {
		double degrees = sin(((double)band->motion.direction / 180.0 + (double)rel_z * 0.05 + 0.5) * M_PI) * 90.0;
		double rad = degrees * M_PI / 180.0;
		float cosine = (float)cos(rad);
		float sine = (float)sin(rad);
		float cx = (band->min_x + band->max_x) / 2.0f;
		float cy = (band->min_y + band->max_y) / 2.0f;
		float ox = cx - band->motion.pivot_x;
		float oy = cy - band->motion.pivot_y;
		float mx = band->motion.pivot_x + ox * cosine - oy * sine;
		float my = band->motion.pivot_y + ox * sine + oy * cosine;
		float half = minf(band->max_x - band->min_x, band->max_y - band->min_y) / 2.0f * 0.70710678f;
		box.min_x = mx - half;
		box.max_x = mx + half;
		box.min_y = my - half;
		box.max_y = my + half;
		return box;
	}
	case FG_MOTION_NOBIRU: {
		float lift = clampf(15.0f - absf(rel_z), 0.0f, 4.0f);
		box.min_y += lift;
		box.max_y += lift;
		return box;
	}
	case FG_MOTION_MOVEBLOCK: {
		if (static_move_blocks || rel_z >= 15.0f) return box;
		band_box moved = {
			box.min_x + band->motion.move_dx,
			box.max_x + band->motion.move_dx,
			box.min_y + band->motion.move_dy,
			box.max_y + band->motion.move_dy,
		};
		float travel = closing_speed * 0.2f;
		if (travel <= 0.0f || rel_z <= 15.0f - travel) return moved;
		*uncertain_out = true;
		band_box uni = {
			minf(box.min_x, moved.min_x),
			maxf(box.max_x, moved.max_x),
			minf(box.min_y, moved.min_y),
			maxf(box.max_y, moved.max_y),
		};
		return uni;
	}
	default:
		return box;
	}
}

static bool overlaps_z(float from_z, float to_z, float min_z, float max_z, float band_start, float band_end) {
	if (to_z + max_z >= band_start && to_z + min_z <= band_end) return true;
	return from_z + max_z < band_start && to_z + min_z > band_end;
}

static bool sphere_hits_box(float cx, float cy, float cz, float radius,
                            float min_x, float max_x, float min_y, float max_y, float min_z, float max_z) {
	float dx = clampf(cx, min_x, max_x) - cx;
	float dy = clampf(cy, min_y, max_y) - cy;
	float dz = clampf(cz, min_z, max_z) - cz;
	return dx * dx + dy * dy + dz * dz <= radius * radius;
}

static bool capsule_hits_box(float ax, float ay, float az, float bx, float by, float bz, float radius,
                             float min_x, float max_x, float min_y, float max_y, float min_z, float max_z) {
	int steps = 1;
	float span = maxf(absf(bx - ax), maxf(absf(by - ay), absf(bz - az)));
	if (radius > 1e-4f && span > radius) {
		float ratio = span / radius;
		steps = (ratio >= 63.0f) ? 64 : ((int)ratio + 1);
	}
	float best = FLT_MAX;
	for (int i = 0; i <= steps; i++) {
		float t = (float)i / (float)steps;
		float px = ax + (bx - ax) * t;
		float py = ay + (by - ay) * t;
		float pz = az + (bz - az) * t;
		float dx = maxf(min_x - px, maxf(0.0f, px - max_x));
		float dy = maxf(min_y - py, maxf(0.0f, py - max_y));
		float dz = maxf(min_z - pz, maxf(0.0f, pz - max_z));
		float d = dx * dx + dy * dy + dz * dz;
		if (d < best) best = d;
	}
	return best <= radius * radius;
}

static bool any_collider_hits_band(const fg_sim_config *cfg, float pos_x, float to_z,
                                   float band_start, float band_end, band_box band) {
	for (size_t i = 0; i < cfg->player_collider_count; i++) {
		const fg_sim_player_collider *c = &cfg->player_colliders[i];
		float cx = pos_x + c->centre_x;
		float cy = c->centre_y;
		float cz = to_z + c->centre_z;
		band_box bounds;
		if (c->kind == FG_COLLIDER_SPHERE) {
			bounds = (band_box){ cx - c->radius, cx + c->radius, cy - c->radius, cy + c->radius };
		} else if (c->kind == FG_COLLIDER_CAPSULE) {
			float ex = (c->direction == 'x') ? (c->half_length + c->radius) : c->radius;
			bounds = (band_box){ cx - ex, cx + ex, cy - c->radius, cy + c->radius };
		} else {
			bounds = (band_box){ cx - c->half_x, cx + c->half_x, cy - c->half_y, cy + c->half_y };
		}
		if (bounds.max_x < band.min_x || bounds.min_x > band.max_x) continue;
		if (bounds.max_y < band.min_y || bounds.min_y > band.max_y) continue;
		if (c->kind == FG_COLLIDER_SPHERE) {
			if (sphere_hits_box(cx, cy, cz, c->radius, band.min_x, band.max_x, band.min_y, band.max_y,
			                    band_start, band_end)) {
				return true;
			}
		} else if (c->kind == FG_COLLIDER_CAPSULE) {
			float ax = cx, ay = cy, az = cz, bx = cx, by = cy, bz = cz;
			if (c->direction == 'x') { ax -= c->half_length; bx += c->half_length; }
			else if (c->direction == 'z') { az -= c->half_length; bz += c->half_length; }
			else { ay -= c->half_length; by += c->half_length; }
			if (capsule_hits_box(ax, ay, az, bx, by, bz, c->radius, band.min_x, band.max_x, band.min_y, band.max_y,
			                     band_start, band_end)) {
				return true;
			}
		} else {
			if (cx + c->half_x >= band.min_x && cx - c->half_x <= band.max_x &&
			    cy + c->half_y >= band.min_y && cy - c->half_y <= band.max_y &&
			    cz + c->half_z >= band_start && cz - c->half_z <= band_end) {
				return true;
			}
		}
	}
	return false;
}

static bool collides(const fg_sim_config *cfg, const fg_sim_level *level,
                     float from_z, float to_z, float pos_x, bool *grace_out) {
	fg_sim_player_box fallback = {
		-cfg->player_half_width, cfg->player_half_width,
		cfg->player_min_y, cfg->player_max_y,
		cfg->player_min_z, cfg->player_max_z,
	};
	const fg_sim_player_box *hull = cfg->player_box_count > 0 ? cfg->player_boxes : &fallback;
	size_t hull_count = cfg->player_box_count > 0 ? cfg->player_box_count : 1;

	float hull_min_z = cfg->valid ? cfg->hull_min_z : hull[0].min_z;
	float hull_max_z = cfg->valid ? cfg->hull_max_z : hull[0].max_z;
	float closing_speed = cfg->obstacle_interval * clampf(level->start_speed, 0.0f, 50.0f) / 14.0f;
	bool grace = false;
	for (size_t i = 0; i < level->obstacle_count; i++) {
		const fg_sim_obstacle *obs = &level->obstacles[i];
		if (obs->is_goal || obs->part_index < 0 || (size_t)obs->part_index >= cfg->seed_part_count) continue;
		// Obstacles are strictly sorted by increasing pos_z; early exit once well ahead of player.
		if (obs->pos_z - 5.0f > to_z + hull_max_z) break;
		if (obs->pos_z + 5.0f < from_z + hull_min_z) continue;
		float rel_z = obs->pos_z - to_z;
		const fg_sim_part *part = &cfg->seed_parts[obs->part_index];
		for (size_t j = 0; j < part->band_count; j++) {
			const fg_sim_band *band = &part->bands[j];
			float band_start = obs->pos_z + band->z_offset;
			float band_end = band_start + band->z_depth;
			if (!overlaps_z(from_z, to_z, hull_min_z, hull_max_z, band_start, band_end)) continue;
			bool uncertain = false;
			band_box box = pose_at(band, rel_z, closing_speed, level->static_move_blocks, &uncertain);
			for (size_t h = 0; h < hull_count; h++) {
				if (!overlaps_z(from_z, to_z, hull[h].min_z, hull[h].max_z, band_start, band_end)) continue;
				if (pos_x + hull[h].max_x < box.min_x || pos_x + hull[h].min_x > box.max_x) continue;
				if (hull[h].max_y < box.min_y || hull[h].min_y > box.max_y) continue;
				if (cfg->player_collider_count > 0 &&
				    !any_collider_hits_band(cfg, pos_x, to_z, band_start, band_end, box)) {
					continue;
				}
				if (uncertain) {
					grace = true;
					continue;
				}
				if (grace_out) *grace_out = false;
				return true;
			}
		}
	}
	if (grace_out) *grace_out = grace;
	return false;
}

fg_sim_state fg_sim_step_grace(const fg_sim_config *cfg, const fg_sim_level *level,
                               fg_sim_state state, int8_t input, bool immune, bool *grace_out) {
	if (grace_out) *grace_out = false;
	if (!state.alive || state.cleared) return state;

	float delta = 1.0f / (float)cfg->tick_rate;
	float axis = clampf((float)input / 100.0f, -1.0f, 1.0f);
	float target = axis * 2.0f;

	float rate = clampf(cfg->obstacle_interval * state.speed / 14.0f, 25.0f, 50.0f);
	if (state.pos_x > target) {
		state.pos_x += rate * delta * -0.7f;
		if (state.pos_x < target) state.pos_x = target;
	} else if (state.pos_x < target) {
		state.pos_x += rate * delta * 0.7f;
		if (state.pos_x > target) state.pos_x = target;
	}

	state.speed = clampf(level->start_speed, 0.0f, 50.0f);
	state.score += delta * state.speed * 0.1f;

	float prev_z = state.pos_z;
	state.pos_z = prev_z + cfg->obstacle_interval * (state.speed * delta) / 14.0f;
	state.tick++;

	bool grace = false;
	bool hit = collides(cfg, level, prev_z, state.pos_z, state.pos_x, &grace);
	if (hit && !immune) {
		state.alive = false;
		if (grace_out) *grace_out = false;
		return state;
	}
	if (state.pos_z >= level->goal_z) state.cleared = true;
	if (grace_out) *grace_out = grace;
	return state;
}

fg_sim_state fg_sim_advance_grace(const fg_sim_config *cfg, const fg_sim_level *level,
                                  fg_sim_state state, const int8_t *inputs, size_t count, bool *grace_out) {
	bool grace = false;
	for (size_t i = 0; i < count; i++) {
		bool tg = false;
		state = fg_sim_step_grace(cfg, level, state, inputs[i], false, &tg);
		if (tg) grace = true;
		if (!state.alive || state.cleared) break;
	}
	if (grace_out) *grace_out = grace;
	return state;
}

fg_sim_state fg_sim_advance_immune(const fg_sim_config *cfg, const fg_sim_level *level,
                                   fg_sim_state state, const int8_t *inputs, size_t count) {
	for (size_t i = 0; i < count; i++) {
		state = fg_sim_step_grace(cfg, level, state, inputs[i], true, NULL);
		if (!state.alive || state.cleared) break;
	}
	return state;
}

int fg_sim_max_ticks(const fg_sim_config *cfg, const fg_sim_level *level) {
	if (level->start_speed <= 0.0f) return 0;
	float per_tick = cfg->obstacle_interval * (level->start_speed / (float)cfg->tick_rate) / 14.0f;
	if (per_tick <= 0.0f) return 0;
	float distance = level->goal_z - cfg->start_player_z;
	return (int)ceil((double)(distance / per_tick) * 1.25) + cfg->tick_rate;
}

bool fg_sim_matches(const fg_sim_state *server, const fg_sim_state *client, float tolerance) {
	if (server->tick != client->tick || server->alive != client->alive || server->cleared != client->cleared) {
		return false;
	}
	return absf(server->pos_x - client->pos_x) <= tolerance &&
	       absf(server->pos_z - client->pos_z) <= tolerance &&
	       absf(server->speed - client->speed) <= tolerance;
}

// ---- Banana tiers ----------------------------------------------------------------------------

float fg_sim_banana_coef_at(float pos_z) {
	static const float THRESH[11] = {
		0.0f, 1000.0f, 2500.0f, 10000.0f, 20000.0f, 50000.0f,
		100000.0f, 200000.0f, 300000.0f, 400000.0f, 10000000.0f
	};
	float coef = 1.0f;
	for (int i = 0; i < 11; i++) {
		if (THRESH[i] <= pos_z) coef = (float)(i + 1);
	}
	return coef;
}

float fg_sim_sum_banana_coefs(const float *picks, size_t count, float max_z) {
	float total = 0.0f;
	for (size_t i = 0; i < count; i++) {
		float z = picks[i] > max_z ? max_z : picks[i];
		total += fg_sim_banana_coef_at(z);
	}
	return total;
}
