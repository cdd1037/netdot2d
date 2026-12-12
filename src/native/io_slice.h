#ifndef NETDOT2D_IO_SLICE_H
#define NETDOT2D_IO_SLICE_H

#include <SDL3/SDL_error.h>
#include <SDL3/SDL_iostream.h>
#include <limits.h>
#include <stdint.h>
#include <stdlib.h>

// Length -1 denotes the rest of a normal file; a packed entry has an explicit bound.
static inline SDL_IOStream *open_file_slice(const char *path, Sint64 offset, Sint64 length, Sint64 *size)
{
    if (!path || offset < 0 || length < -1) {
        SDL_SetError("Invalid file slice");
        return NULL;
    }
    SDL_IOStream *file = SDL_IOFromFile(path, "rb");
    if (!file) return NULL;
    Sint64 total = SDL_GetIOSize(file);
    if (total < offset || length > total - offset ||
        (offset && SDL_SeekIO(file, offset, SDL_IO_SEEK_SET) != offset)) {
        SDL_CloseIO(file);
        SDL_SetError("File slice is outside the file");
        return NULL;
    }
    *size = length < 0 ? total - offset : length;
    return file;
}

// Read only the decoder's requested range. The caller owns context for the lifetime of the SDL stream.
typedef int32_t (*NetDot2DReadAt)(void *context, Sint64 offset, void *buffer, int32_t count);
typedef struct {
    NetDot2DReadAt read_at;
    void *context;
    Sint64 length, position;
} ReaderSlice;

static inline Sint64 SDLCALL reader_size(void *data)
{
    return ((ReaderSlice *)data)->length;
}

static inline Sint64 SDLCALL reader_seek(void *data, Sint64 offset, SDL_IOWhence whence)
{
    ReaderSlice *s = data;
    Sint64 base;
    switch (whence) {
        case SDL_IO_SEEK_SET: base = 0; break;
        case SDL_IO_SEEK_CUR: base = s->position; break;
        case SDL_IO_SEEK_END: base = s->length; break;
        default: SDL_SetError("Invalid resource seek origin"); return -1;
    }
    if (offset < -base || offset > s->length - base) {
        SDL_SetError("Seek outside packed resource");
        return -1;
    }
    return s->position = base + offset;
}

static inline size_t SDLCALL reader_read(void *data, void *buffer, size_t size, SDL_IOStatus *status)
{
    ReaderSlice *s = data;
    Sint64 remaining = s->length - s->position;
    if (remaining == 0) {
        *status = SDL_IO_STATUS_EOF;
        return 0;
    }
    int32_t count = size > INT32_MAX ? INT32_MAX : (int32_t)size;
    if (remaining < count) count = (int32_t)remaining;
    int32_t n = s->read_at(s->context, s->position, buffer, count);
    if (n < 0 || n > count) {
        *status = SDL_IO_STATUS_ERROR;
        SDL_SetError("Could not read packed resource");
        return 0;
    }
    s->position += n;
    if (n < count || s->position == s->length) *status = SDL_IO_STATUS_EOF;
    return (size_t)n;
}

static inline bool SDLCALL reader_close(void *data)
{
    free(data);
    return true;
}

static inline SDL_IOStream *open_reader_slice(NetDot2DReadAt read_at, void *context, Sint64 length)
{
    if (!read_at || length <= 0) {
        SDL_SetError("Invalid packed resource reader");
        return NULL;
    }
    ReaderSlice *s = malloc(sizeof *s);
    if (!s) { SDL_OutOfMemory(); return NULL; }
    *s = (ReaderSlice){.read_at=read_at, .context=context, .length=length};
    SDL_IOStreamInterface io;
    SDL_INIT_INTERFACE(&io);
    io.size = reader_size;
    io.seek = reader_seek;
    io.read = reader_read;
    io.close = reader_close;
    SDL_IOStream *stream = SDL_OpenIO(&io, s);
    if (!stream) free(s);
    return stream;
}

#endif
