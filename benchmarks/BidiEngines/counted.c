/* The C heap as the two libraries see it, with a count of the calls that take memory. The libraries are compiled with malloc and
   the rest renamed to these (publish.ps1). */
#include <stdlib.h>

static long long taken;

void *counted_malloc(size_t size) { taken++; return malloc(size); }
void *counted_calloc(size_t count, size_t size) { taken++; return calloc(count, size); }
void *counted_realloc(void *block, size_t size) { taken++; return realloc(block, size); }
void counted_free(void *block) { free(block); }
long long counted_taken(void) { return taken; }
