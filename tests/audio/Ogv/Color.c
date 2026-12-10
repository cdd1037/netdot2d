#include "ogv_color.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static uint32_t state = UINT32_C(0x9694e00d);

static void fill(uint8_t *data, size_t size)
{
    for (size_t i = 0; i < size; i++) {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        data[i] = (uint8_t)state;
    }
}

int main(void)
{
    static const unsigned widths[] = {1, 2, 7, 8, 9, 15, 16, 17, 95, 640, 1920, 4096};
    static const unsigned offsets[] = {0, 1, 2, 3, 7, 8, 15, 31};
    uint8_t y[4128], cb[2064], cr[2064];
    uint8_t actual[4096 * 4 + 16], expected[sizeof actual];
    for (unsigned sample = 0; sample < 32; sample++) {
        fill(y, sizeof y);
        fill(cb, sizeof cb);
        fill(cr, sizeof cr);
        for (size_t i = 0; i < sizeof widths / sizeof *widths; i++)
            for (size_t j = 0; j < sizeof offsets / sizeof *offsets; j++) {
                unsigned x = offsets[j], w = widths[i];
                // Unaligned destination and sentinels on both sides.
                memset(actual, 0xdc, sizeof actual);
                memset(expected, 0xdc, sizeof expected);
                for (unsigned k = 0; k < w; k++) {
                    unsigned p = x + k;
                    write_pixel(expected + 3 + k * 4, y[p], chroma(cb[p >> 1], cr[p >> 1]));
                }
                write_subsampled_row(actual + 3, y, cb, cr, x, x + w);
                if (memcmp(actual, expected, sizeof actual)) {
                    fprintf(stderr, "OGV color mismatch: sample %u, crop %u, width %u\n", sample, x, w);
                    return EXIT_FAILURE;
                }
            }
    }
#if defined(OGV_NEON)
    const char *path = "NEON";
#elif defined(OGV_SSE2)
    const char *path = "SSE2";
#else
    const char *path = "scalar";
#endif
    printf("PASS %s YUV422/420 RGBA matches scalar, including odd crop, vector tails and unaligned output\n", path);
    return EXIT_SUCCESS;
}
