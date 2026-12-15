#ifndef NETDOT2D_HOST_H
#define NETDOT2D_HOST_H

#include "bridge_api.h"
#include <SDL3/SDL.h>
#include <stdint.h>

// Private state shared by the GPU and SDL window/input implementation.
typedef struct {
    SDL_GPUDevice *gpu;
    bool shared_device,transparent_target,composited_alpha;
    float clear_r,clear_g,clear_b;
    SDL_Window *window;
    void *boot_background;
    uint32_t boot_rgb;
    bool boot_active;
    SDL_GPUTexture *target,*screen_snapshot,*clip_group;
    uint32_t clip_width,clip_height,canvas_width,canvas_height;
    SDL_Rect canvas_scissor;
    bool in_clip_group,canvas_scissor_set;
    SDL_GPUSampler *sampler,*linear_sampler,*screen_mip_samplers[2];
    SDL_GPUSampler *repeating[2][2]; /* [repeat/mirror][nearest/linear] */
    uint64_t epoch;
    float canvas_time;
    bool screen_captured,screen_mipped,screen_mips_ready,scissor_set;
    SDL_Rect scissor;
    SDL_GPUCommandBuffer *command;
    SDL_GPURenderPass *pass;
    uint32_t width,height;
    bool claimed,direct;
    SDL_GPUTexture *swap;
    uint32_t swap_width,swap_height;
    SDL_GPUTextureFormat canvas_format;
    SDL_Keymod mods;
    SDL_Cursor *standard_cursor[17],*custom_cursor[17];
    int cursor_shape;
} Host;

// The bit values are part of the public bridge ABI (BridgeContract.cs).
enum NetDot2DCapability {
    ND2_AUDIO = 1u,
    ND2_TEXT = 2u,
    ND2_OGV = 4u,
    ND2_VULKAN_WINDOW_ALPHA = 8u,
    ND2_LIVE_WINDOW_PUMP = 16u,
    ND2_D3D12_WINDOW_ALPHA = 32u,
    ND2_METAL_WINDOW_ALPHA = 64u,
};

SDL_GPUTexture *create_canvas_target(SDL_GPUDevice *gpu,int width,int height);
NETDOT2D_API int s2_resize(Host *host,int width,int height);
NETDOT2D_API void s2_abort_frame(Host *host);
bool present_boot_color(Host *h);
void install_boot_background(Host *h,uint32_t rgb);
void remove_boot_background(Host *h);
void destroy_window(Host *h);
NETDOT2D_API int s2_window_write(Host *h,int operation,int a,int b);
NETDOT2D_API void s2_window_read(Host *h,int *state);

#endif
