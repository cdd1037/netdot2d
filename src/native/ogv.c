#include "bridge_api.h"
#include <SDL3/SDL.h>
#include <theora/theoradec.h>
#include <vorbis/codec.h>
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include "ogv_color.h"
#include "io_slice.h"

typedef struct {
    ogg_stream_state stream;
    int headers; // Nonzero also means this track owns its stream buffers.
    bool eos;
} OgvTrack;

typedef struct {
    SDL_IOStream *io;
    Sint64 remaining;
    ogg_sync_state sync;
    OgvTrack audio, video;
    th_dec_ctx *decoder;
    th_info info;
    vorbis_info vi;
    vorbis_comment vc;
    vorbis_dsp_state dsp;
    vorbis_block block;
    double period;
    bool sync_ready, have_frame, dsp_ready, block_ready;
} Ogv;

enum { OGV_BLOCKED = -2, OGV_ERROR = -1, OGV_END = 0, OGV_PACKET = 1 };

NETDOT2D_API void s2_ogv_close(Ogv *v)
{
    if (!v) return;
    if (v->block_ready) vorbis_block_clear(&v->block);
    if (v->dsp_ready) vorbis_dsp_clear(&v->dsp);
    vorbis_comment_clear(&v->vc);
    vorbis_info_clear(&v->vi);
    if (v->decoder) th_decode_free(v->decoder);
    th_info_clear(&v->info);
    if (v->audio.headers) ogg_stream_clear(&v->audio.stream);
    if (v->video.headers) ogg_stream_clear(&v->video.stream);
    if (v->sync_ready) ogg_sync_clear(&v->sync);
    if (v->io) SDL_CloseIO(v->io);
    free(v);
}

static int read_page(Ogv *v, ogg_page *page)
{
    for (;;) {
        int status = ogg_sync_pageout(&v->sync, page);
        if (status != 0) return status;
        if (!v->remaining) return OGV_END;
        long chunk = v->remaining < 16384 ? (long)v->remaining : 16384;
        char *buffer = ogg_sync_buffer(&v->sync, chunk);
        if (!buffer) return OGV_ERROR;
        size_t n = SDL_ReadIO(v->io, buffer, (size_t)chunk);
        if (!n) return OGV_ERROR;
        v->remaining -= (Sint64)n;
        if (ogg_sync_wrote(&v->sync, (long)n)) return OGV_ERROR;
    }
}

static long queued_bytes(const OgvTrack *track)
{
    return track->stream.body_fill - track->stream.body_returned;
}

static long queued_segments(const OgvTrack *track)
{
    return track->stream.lacing_fill - track->stream.lacing_returned;
}

static bool queue_page(Ogv *v, ogg_page *page)
{
    int serial = ogg_page_serialno(page);
    OgvTrack *track = v->video.headers && serial == v->video.stream.serialno ? &v->video :
                      v->audio.headers && serial == v->audio.stream.serialno ? &v->audio : NULL;
    if (!track || track->eos) return true;
    if (ogg_stream_pagein(&track->stream, page)) return false;
    track->eos = ogg_page_eos(page) != 0;
    // A damaged stream must not assemble an unbounded packet or queue.
    return queued_bytes(track) <= 16 * 1024 * 1024 && queued_segments(track) <= 128 * 1024;
}

static bool backlogged(OgvTrack *other)
{
    // A complete packet can be drained by its consumer. Do not block on an
    // incomplete packet; another page may be needed to finish it.
    return other->headers &&
        (queued_bytes(other) >= 1024 * 1024 || queued_segments(other) >= 8192) &&
        other->stream.lacing_packet > other->stream.lacing_returned;
}

static int next_packet(Ogv *v, OgvTrack *track, OgvTrack *other, ogg_packet *packet)
{
    for (;;) {
        int status = ogg_stream_packetout(&track->stream, packet);
        if (status != 0) return status;
        if (track->eos) return OGV_END;
        if (backlogged(other)) return OGV_BLOCKED;
        ogg_page page;
        // Physical EOF before this stream's EOS page is a truncated track.
        if (read_page(v, &page) != OGV_PACKET || !queue_page(v, &page)) return OGV_ERROR;
    }
}

static bool accept_bos(Ogv *v, ogg_page *page, bool use_audio, th_comment *comments, th_setup_info **setup)
{
    if (v->video.headers && (!use_audio || v->audio.headers)) return true;
    OgvTrack probe = {0};
    if (ogg_stream_init(&probe.stream, ogg_page_serialno(page))) return false;
    ogg_packet packet;
    bool ok = !ogg_stream_pagein(&probe.stream, page);
    if (ok && ogg_stream_packetout(&probe.stream, &packet) > 0) {
        probe.headers = 1;
        probe.eos = ogg_page_eos(page) != 0;
        if (!v->video.headers && packet.bytes >= 7 && !memcmp(packet.packet, "\200theora", 7)) {
            ok = th_decode_headerin(&v->info, comments, setup, &packet) > 0;
            if (ok) { v->video = probe; return true; }
        } else if (use_audio && !v->audio.headers && vorbis_synthesis_idheader(&packet)) {
            ok = vorbis_synthesis_headerin(&v->vi, &v->vc, &packet) == 0;
            if (ok) { v->audio = probe; return true; }
        }
    }
    ogg_stream_clear(&probe.stream);
    return ok;
}

static bool drain_headers(Ogv *v, th_comment *comments, th_setup_info **setup)
{
    for (;;) {
        OgvTrack *tracks[] = {&v->video, &v->audio};
        bool complete = true;
        for (unsigned k = 0; k < 2; k++) {
            OgvTrack *track = tracks[k];
            if (!track->headers) continue;
            while (track->headers < 3) {
                ogg_packet packet;
                int status = ogg_stream_packetout(&track->stream, &packet);
                if (status < 0) return false;
                if (status == 0) {
                    if (track->eos) return false;
                    complete = false;
                    break;
                }
                if (k == 0) {
                    if (th_decode_headerin(&v->info, comments, setup, &packet) <= 0) return false;
                } else if (vorbis_synthesis_headerin(&v->vi, &v->vc, &packet)) return false;
                track->headers++;
            }
        }
        if (complete) return true;
        ogg_page page;
        if (read_page(v, &page) != OGV_PACKET || !queue_page(v, &page)) return false;
    }
}

/* Takes ownership of the stream; the same decoder handles file and callback inputs. */
static Ogv *open_ogv_stream(SDL_IOStream *io, Sint64 length, int use_audio,
                            int *width, int *height, int *rate, int *channels)
{
    if (!io) return NULL;
    Ogv *v = calloc(1, sizeof *v);
    if (!v) { SDL_CloseIO(io); return NULL; }
    v->io = io;
    v->remaining = length;
    th_comment comments;
    th_setup_info *setup = NULL;
    th_info_init(&v->info);
    th_comment_init(&comments);
    vorbis_info_init(&v->vi);
    vorbis_comment_init(&v->vc);
    if (ogg_sync_init(&v->sync)) goto fail;
    v->sync_ready = true;
    ogg_page page;
    // BOS pages identify the first Theora stream and, optionally, first Vorbis stream.
    do {
        if (read_page(v, &page) != OGV_PACKET) goto fail;
        if (!ogg_page_bos(&page)) break;
        if (!accept_bos(v, &page, use_audio != 0, &comments, &setup)) goto fail;
    } while (true);
    if (!v->video.headers) goto fail;
    const th_info *i = &v->info;
    if (!i->pic_width || !i->pic_height || i->frame_width > 4096 || i->frame_height > 4096 ||
        i->pic_x + i->pic_width > i->frame_width || i->pic_y + i->pic_height > i->frame_height ||
        !i->fps_numerator || !i->fps_denominator ||
        (i->pixel_fmt != TH_PF_420 && i->pixel_fmt != TH_PF_422 && i->pixel_fmt != TH_PF_444))
        goto fail;
    if (v->audio.headers && (v->vi.rate < 8000 || v->vi.rate > 192000 ||
        v->vi.channels < 1 || v->vi.channels > 2)) goto fail;
    if (!queue_page(v, &page) || !drain_headers(v, &comments, &setup)) goto fail;
    v->decoder = th_decode_alloc(i, setup);
    if (!v->decoder) goto fail;
    v->period = (double)i->fps_denominator / i->fps_numerator;
    if (v->audio.headers) {
        if (vorbis_synthesis_init(&v->dsp, &v->vi)) goto fail;
        v->dsp_ready = true;
        if (vorbis_block_init(&v->dsp, &v->block)) goto fail;
        v->block_ready = true;
    }
    *width = (int)i->pic_width;
    *height = (int)i->pic_height;
    *rate = v->audio.headers ? (int)v->vi.rate : 0;
    *channels = v->audio.headers ? v->vi.channels : 0;
    th_setup_free(setup);
    th_comment_clear(&comments);
    return v;
fail:
    th_setup_free(setup);
    th_comment_clear(&comments);
    s2_ogv_close(v);
    SDL_SetError("Could not open supported Ogg Theora/Vorbis video");
    return NULL;
}

static Ogv *open_ogv(const char *path, Sint64 offset, Sint64 length, int use_audio,
                     int *width, int *height, int *rate, int *channels)
{
    Sint64 size = 0;
    SDL_IOStream *io = open_file_slice(path, offset, length, &size);
    return open_ogv_stream(io, size, use_audio, width, height, rate, channels);
}

NETDOT2D_API Ogv *s2_ogv_open_reader(NetDot2DReadAt read_at, void *context, Sint64 length, int use_audio,
                                    int *width, int *height, int *rate, int *channels)
{
    return open_ogv_stream(open_reader_slice(read_at, context, length), length,
                           use_audio, width, height, rate, channels);
}

NETDOT2D_API Ogv *s2_ogv_open_v2(const char *path, int use_audio, int *width, int *height, int *rate, int *channels)
{
    return open_ogv(path, 0, -1, use_audio, width, height, rate, channels);
}

NETDOT2D_API Ogv *s2_ogv_open_slice(const char *path, Sint64 offset, Sint64 length, int use_audio,
                                   int *width, int *height, int *rate, int *channels)
{
    if (length <= 0) return NULL;
    return open_ogv(path, offset, length, use_audio, width, height, rate, channels);
}

NETDOT2D_API int s2_ogv_next(Ogv *v, double *start, double *duration)
{
    ogg_packet packet;
    int status = next_packet(v, &v->video, &v->audio, &packet);
    if (status <= 0) return status;
    ogg_int64_t granule;
    if (th_decode_packetin(v->decoder, &packet, &granule) < 0) return OGV_ERROR;
    double end = th_granule_time(v->decoder, granule);
    if (end < 0) return OGV_ERROR;
    *start = end > v->period ? end - v->period : 0;
    *duration = v->period;
    v->have_frame = true;
    return OGV_PACKET;
}

NETDOT2D_API int s2_ogv_read_audio(Ogv *v, float *out, int frames)
{
    if (!v->audio.headers || frames <= 0) return 0;
    int count = 0, channels = v->vi.channels;
    while (count < frames) {
        float **pcm;
        int n = vorbis_synthesis_pcmout(&v->dsp, &pcm);
        if (n > 0) {
            if (n > frames - count) n = frames - count;
            if (channels == 1) {
                memcpy(out, pcm[0], (size_t)n * sizeof *out);
                out += n;
            } else {
                for (int j = 0; j < n; j++) {
                    *out++ = pcm[0][j];
                    *out++ = pcm[1][j];
                }
            }
            if (vorbis_synthesis_read(&v->dsp, n)) return OGV_ERROR;
            count += n;
            continue;
        }
        ogg_packet packet;
        int status = next_packet(v, &v->audio, &v->video, &packet);
        if (status == OGV_ERROR) return status;
        if (status != OGV_PACKET) return count ? count : status;
        if (vorbis_synthesis(&v->block, &packet) || vorbis_synthesis_blockin(&v->dsp, &v->block))
            return OGV_ERROR;
    }
    return count;
}

NETDOT2D_API int s2_ogv_rgba(Ogv *v, uint8_t *out, int bytes)
{
    th_ycbcr_buffer planes;
    const th_info *i = &v->info;
    if (!v->have_frame || !out || bytes < (int)(4 * i->pic_width * i->pic_height) ||
        th_decode_ycbcr_out(v->decoder, planes)) return 0;
    unsigned sy = i->pixel_fmt == TH_PF_420;
    unsigned end = i->pic_x + i->pic_width;
    for (unsigned y = i->pic_y; y < i->pic_y + i->pic_height; y++, out += 4 * i->pic_width) {
        const uint8_t *yy = planes[0].data + (ptrdiff_t)y * planes[0].stride;
        const uint8_t *cb = planes[1].data + (ptrdiff_t)(y >> sy) * planes[1].stride;
        const uint8_t *cr = planes[2].data + (ptrdiff_t)(y >> sy) * planes[2].stride;
        if (i->pixel_fmt != TH_PF_444)
            write_subsampled_row(out, yy, cb, cr, i->pic_x, end);
        else
            for (unsigned x = i->pic_x; x < end; x++)
                write_pixel(out + 4 * (x - i->pic_x), yy[x], chroma(cb[x], cr[x]));
    }
    return 1;
}
