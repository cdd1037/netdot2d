#include "bridge_api.h"
#include <SDL3/SDL.h>
#include <vorbis/vorbisfile.h>
#include <limits.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

typedef struct {
    OggVorbis_File file;
    unsigned char *bytes;
    size_t length, cursor;
    int channels;
} Vorbis;

static size_t read_source(void *dst, size_t size, size_t count, void *source)
{
    Vorbis *v = source;
    if (!size || count > SIZE_MAX / size) return 0;
    size_t remaining = (v->length - v->cursor) / size;
    if (count > remaining) count = remaining;
    memcpy(dst, v->bytes + v->cursor, size * count);
    v->cursor += size * count;
    return count;
}

static int seek_source(void *source, ogg_int64_t offset, int whence)
{
    Vorbis *v = source;
    if (whence != SEEK_SET && whence != SEEK_CUR && whence != SEEK_END) return -1;
    size_t base = whence == SEEK_CUR ? v->cursor : whence == SEEK_END ? v->length : 0;
    if (offset < -(ogg_int64_t)base || offset > (ogg_int64_t)(v->length - base)) return -1;
    v->cursor = (size_t)((ogg_int64_t)base + offset);
    return 0;
}

static long tell_source(void *source)
{
    Vorbis *v = source;
    return (long)v->cursor; // The memory length arrived as a positive int.
}

static void free_source(Vorbis *v)
{
    free(v->bytes);
    free(v);
}

NETDOT2D_API void s2_vorbis_close(Vorbis *v)
{
    if (!v) return;
    ov_clear(&v->file);
    free_source(v);
}

static Vorbis *open_source(Vorbis *v, int *rate, int *channels, int *frames)
{
    int result = ov_open_callbacks(v, &v->file, NULL, 0,
        (ov_callbacks){read_source, seek_source, NULL, tell_source});
    if (result < 0) {
        free_source(v);
        SDL_SetError("Vorbis open: %d", result);
        return NULL;
    }
    vorbis_info *info = ov_info(&v->file, 0);
    ogg_int64_t total = ov_pcm_total(&v->file, -1);
    if (ov_streams(&v->file) != 1 || !info || info->rate < 8000 || info->rate > 192000 ||
        info->channels < 1 || info->channels > 2 || total <= 0 || total > INT_MAX) {
        s2_vorbis_close(v);
        SDL_SetError("Expected one mono/stereo Vorbis stream of supported length and rate");
        return NULL;
    }
    *rate = (int)info->rate;
    *channels = v->channels = info->channels;
    *frames = (int)total;
    return v;
}

NETDOT2D_API Vorbis *s2_vorbis_open(const unsigned char *src, int len, int *rate, int *channels, int *frames)
{
    if (!src || len <= 0) return NULL;
    Vorbis *v = calloc(1, sizeof *v);
    if (!v) return NULL;
    v->bytes = malloc((size_t)len);
    if (!v->bytes) { free(v); return NULL; }
    v->length = (size_t)len;
    memcpy(v->bytes, src, v->length);
    return open_source(v, rate, channels, frames);
}

NETDOT2D_API int s2_vorbis_read(Vorbis *v, float *out, int channels, int frames)
{
    if (!v || !out || channels != v->channels || frames <= 0) return 0;
    int count = 0;
    while (count < frames) {
        float **pcm;
        int link;
        long n = ov_read_float(&v->file, &pcm, frames - count, &link);
        if (n <= 0) break;
        if (channels == 1)
            memcpy(out + count, pcm[0], (size_t)n * sizeof *out);
        else
            for (long i = 0; i < n; i++) {
                size_t at = ((size_t)count + (size_t)i) * 2;
                out[at] = pcm[0][i];
                out[at + 1] = pcm[1][i];
            }
        count += (int)n;
    }
    return count;
}

NETDOT2D_API int s2_vorbis_seek(Vorbis *v, unsigned frame)
{
    return v && ov_pcm_seek(&v->file, frame) == 0;
}
