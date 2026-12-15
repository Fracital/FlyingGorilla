/*
 * tests/c/test.h - Minimal C11 test macros.
 */
#ifndef FG_TEST_H
#define FG_TEST_H

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static int g_checks = 0;

#define CHECK(cond, ...)                                                                     \
	do {                                                                                     \
		g_checks++;                                                                          \
		if (!(cond)) {                                                                       \
			fprintf(stderr, "FAIL %s:%d: " #cond " (", __FILE__, __LINE__);                  \
			fprintf(stderr, __VA_ARGS__);                                                    \
			fprintf(stderr, ")\n");                                                          \
			exit(1);                                                                         \
		}                                                                                    \
	} while (0)

#define CHECK_EQ(a, b)                                                                       \
	do {                                                                                     \
		long long _a = (long long)(a);                                                       \
		long long _b = (long long)(b);                                                       \
		g_checks++;                                                                          \
		if (_a != _b) {                                                                      \
			fprintf(stderr, "FAIL %s:%d: %s (%lld) != %s (%lld)\n", __FILE__, __LINE__, #a,  \
			        _a, #b, _b);                                                             \
			exit(1);                                                                         \
		}                                                                                    \
	} while (0)

#define CHECK_STR(a, b)                                                                      \
	do {                                                                                     \
		const char *_a = (a);                                                                \
		const char *_b = (b);                                                                \
		g_checks++;                                                                          \
		if (!_a || !_b || strcmp(_a, _b) != 0) {                                             \
			fprintf(stderr, "FAIL %s:%d: \"%s\" != \"%s\"\n", __FILE__, __LINE__,            \
			        _a ? _a : "(null)", _b ? _b : "(null)");                                 \
			exit(1);                                                                         \
		}                                                                                    \
	} while (0)

#define RUN_CASE(fn)                                                                         \
	do {                                                                                     \
		fn();                                                                                \
		printf("PASS %s\n", #fn);                                                            \
	} while (0)

#endif
