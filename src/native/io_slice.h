#ifndef NETDOT2D_IO_SLICE_H
#define NETDOT2D_IO_SLICE_H

#include <SDL3/SDL_error.h>
#include <SDL3/SDL_iostream.h>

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

#endif
