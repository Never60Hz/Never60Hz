#pragma once
#include <cstdio>
static int g_failed = 0;
#define CHECK(x) do { if (!(x)) { printf("FAILED %s:%d: %s\n", __FILE__, __LINE__, #x); g_failed++; } } while (0)
#define DONE() do { if (g_failed) return 1; puts("ok"); return 0; } while (0)
