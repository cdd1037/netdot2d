#include "../../../src/native/host.h"
#include <stdio.h>

static bool expect_mode(Host *host, int mode) {
    int state[11];
    if (!s2_window_write(host, 2, mode, 0)) {
        fprintf(stderr, "Set mode %d: %s\n", mode, SDL_GetError());
        return false;
    }
    s2_window_read(host, state);
    if (state[8] != mode) {
        fprintf(stderr, "Expected mode %d, got %d\n", mode, state[8]);
        return false;
    }
    printf("Mode %d: %dx%d\n", mode, state[2], state[3]);
    return true;
}

int main(void) {
    if (!SDL_Init(SDL_INIT_VIDEO)) {
        fprintf(stderr, "%s\n", SDL_GetError());
        return 1;
    }
    Host host = {.window = SDL_CreateWindow("Fullscreen mode probe", 320, 200, SDL_WINDOW_RESIZABLE)};
    if (!host.window) {
        fprintf(stderr, "%s\n", SDL_GetError());
        SDL_Quit();
        return 1;
    }
    bool ok = expect_mode(&host, 4) && expect_mode(&host, 3) &&
        expect_mode(&host, 4) && expect_mode(&host, 0);
    int w, h;
    ok = ok && SDL_GetWindowSize(host.window, &w, &h) && w == 320 && h == 200 &&
        !SDL_GetWindowFullscreenMode(host.window);
    SDL_DestroyWindow(host.window);
    SDL_Quit();
    if (ok) puts("PASS exclusive/desktop transitions and restored window size");
    return ok ? 0 : 1;
}
