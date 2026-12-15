// Narrow C ABI: SDL structures and bool layout stay in code built against the SDL headers.
#include "host.h"
#include <stdlib.h>
#include <string.h>

// Bump when changing the ABI incompatibly; adding exports doesn't require a bump.
NETDOT2D_API uint32_t s2_abi_version(void){return 2;}
NETDOT2D_API uint32_t s2_capabilities(void){
    uint32_t features=ND2_LIVE_WINDOW_PUMP;
#if NETDOT2D_AUDIO
    features|=ND2_AUDIO;
#endif
#if NETDOT2D_TEXT
    features|=ND2_TEXT;
#endif
#if NETDOT2D_OGV
    features|=ND2_OGV;
#endif
#if NETDOT2D_SDL_WINDOW_ALPHA
    features|=ND2_VULKAN_WINDOW_ALPHA;
#endif
#if NETDOT2D_SDL_D3D12_ALPHA
    features|=ND2_D3D12_WINDOW_ALPHA;
#endif
#if NETDOT2D_SDL_METAL_ALPHA
    features|=ND2_METAL_WINDOW_ALPHA;
#endif
    return features;
}

NETDOT2D_API const char *s2_error(void){return SDL_GetError();}
NETDOT2D_API const char *s2_driver(Host *h){return SDL_GetGPUDeviceDriver(h->gpu);}
NETDOT2D_API void s2_close(Host *h){
    if(!h)return;
    if(h->gpu){
        if(h->command)s2_abort_frame(h);
        // SDL drains the swapchain when releasing a claimed window. Shared
        // offscreen targets only retire textures and do not need a device wait.
        if(!h->shared_device)SDL_WaitForGPUIdle(h->gpu);
        if(!h->shared_device&&h->sampler)SDL_ReleaseGPUSampler(h->gpu,h->sampler);
        if(!h->shared_device&&h->linear_sampler)SDL_ReleaseGPUSampler(h->gpu,h->linear_sampler);
        if(h->target)SDL_ReleaseGPUTexture(h->gpu,h->target);
        if(h->screen_snapshot)SDL_ReleaseGPUTexture(h->gpu,h->screen_snapshot);
        if(h->clip_group)SDL_ReleaseGPUTexture(h->gpu,h->clip_group);
        for(int i=0;i<2;i++)if(h->screen_mip_samplers[i])SDL_ReleaseGPUSampler(h->gpu,h->screen_mip_samplers[i]);
        for(int i=0;i<2;i++)for(int j=0;j<2;j++)
            if(h->repeating[i][j])SDL_ReleaseGPUSampler(h->gpu,h->repeating[i][j]);
        if(h->claimed)SDL_ReleaseWindowFromGPUDevice(h->gpu,h->window);
        if(!h->shared_device)SDL_DestroyGPUDevice(h->gpu);
    }
    remove_boot_background(h);
    destroy_window(h);
    if(!h->shared_device)SDL_Quit();
    free(h);
}

// Closing a partially initialized window can overwrite SDL's original diagnostic.
static Host *close_failed_host(Host *host){
    char message[512];
    SDL_strlcpy(message,SDL_GetError(),sizeof message);
    s2_close(host);
    SDL_SetError("%s",message);
    return NULL;
}

SDL_GPUTexture *create_canvas_target(SDL_GPUDevice *gpu,int w,int h){
    SDL_GPUTextureCreateInfo t={.type=SDL_GPU_TEXTURETYPE_2D,.format=SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
        .usage=SDL_GPU_TEXTUREUSAGE_COLOR_TARGET|SDL_GPU_TEXTUREUSAGE_SAMPLER,
        .width=w,.height=h,.layer_count_or_depth=1,.num_levels=1};
    return SDL_CreateGPUTexture(gpu,&t);
}
bool present_boot_color(Host *h){
    if(!h->boot_active||h->command)return true;
    uint32_t rgb=h->boot_rgb;
    SDL_GPUCommandBuffer *cmd=SDL_AcquireGPUCommandBuffer(h->gpu);
    if(!cmd)return false;
    SDL_GPUTexture *swap=NULL;
    uint32_t w,h_pixels;
    if(!SDL_WaitAndAcquireGPUSwapchainTexture(cmd,h->window,&swap,&w,&h_pixels)){
        SDL_CancelGPUCommandBuffer(cmd);return false;
    }
    if(!swap){SDL_CancelGPUCommandBuffer(cmd);return true;}
    SDL_GPUColorTargetInfo color={.texture=swap,.load_op=SDL_GPU_LOADOP_CLEAR,.store_op=SDL_GPU_STOREOP_STORE,
        .clear_color={(float)((rgb>>16)&255)/255,(float)((rgb>>8)&255)/255,(float)(rgb&255)/255,1}};
    SDL_GPURenderPass *pass=SDL_BeginGPURenderPass(cmd,&color,1,NULL);
    if(!pass){SDL_SubmitGPUCommandBuffer(cmd);return false;}
    SDL_EndGPURenderPass(pass);
    return SDL_SubmitGPUCommandBuffer(cmd);
}
static Host *open_host(int w,int h,bool live,uint32_t boot_color,SDL_GPUShaderFormat format,const char *driver,const char *title,bool resizable){
    Host *a=calloc(1,sizeof *a);
    if(!a){SDL_OutOfMemory();return NULL;}
    a->width=w;a->height=h;
    SDL_SetHint(SDL_HINT_QUIT_ON_LAST_WINDOW_CLOSE,"0");
    SDL_SetHint(SDL_HINT_IME_IMPLEMENTED_UI,"composition");
    // Like Godot, a mouse press can both activate a window and reach its content.
    if(!SDL_GetHint(SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH))
        SDL_SetHintWithPriority(SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH,"1",SDL_HINT_DEFAULT);
    if(!SDL_Init(SDL_INIT_VIDEO))goto error;
    if(live){
        SDL_WindowFlags flags=SDL_WINDOW_HIGH_PIXEL_DENSITY|SDL_WINDOW_HIDDEN;
        if(resizable)flags|=SDL_WINDOW_RESIZABLE;
        // Create with the game's title and install the OS background before mapping.
        if(!(a->window=SDL_CreateWindow(title,w,h,flags)))goto error;
        a->boot_active=true;a->boot_rgb=boot_color;
        install_boot_background(a,boot_color);
        if(!SDL_ShowWindow(a->window))goto error;
    }
    a->gpu=SDL_CreateGPUDevice(format,false,driver);
    if(!a->gpu)goto error;
    if(a->window){
        if(!SDL_ClaimWindowForGPUDevice(a->gpu,a->window))goto error;
        a->claimed=true;
        if(!present_boot_color(a))goto error;
    }
    if(!(a->target=create_canvas_target(a->gpu,w,h)))goto error;
    SDL_GPUSamplerCreateInfo s={.min_filter=SDL_GPU_FILTER_NEAREST,.mag_filter=SDL_GPU_FILTER_NEAREST,
        .address_mode_u=SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
        .address_mode_v=SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
        .address_mode_w=SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE};
    if(!(a->sampler=SDL_CreateGPUSampler(a->gpu,&s)))goto error;
    s.min_filter=s.mag_filter=SDL_GPU_FILTER_LINEAR;
    if(!(a->linear_sampler=SDL_CreateGPUSampler(a->gpu,&s)))goto error;
    a->epoch=SDL_GetTicks();
    return a;
error:
    return close_failed_host(a);
}
NETDOT2D_API Host *s2_open_root(int w,int h,int live,uint32_t rgb,int backend,const char *title,int resizable){
    switch(backend){
        case 0:return open_host(w,h,live!=0,rgb,SDL_GPU_SHADERFORMAT_SPIRV,"vulkan",title,resizable!=0);
        case 1:return open_host(w,h,live!=0,rgb,SDL_GPU_SHADERFORMAT_DXIL,"direct3d12",title,resizable!=0);
        case 2:return open_host(w,h,live!=0,rgb,SDL_GPU_SHADERFORMAT_MSL,"metal",title,resizable!=0);
        default:SDL_SetError("Unsupported NetDot2D GPU backend");return NULL;
    }
}
static Host *shared_host(Host *root){
    Host *a=calloc(1,sizeof *a);
    if(!a){SDL_OutOfMemory();return NULL;}
    a->shared_device=true;a->gpu=root->gpu;a->epoch=root->epoch;
    a->sampler=root->sampler;a->linear_sampler=root->linear_sampler;
    return a;
}
NETDOT2D_API Host *s2_open_offscreen(Host *root,int w,int h){
    if(!root||!root->gpu){SDL_SetError("Offscreen viewport requires a GPU device");return NULL;}
    Host *a=shared_host(root);
    if(!a)return NULL;
    if(s2_resize(a,w,h))return a;
    return close_failed_host(a);
}
NETDOT2D_API SDL_GPUTexture *s2_target(Host *a){return a->target;}
NETDOT2D_API void s2_clear_rgb(Host *a,float r,float g,float b){a->clear_r=r;a->clear_g=g;a->clear_b=b;}
NETDOT2D_API void s2_target_transparent(Host *a,int transparent){a->transparent_target=transparent!=0;}
static Host *open_child(Host *root,Host *owner,const char *title,int x,int y,int w,int h,int borderless,bool alpha){
    if(!root||!root->window){SDL_SetError("Child window requires a live GPU host");return NULL;}
    Host *a=shared_host(root);
    if(!a)return NULL;
    SDL_PropertiesID props=SDL_CreateProperties();
    if(!props)goto error;
    const char *driver=alpha?SDL_GetGPUDeviceDriver(a->gpu):NULL;
    bool ok=SDL_SetStringProperty(props,SDL_PROP_WINDOW_CREATE_TITLE_STRING,title)&&
        SDL_SetNumberProperty(props,SDL_PROP_WINDOW_CREATE_X_NUMBER,x)&&
        SDL_SetNumberProperty(props,SDL_PROP_WINDOW_CREATE_Y_NUMBER,y)&&
        SDL_SetNumberProperty(props,SDL_PROP_WINDOW_CREATE_WIDTH_NUMBER,w)&&
        SDL_SetNumberProperty(props,SDL_PROP_WINDOW_CREATE_HEIGHT_NUMBER,h)&&
        SDL_SetBooleanProperty(props,SDL_PROP_WINDOW_CREATE_HIDDEN_BOOLEAN,true)&&
        SDL_SetBooleanProperty(props,SDL_PROP_WINDOW_CREATE_RESIZABLE_BOOLEAN,true)&&
        SDL_SetBooleanProperty(props,SDL_PROP_WINDOW_CREATE_HIGH_PIXEL_DENSITY_BOOLEAN,true)&&
        SDL_SetBooleanProperty(props,SDL_PROP_WINDOW_CREATE_BORDERLESS_BOOLEAN,borderless!=0)&&
        (!owner||SDL_SetPointerProperty(props,SDL_PROP_WINDOW_CREATE_PARENT_POINTER,owner->window))&&
        (!alpha||SDL_SetBooleanProperty(props,SDL_PROP_WINDOW_CREATE_TRANSPARENT_BOOLEAN,true));
    if(ok&&alpha&&SDL_strcmp(driver,"vulkan")==0)
        ok=SDL_SetBooleanProperty(props,SDL_PROP_WINDOW_CREATE_VULKAN_BOOLEAN,true);
    if(ok&&alpha&&SDL_strcmp(driver,"direct3d12")==0)
        ok=SDL_SetBooleanProperty(props,"netdot2d.d3d12.alpha",true);
    if(ok)a->window=SDL_CreateWindowWithProperties(props);
    SDL_DestroyProperties(props);
    if(!a->window||!SDL_ClaimWindowForGPUDevice(a->gpu,a->window))goto error;
    a->claimed=true;a->composited_alpha=alpha;
    int pw=0,ph=0;
    if(!SDL_GetWindowSizeInPixels(a->window,&pw,&ph)||!s2_resize(a,pw,ph))goto error;
    return a;
error:
    return close_failed_host(a);
}
NETDOT2D_API Host *s2_open_child(Host *root,Host *owner,const char *title,int x,int y,int w,int h,int borderless){
    return open_child(root,owner,title,x,y,w,h,borderless,false);
}
NETDOT2D_API Host *s2_open_alpha_child(Host *root,Host *owner,const char *title,int x,int y,int w,int h,int borderless){
    if(root){
        const char *driver=SDL_GetGPUDeviceDriver(root->gpu);
        uint32_t capabilities=s2_capabilities();
        bool supported=(SDL_strcmp(driver,"vulkan")==0&&(capabilities&ND2_VULKAN_WINDOW_ALPHA))||
                       (SDL_strcmp(driver,"direct3d12")==0&&(capabilities&ND2_D3D12_WINDOW_ALPHA))||
                       (SDL_strcmp(driver,"metal")==0&&(capabilities&ND2_METAL_WINDOW_ALPHA));
        if(supported){
            Host *a=open_child(root,owner,title,x,y,w,h,borderless,true);
            if(a){
                SDL_LogInfo(SDL_LOG_CATEGORY_APPLICATION,"%s native alpha enabled: %s",
                            SDL_strcmp(driver,"vulkan")==0?"Vulkan":driver,title);
                return a;
            }
            SDL_LogWarn(SDL_LOG_CATEGORY_APPLICATION,"%s native alpha unavailable for %s: %s; using opaque output.",driver,title,SDL_GetError());
        }
    }
    return open_child(root,owner,title,x,y,w,h,borderless,false);
}
NETDOT2D_API int s2_child_relationship(Host *a,Host *owner,int modal){
    SDL_Window *window=a->window,*parent=owner?owner->window:NULL;
    SDL_Window *old_parent=SDL_GetWindowParent(window);
    bool was_modal=(SDL_GetWindowFlags(window)&SDL_WINDOW_MODAL)!=0;
    if(was_modal&&(!modal||parent!=old_parent)){
        if(!SDL_SetWindowModal(window,false))return 0;
        // SDL's X11 backend removes WM_TRANSIENT_FOR when clearing visible
        // modality. Reapply the relationship when it is otherwise unchanged.
        if(parent&&parent==old_parent&&!(SDL_GetWindowFlags(window)&SDL_WINDOW_HIDDEN)&&
           SDL_strcmp(SDL_GetCurrentVideoDriver(),"x11")==0){
            if(!SDL_SetWindowParent(window,NULL)||!SDL_SetWindowParent(window,parent))return 0;
        }
        was_modal=false;
    }
    if(old_parent!=parent&&!SDL_SetWindowParent(window,parent))return 0;
    if(modal&&!was_modal&&!SDL_SetWindowModal(window,true))return 0;
    return 1;
}
NETDOT2D_API int s2_child_visible(Host *a,int visible){return visible?SDL_ShowWindow(a->window):SDL_HideWindow(a->window);}
NETDOT2D_API int s2_child_bordered(Host *a,int bordered){return SDL_SetWindowBordered(a->window,bordered!=0);}
NETDOT2D_API int s2_child_raise(Host *a){return SDL_RaiseWindow(a->window);}

NETDOT2D_API int s2_resize(Host *a,int w,int h){
    if(w<1||h<1)return SDL_SetError("invalid canvas size %dx%d",w,h);
    // Capture and script-created offscreen targets keep their separate size bound.
    // Do not cap native windows below the device/OS size (for example on 5K screens).
    if(!a->window&&(w>4096||h>4096))return SDL_SetError("offscreen canvas exceeds 4096: %dx%d",w,h);
    if(a->width==(uint32_t)w && a->height==(uint32_t)h)return 1;
    // Allocate before retiring the old target. SDL defers texture destruction
    // until the commands that use it finish; other windows need not drain the GPU.
    SDL_GPUTexture *target=create_canvas_target(a->gpu,w,h);
    if(!target)return 0;
    if(a->target)SDL_ReleaseGPUTexture(a->gpu,a->target);
    if(a->screen_snapshot){SDL_ReleaseGPUTexture(a->gpu,a->screen_snapshot);a->screen_snapshot=NULL;}
    a->screen_captured=a->screen_mipped=a->screen_mips_ready=false;
    a->target=target;a->width=w;a->height=h;return 1;
}
