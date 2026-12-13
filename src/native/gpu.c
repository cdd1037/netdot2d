// Narrow C ABI: SDL structures and bool layout stay in code built against the SDL headers.
#include "host.h"
#include <stdlib.h>
#include <string.h>

// Bump when changing the ABI incompatibly; adding exports doesn't require a bump.
NETDOT2D_API uint32_t s2_abi_version(void){return 2;}
NETDOT2D_API uint32_t s2_capabilities(void){
    uint32_t features=16; // Explicit pump and modal resize ticks.
#if NETDOT2D_AUDIO
    features|=1;
#endif
#if NETDOT2D_TEXT
    features|=2;
#endif
#if NETDOT2D_OGV
    features|=4;
#endif
#if NETDOT2D_SDL_WINDOW_ALPHA
    features|=8; // Vulkan native alpha.
#endif
#if NETDOT2D_SDL_D3D12_ALPHA
    features|=32;
#endif
#if NETDOT2D_SDL_METAL_ALPHA
    features|=64;
#endif
    return features;
}

static void restore_canvas_dimensions(Host *a){
    if(!a->in_clip_group)return;
    a->width=a->canvas_width;a->height=a->canvas_height;
    a->scissor=a->canvas_scissor;a->scissor_set=a->canvas_scissor_set;
    a->in_clip_group=false;
}
NETDOT2D_API void s2_abort_frame(Host *a){
    restore_canvas_dimensions(a);
    if(!a->command)return;
    if(a->pass)SDL_EndGPURenderPass(a->pass);
    if(a->swap)SDL_SubmitGPUCommandBuffer(a->command);
    else SDL_CancelGPUCommandBuffer(a->command);
    a->command=NULL;a->pass=NULL;a->swap=NULL;a->direct=false;
}

NETDOT2D_API const char *s2_error(void){return SDL_GetError();}
NETDOT2D_API const char *s2_driver(Host *h){return SDL_GetGPUDeviceDriver(h->gpu);}
NETDOT2D_API void s2_close(Host *h){
    if(!h)return;
    if(h->gpu){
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
static SDL_GPUTexture *create_canvas_target(SDL_GPUDevice *gpu,int w,int h){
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
error: {
    char message[512];SDL_strlcpy(message,SDL_GetError(),sizeof message);
    s2_close(a);SDL_SetError("%s",message);return NULL;
}}
NETDOT2D_API Host *s2_open_root(int w,int h,int live,uint32_t rgb,int backend,const char *title,int resizable){
    switch(backend){
        case 0:return open_host(w,h,live!=0,rgb,SDL_GPU_SHADERFORMAT_SPIRV,"vulkan",title,resizable!=0);
        case 1:return open_host(w,h,live!=0,rgb,SDL_GPU_SHADERFORMAT_DXIL,"direct3d12",title,resizable!=0);
        case 2:return open_host(w,h,live!=0,rgb,SDL_GPU_SHADERFORMAT_MSL,"metal",title,resizable!=0);
        default:SDL_SetError("Unsupported NetDot2D GPU backend");return NULL;
    }
}
NETDOT2D_API int s2_resize(Host *a,int w,int h);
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
    char message[512];SDL_strlcpy(message,SDL_GetError(),sizeof message);
    s2_close(a);SDL_SetError("%s",message);return NULL;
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
error:{
    char message[512];SDL_strlcpy(message,SDL_GetError(),sizeof message);
    s2_close(a);SDL_SetError("%s",message);return NULL;
}}
NETDOT2D_API Host *s2_open_child(Host *root,Host *owner,const char *title,int x,int y,int w,int h,int borderless){
    return open_child(root,owner,title,x,y,w,h,borderless,false);
}
NETDOT2D_API Host *s2_open_alpha_child(Host *root,Host *owner,const char *title,int x,int y,int w,int h,int borderless){
    if(root){
        const char *driver=SDL_GetGPUDeviceDriver(root->gpu);
        uint32_t capabilities=s2_capabilities();
        bool supported=(SDL_strcmp(driver,"vulkan")==0&&(capabilities&8))||
                       (SDL_strcmp(driver,"direct3d12")==0&&(capabilities&32))||
                       (SDL_strcmp(driver,"metal")==0&&(capabilities&64));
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
static bool upload_rgba(Host *a,SDL_GPUTexture *tex,int w,int h,const uint8_t *rgba,bool cycle){
    SDL_GPUTransferBufferCreateInfo info={.usage=SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,.size=4u*w*h};
    SDL_GPUTransferBuffer *buf=SDL_CreateGPUTransferBuffer(a->gpu,&info);
    if(!buf)return false;
    bool ok=false;
    void *p=SDL_MapGPUTransferBuffer(a->gpu,buf,false);
    if(!p)goto done;
    memcpy(p,rgba,info.size);SDL_UnmapGPUTransferBuffer(a->gpu,buf);
    SDL_GPUCommandBuffer *cmd=SDL_AcquireGPUCommandBuffer(a->gpu);
    if(!cmd)goto done;
    SDL_GPUCopyPass *copy=SDL_BeginGPUCopyPass(cmd);
    if(!copy){SDL_CancelGPUCommandBuffer(cmd);goto done;}
    SDL_GPUTextureTransferInfo src={.transfer_buffer=buf,.pixels_per_row=w,.rows_per_layer=h};
    SDL_GPUTextureRegion dst={.texture=tex,.w=w,.h=h,.d=1};
    SDL_UploadToGPUTexture(copy,&src,&dst,cycle);SDL_EndGPUCopyPass(copy);
    ok=SDL_SubmitGPUCommandBuffer(cmd);
done:
    SDL_ReleaseGPUTransferBuffer(a->gpu,buf);
    return ok;
}
NETDOT2D_API SDL_GPUTexture *s2_texture(Host *a,int w,int h,const uint8_t *rgba){
    SDL_GPUTextureCreateInfo t={.type=SDL_GPU_TEXTURETYPE_2D,.format=SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
        .usage=SDL_GPU_TEXTUREUSAGE_SAMPLER,.width=w,.height=h,.layer_count_or_depth=1,.num_levels=1};
    SDL_GPUTexture *tex=SDL_CreateGPUTexture(a->gpu,&t);
    if(!tex)return NULL;
    if(upload_rgba(a,tex,w,h,rgba,false))return tex;
    SDL_ReleaseGPUTexture(a->gpu,tex);return NULL;
}
NETDOT2D_API int s2_update_texture(Host *a,SDL_GPUTexture *tex,int w,int h,const uint8_t *rgba){
    // Full upload; draws already recorded keep the old backing image when SDL cycles it.
    return upload_rgba(a,tex,w,h,rgba,true);
}
NETDOT2D_API void s2_free_texture(Host *a,SDL_GPUTexture *t){SDL_ReleaseGPUTexture(a->gpu,t);}

NETDOT2D_API SDL_GPUGraphicsPipeline *s2_pipeline_v4(Host *a,const uint8_t *v,int vsz,const uint8_t *f,int fsz,int mode,int instanced,int extra,int format){
    if(format!=0&&format!=SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM&&format!=SDL_GPU_TEXTUREFORMAT_B8G8R8A8_UNORM){
        SDL_SetError("unsupported canvas target format");return NULL;
    }
    if(extra<0||extra>4||(instanced&&extra)){SDL_SetError("invalid canvas sampler count");return NULL;}
    const bool stroke=instanced==4,masked=instanced==6,rounded=instanced==5||masked,solid=instanced==2||stroke||rounded;
    SDL_GPUShaderFormat supported=SDL_GetGPUShaderFormats(a->gpu);
    SDL_GPUShaderFormat shader_format=(supported&SDL_GPU_SHADERFORMAT_MSL)?SDL_GPU_SHADERFORMAT_MSL:
        (supported&SDL_GPU_SHADERFORMAT_DXIL)?SDL_GPU_SHADERFORMAT_DXIL:SDL_GPU_SHADERFORMAT_SPIRV;
    bool msl=shader_format==SDL_GPU_SHADERFORMAT_MSL;
    // Keep a NUL terminator in the packed payload, but pass the source byte count.
    SDL_GPUShaderCreateInfo s={.code=v,.code_size=vsz-(msl?1:0),.entrypoint=msl?"nd_vertex":"main",.format=shader_format,
        .stage=SDL_GPU_SHADERSTAGE_VERTEX,.num_uniform_buffers=instanced==3?4:rounded?2:1};
    SDL_GPUShader *vs=SDL_CreateGPUShader(a->gpu,&s);if(!vs)return NULL;
    s.code=f;s.code_size=fsz-(msl?1:0);if(msl)s.entrypoint="nd_fragment";s.stage=SDL_GPU_SHADERSTAGE_FRAGMENT;s.num_samplers=masked?1:solid?0:1+extra;
    s.num_uniform_buffers=(instanced==3||(rounded&&!masked))?0:1;
    SDL_GPUShader *fs=SDL_CreateGPUShader(a->gpu,&s);
    if(!fs){SDL_ReleaseGPUShader(a->gpu,vs);return NULL;}
    SDL_GPUColorTargetDescription color={.format=format?(SDL_GPUTextureFormat)format:SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM};
    color.blend_state.enable_blend=mode!=2;
    color.blend_state.src_color_blendfactor=SDL_GPU_BLENDFACTOR_SRC_ALPHA;
    color.blend_state.dst_color_blendfactor=mode==1?SDL_GPU_BLENDFACTOR_ONE:SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
    color.blend_state.color_blend_op=mode==3?SDL_GPU_BLENDOP_REVERSE_SUBTRACT:SDL_GPU_BLENDOP_ADD;
    if(mode==3)color.blend_state.dst_color_blendfactor=SDL_GPU_BLENDFACTOR_ONE;
    if(mode==4){
        color.blend_state.src_color_blendfactor=SDL_GPU_BLENDFACTOR_DST_COLOR;
        color.blend_state.dst_color_blendfactor=SDL_GPU_BLENDFACTOR_ZERO;
    }
    if(mode==5)color.blend_state.src_color_blendfactor=SDL_GPU_BLENDFACTOR_ONE;
    color.blend_state.src_alpha_blendfactor=SDL_GPU_BLENDFACTOR_ONE;
    color.blend_state.dst_alpha_blendfactor=SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
    color.blend_state.alpha_blend_op=SDL_GPU_BLENDOP_ADD;
    SDL_GPUGraphicsPipelineCreateInfo p={.vertex_shader=vs,.fragment_shader=fs,.primitive_type=stroke?SDL_GPU_PRIMITIVETYPE_LINESTRIP:SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
        .target_info={.color_target_descriptions=&color,.num_color_targets=1}};
    const SDL_GPUVertexBufferDescription instances={.slot=0,.pitch=(rounded?4:8)*sizeof(float),.input_rate=solid?SDL_GPU_VERTEXINPUTRATE_VERTEX:SDL_GPU_VERTEXINPUTRATE_INSTANCE};
    const SDL_GPUVertexAttribute attributes[]={
        {.location=0,.buffer_slot=0,.format=SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4,.offset=0},
        {.location=1,.buffer_slot=0,.format=SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4,.offset=4*sizeof(float)}};
    if(instanced==1||solid)p.vertex_input_state=(SDL_GPUVertexInputState){
        .vertex_buffer_descriptions=&instances,.num_vertex_buffers=1,.vertex_attributes=attributes,.num_vertex_attributes=solid?1:2};
    SDL_GPUGraphicsPipeline *out=SDL_CreateGPUGraphicsPipeline(a->gpu,&p);
    SDL_ReleaseGPUShader(a->gpu,fs);SDL_ReleaseGPUShader(a->gpu,vs);
    return out;
}
NETDOT2D_API SDL_GPUGraphicsPipeline *s2_pipeline_v3(Host *a,const uint8_t *v,int vsz,const uint8_t *f,int fsz,int mode,int instanced,int extra){
    return s2_pipeline_v4(a,v,vsz,f,fsz,mode,instanced,extra,0);
}
NETDOT2D_API SDL_GPUGraphicsPipeline *s2_pipeline_v2(Host *a,const uint8_t *v,int vsz,const uint8_t *f,int fsz,int mode,int instanced){
    return s2_pipeline_v3(a,v,vsz,f,fsz,mode,instanced,0);
}
NETDOT2D_API void s2_free_pipeline(Host *a,SDL_GPUGraphicsPipeline *p){SDL_ReleaseGPUGraphicsPipeline(a->gpu,p);}
static bool begin_canvas_pass(Host *a){
    // Canvas blending produces premultiplied RGB over transparent black.
    const float rgb=a->composited_alpha&&a->transparent_target?0.0f:1.0f;
    SDL_GPUColorTargetInfo target={.texture=a->direct?a->swap:a->target,.clear_color={a->clear_r*rgb,a->clear_g*rgb,a->clear_b*rgb,a->transparent_target?0.0f:1.0f},.load_op=SDL_GPU_LOADOP_CLEAR,.store_op=SDL_GPU_STOREOP_STORE};
    a->screen_captured=false;a->screen_mips_ready=false;a->scissor_set=false;
    a->pass=SDL_BeginGPURenderPass(a->command,&target,1,NULL);
    return a->pass!=NULL;
}
NETDOT2D_API int s2_begin_v2(Host *a,int allow_direct){
    if(!(a->command=SDL_AcquireGPUCommandBuffer(a->gpu)))return 0;
    a->swap=NULL;a->direct=false;a->canvas_format=SDL_GPU_TEXTUREFORMAT_INVALID;
    if(allow_direct&&a->window&&!a->shared_device&&!a->transparent_target){
        SDL_GPUTextureFormat fmt=SDL_GetGPUSwapchainTextureFormat(a->gpu,a->window);
        if(fmt==SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM||fmt==SDL_GPU_TEXTUREFORMAT_B8G8R8A8_UNORM){
            if(!SDL_WaitAndAcquireGPUSwapchainTexture(a->command,a->window,&a->swap,&a->swap_width,&a->swap_height)){
                s2_abort_frame(a);return 0;
            }
            if(a->swap&&a->swap_width==a->width&&a->swap_height==a->height){
                a->direct=true;a->canvas_format=fmt;
            }
        }
    }
    a->canvas_time=(float)((SDL_GetTicks()-a->epoch)%3600000)*0.001f;
    if(begin_canvas_pass(a))return 1;
    s2_abort_frame(a);return 0;
}
NETDOT2D_API int s2_begin(Host *a){return s2_begin_v2(a,0);}
NETDOT2D_API int s2_canvas_format(Host *a){return a->direct?(int)a->canvas_format:0;}
NETDOT2D_API int s2_resume_offscreen(Host *a){
    if(!a->direct||!a->pass)return SDL_SetError("no direct canvas to restart");
    SDL_EndGPURenderPass(a->pass);a->pass=NULL;a->direct=false;
    return begin_canvas_pass(a);
}
NETDOT2D_API void s2_scissor(Host *a,int x,int y,int w,int h){
    const SDL_Rect clip={x,y,w,h};
    a->scissor=clip;a->scissor_set=true;
    SDL_SetGPUScissor(a->pass,&clip);
}
// Copying or generating mipmaps breaks the draw pass, but must keep pixels and clipping.
static bool resume_canvas(Host *a){
    SDL_GPUColorTargetInfo target={.texture=a->direct?a->swap:a->target,.load_op=SDL_GPU_LOADOP_LOAD,.store_op=SDL_GPU_STOREOP_STORE};
    a->pass=SDL_BeginGPURenderPass(a->command,&target,1,NULL);
    if(!a->pass)return false;
    if(a->scissor_set)SDL_SetGPUScissor(a->pass,&a->scissor);
    return true;
}
NETDOT2D_API int s2_clip_group_begin(Host *a,uint32_t w,uint32_t h){
    if(!a->pass||a->in_clip_group||!w||!h||w>a->width||h>a->height)
        return SDL_SetError("invalid canvas clip group");
    if(!a->clip_group||w>a->clip_width||h>a->clip_height){
        uint32_t alloc_w=SDL_max(w,a->clip_width),alloc_h=SDL_max(h,a->clip_height);
        if((uint64_t)alloc_w*alloc_h>4*1024*1024){alloc_w=w;alloc_h=h;}
        SDL_GPUTexture *texture=create_canvas_target(a->gpu,alloc_w,alloc_h);
        if(!texture)return 0;
        if(a->clip_group)SDL_ReleaseGPUTexture(a->gpu,a->clip_group);
        a->clip_group=texture;a->clip_width=alloc_w;a->clip_height=alloc_h;
    }
    SDL_EndGPURenderPass(a->pass);
    a->canvas_width=a->width;a->canvas_height=a->height;
    a->canvas_scissor=a->scissor;a->canvas_scissor_set=a->scissor_set;
    a->width=w;a->height=h;a->scissor_set=false;a->in_clip_group=true;
    SDL_GPUColorTargetInfo target={.texture=a->clip_group,.clear_color={0,0,0,0},
        .load_op=SDL_GPU_LOADOP_CLEAR,.store_op=SDL_GPU_STOREOP_STORE};
    a->pass=SDL_BeginGPURenderPass(a->command,&target,1,NULL);
    if(!a->pass)return 0;
    // Reused storage may be larger than this group. The projection maps into this viewport.
    SDL_GPUViewport viewport={.w=w,.h=h,.max_depth=1.f};
    SDL_SetGPUViewport(a->pass,&viewport);
    return 1;
}
NETDOT2D_API int s2_clip_group_end(Host *a){
    if(!a->in_clip_group||!a->pass)return SDL_SetError("no active canvas clip group");
    SDL_EndGPURenderPass(a->pass);
    restore_canvas_dimensions(a);
    return resume_canvas(a);
}
static void copy_texture(Host *a,SDL_GPUTexture *src,SDL_GPUTexture *dst,int x,int y,int w,int h){
    SDL_GPUCopyPass *copy=SDL_BeginGPUCopyPass(a->command);
    SDL_GPUTextureLocation source={.texture=src,.x=x,.y=y},target={.texture=dst,.x=x,.y=y};
    // A partial explicit copy leaves the rest of the snapshot untouched.
    bool full=x==0&&y==0&&(uint32_t)w==a->width&&(uint32_t)h==a->height;
    SDL_CopyGPUTextureToTexture(copy,&source,&target,w,h,1,full);
    SDL_EndGPUCopyPass(copy);
}
static bool screen_snapshot_texture(Host *a,bool mipmaps){
    if(a->screen_snapshot&&(!mipmaps||a->screen_mipped))return true;
    uint32_t levels=1;
    if(mipmaps)for(uint32_t size=SDL_max(a->width,a->height);size>1;size>>=1)levels++;
    SDL_GPUTextureCreateInfo spec={.type=SDL_GPU_TEXTURETYPE_2D,.format=SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
        .usage=SDL_GPU_TEXTUREUSAGE_SAMPLER|(mipmaps?SDL_GPU_TEXTUREUSAGE_COLOR_TARGET:0),
        .width=a->width,.height=a->height,.layer_count_or_depth=1,.num_levels=levels};
    SDL_GPUTexture *texture=SDL_CreateGPUTexture(a->gpu,&spec);
    if(!texture)return false;
    SDL_GPUTexture *old=a->screen_snapshot;
    a->screen_snapshot=texture;a->screen_mipped=mipmaps;
    if(old&&a->screen_captured){
        // A later mipmap reader must see the same copy (not a newer frame).
        SDL_EndGPURenderPass(a->pass);
        copy_texture(a,old,texture,0,0,a->width,a->height);
        SDL_ReleaseGPUTexture(a->gpu,old);
        return resume_canvas(a);
    }
    if(old)SDL_ReleaseGPUTexture(a->gpu,old);
    return true;
}
NETDOT2D_API int s2_copy_screen(Host *a,int x,int y,int w,int h,int full){
    if(a->in_clip_group)return SDL_SetError("screen copy within a clip group");
    if(a->direct)return SDL_SetError("a swapchain image cannot be copied");
    if(full){x=0;y=0;w=a->width;h=a->height;}
    if(w<=0||h<=0)return 1;
    if(x<0||y<0||w>(int)a->width-x||h>(int)a->height-y)
        return SDL_SetError("Screen copy exceeds viewport");
    if(!screen_snapshot_texture(a,false))return 0;
    SDL_EndGPURenderPass(a->pass);
    copy_texture(a,a->target,a->screen_snapshot,x,y,w,h);
    a->screen_captured=true;a->screen_mips_ready=false;
    return resume_canvas(a);
}
// Without an explicit copy, the first screen reader copies the current view.
NETDOT2D_API SDL_GPUTexture *s2_screen_texture(Host *a,int mip_filter){
    if(a->in_clip_group||a->direct){SDL_SetError("current canvas cannot be sampled");return NULL;}
    if(!screen_snapshot_texture(a,mip_filter!=0))return NULL;
    if(!a->screen_captured&&!s2_copy_screen(a,0,0,0,0,1))return NULL;
    if(mip_filter){
        int linear=mip_filter==2;
        if(!a->screen_mip_samplers[linear]){
            SDL_GPUFilter filter=linear?SDL_GPU_FILTER_LINEAR:SDL_GPU_FILTER_NEAREST;
            SDL_GPUSamplerCreateInfo spec={.min_filter=filter,.mag_filter=filter,
                .mipmap_mode=linear?SDL_GPU_SAMPLERMIPMAPMODE_LINEAR:SDL_GPU_SAMPLERMIPMAPMODE_NEAREST,
                .address_mode_u=SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,.address_mode_v=SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
                .address_mode_w=SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,.max_lod=16};
            if(!(a->screen_mip_samplers[linear]=SDL_CreateGPUSampler(a->gpu,&spec)))return NULL;
        }
        if(!a->screen_mips_ready){
            if(a->width>1||a->height>1){
                SDL_EndGPURenderPass(a->pass);
                SDL_GenerateMipmapsForGPUTexture(a->command,a->screen_snapshot);
                if(!resume_canvas(a))return NULL;
            }
            a->screen_mips_ready=true;
        }
    }
    return a->screen_snapshot;
}
static SDL_GPUSampler *canvas_sampler(Host *a,int repeat,int linear){
    if(repeat!=2&&repeat!=3)return linear?a->linear_sampler:a->sampler;
    SDL_GPUSampler **handle=&a->repeating[repeat-2][linear?1:0];
    if(!*handle){
        SDL_GPUFilter filter=linear?SDL_GPU_FILTER_LINEAR:SDL_GPU_FILTER_NEAREST;
        SDL_GPUSamplerAddressMode wrap=repeat==2?SDL_GPU_SAMPLERADDRESSMODE_REPEAT:SDL_GPU_SAMPLERADDRESSMODE_MIRRORED_REPEAT;
        SDL_GPUSamplerCreateInfo info={.min_filter=filter,.mag_filter=filter,
            .address_mode_u=wrap,.address_mode_v=wrap,.address_mode_w=wrap};
        *handle=SDL_CreateGPUSampler(a->gpu,&info);
    }
    return *handle;
}
static void draw_region(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine,const float *uv,const float *clip,int linear,int vectors,SDL_GPUTexture *const *extra,int count,unsigned linear_bits,SDL_GPUSampler *primary,int builtin){
    const float full[]={0,0,1,1}, no_clip[]={1,1,-1,-1};
    if(!uv)uv=full;
    if(!clip)clip=no_clip;
    float geo[52]={rect[0],rect[1],rect[2],rect[3],a->width,a->height,affine[4],affine[5],paint[4],paint[5],paint[6],paint[7],affine[0],affine[1],affine[2],affine[3],uv[0],uv[1],uv[2],uv[3]};
    float fragment[40]={paint[0],paint[1],paint[2],paint[3],paint[4],paint[5],paint[6],paint[7],clip[0],clip[1],clip[2],clip[3]};
    if(vectors){
        memcpy(geo+20,paint+8,24*sizeof(float));
        memcpy(fragment+12,paint+8,24*sizeof(float));
    }
    if(builtin){
        geo[44]=fragment[36]=a->canvas_time;
        fragment[37]=1.0f/a->width;fragment[38]=1.0f/a->height;
        memcpy(geo+48,paint,4*sizeof(float));
    }
    SDL_GPUTextureSamplerBinding bindings[5]={{.texture=t,.sampler=primary?primary:(linear?a->linear_sampler:a->sampler)}};
    for(int i=0;i<count;i++){
        bool linear_extra=(linear_bits&(1u<<i))!=0;
        SDL_GPUSampler *sampler=(linear_bits&(1u<<(8+i)))?a->screen_mip_samplers[linear_extra]:
            (linear_extra?a->linear_sampler:a->sampler);
        bindings[i+1]=(SDL_GPUTextureSamplerBinding){.texture=extra[i],.sampler=sampler};
    }
    SDL_BindGPUGraphicsPipeline(a->pass,p);SDL_BindGPUFragmentSamplers(a->pass,0,bindings,1+count);
    SDL_PushGPUVertexUniformData(a->command,0,geo,(builtin?52:vectors?44:20)*sizeof(float));
    SDL_PushGPUFragmentUniformData(a->command,0,fragment,(builtin?40:vectors?36:12)*sizeof(float));
    SDL_DrawGPUPrimitives(a->pass,6,1,0,0);
}
NETDOT2D_API void s2_draw_region(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine,const float *uv,const float *clip,int linear){
    draw_region(a,p,t,rect,paint,affine,uv,clip,linear,0,NULL,0,0,NULL,0);
}
NETDOT2D_API void s2_draw_vectors(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine,const float *uv,const float *clip,int linear){
    draw_region(a,p,t,rect,paint,affine,uv,clip,linear,1,NULL,0,0,NULL,0);
}
NETDOT2D_API void s2_draw_samplers(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine,const float *uv,const float *clip,int linear,int vectors,SDL_GPUTexture *const *extra,int count,unsigned linear_bits){
    if(count<1||count>4)return;
    draw_region(a,p,t,rect,paint,affine,uv,clip,linear,vectors,extra,count,linear_bits,NULL,0);
}
NETDOT2D_API int s2_draw_canvas_v2(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine,const float *uv,const float *clip,int linear,int vectors,SDL_GPUTexture *const *extra,int count,unsigned linear_bits,int repeat){
    if(count<0||count>4)return 0;
    SDL_GPUSampler *primary=canvas_sampler(a,repeat,linear);
    if(!primary)return 0;
    draw_region(a,p,t,rect,paint,affine,uv,clip,linear,vectors,extra,count,linear_bits,primary,1);
    return 1;
}
NETDOT2D_API void s2_draw_affine(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine){
    const float uv[]={0,0,1,1};
    const float clip[]={1,1,-1,-1};
    s2_draw_region(a,p,t,rect,paint,affine,uv,clip,0);
}
NETDOT2D_API int s2_draw_quad_batch(Host *a,SDL_GPUGraphicsPipeline *pipeline,SDL_GPUTexture *texture,
    const float *quads,int count,int linear,int repeat){
    enum { banks=4, per_bank=42, quad_words=24 };
    if(count<=0||count>banks*per_bank)return SDL_SetError("invalid canvas batch size");
    SDL_GPUSampler *sampler=canvas_sampler(a,repeat,linear);
    if(!sampler)return 0;
    SDL_GPUTextureSamplerBinding image={.texture=texture,.sampler=sampler};
    SDL_BindGPUGraphicsPipeline(a->pass,pipeline);
    SDL_BindGPUFragmentSamplers(a->pass,0,&image,1);
    float data[4+per_bank*quad_words]={(float)a->width,(float)a->height,0,0};
    int left=count;
    for(unsigned i=0;i<banks;i++){
        int items=SDL_min(left,per_bank);
        if(items)memcpy(data+4,quads,items*quad_words*sizeof(float));
        SDL_PushGPUVertexUniformData(a->command,i,data,(4+items*quad_words)*sizeof(float));
        quads+=items*quad_words;
        left-=items;
    }
    SDL_DrawGPUPrimitives(a->pass,6,count,0,0);
    return 1;
}

static SDL_GPUBuffer *upload_geometry(Host *a,const void *first,uint32_t prefix,
      const void *second,uint32_t suffix,SDL_GPUBufferUsageFlags usage){
    const uint32_t size=prefix+suffix;
    SDL_GPUBufferCreateInfo info={.usage=usage,.size=size};
    SDL_GPUBuffer *buffer=SDL_CreateGPUBuffer(a->gpu,&info);
    if(!buffer)return NULL;
    SDL_GPUTransferBufferCreateInfo upload={.usage=SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,.size=size};
    SDL_GPUTransferBuffer *staging=SDL_CreateGPUTransferBuffer(a->gpu,&upload);
    if(!staging)goto fail;
    void *data=SDL_MapGPUTransferBuffer(a->gpu,staging,false);
    if(!data)goto fail;
    memcpy(data,first,prefix);
    if(suffix)memcpy((char *)data+prefix,second,suffix);
    SDL_UnmapGPUTransferBuffer(a->gpu,staging);
    SDL_GPUCommandBuffer *cmd=SDL_AcquireGPUCommandBuffer(a->gpu);
    if(!cmd)goto fail;
    SDL_GPUCopyPass *copy=SDL_BeginGPUCopyPass(cmd);
    SDL_GPUTransferBufferLocation src={.transfer_buffer=staging,.offset=0};
    SDL_GPUBufferRegion dst={.buffer=buffer,.offset=0,.size=size};
    SDL_UploadToGPUBuffer(copy,&src,&dst,false);SDL_EndGPUCopyPass(copy);
    if(!SDL_SubmitGPUCommandBuffer(cmd))goto fail;
    SDL_ReleaseGPUTransferBuffer(a->gpu,staging);return buffer;
fail:
    if(staging)SDL_ReleaseGPUTransferBuffer(a->gpu,staging);
    SDL_ReleaseGPUBuffer(a->gpu,buffer);return NULL;
}
NETDOT2D_API SDL_GPUBuffer *s2_tiles(Host *a,const float *instances,int count){
    return upload_geometry(a,instances,8u*sizeof(float)*count,NULL,0,SDL_GPU_BUFFERUSAGE_VERTEX);
}
NETDOT2D_API SDL_GPUBuffer *s2_rounded_buffer(Host *a,const float *vertices,int count,const uint16_t *indices,int elements){
    return upload_geometry(a,vertices,4u*sizeof(float)*count,indices,sizeof(uint16_t)*elements,
        SDL_GPU_BUFFERUSAGE_VERTEX|SDL_GPU_BUFFERUSAGE_INDEX);
}
NETDOT2D_API void s2_free_tiles(Host *a,SDL_GPUBuffer *buffer){SDL_ReleaseGPUBuffer(a->gpu,buffer);}
NETDOT2D_API void s2_draw_tiles_v2(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *texture,SDL_GPUBuffer *buffer,int start,int count,const float *affine,const float *tint){
    const float geo[]={a->width,a->height,affine[4],affine[5],affine[0],affine[1],affine[2],affine[3]};
    const float paint[]={tint[0],tint[1],tint[2],tint[3],0,0,0,0,1,1,-1,-1};
    SDL_GPUTextureSamplerBinding sampler={.texture=texture,.sampler=a->sampler};
    SDL_GPUBufferBinding tiles={.buffer=buffer,.offset=8u*sizeof(float)*start};
    SDL_BindGPUGraphicsPipeline(a->pass,p);
    SDL_BindGPUFragmentSamplers(a->pass,0,&sampler,1);
    SDL_BindGPUVertexBuffers(a->pass,0,&tiles,1);
    SDL_PushGPUVertexUniformData(a->command,0,geo,sizeof geo);
    SDL_PushGPUFragmentUniformData(a->command,0,paint,sizeof paint);
    SDL_DrawGPUPrimitives(a->pass,6,count,0,0);
}
NETDOT2D_API void s2_draw_solid(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUBuffer *buffer,int start,int count,const float *affine,const float *tint){
    const float geo[]={a->width,a->height,affine[4],affine[5],affine[0],affine[1],affine[2],affine[3]};
    SDL_GPUBufferBinding binding={.buffer=buffer,.offset=8u*sizeof(float)*start};
    SDL_BindGPUGraphicsPipeline(a->pass,p);SDL_BindGPUVertexBuffers(a->pass,0,&binding,1);
    SDL_PushGPUVertexUniformData(a->command,0,geo,sizeof geo);
    SDL_PushGPUFragmentUniformData(a->command,0,tint,4*sizeof(float));
    SDL_DrawGPUPrimitives(a->pass,count,1,0,0);
}
NETDOT2D_API void s2_draw_rounded(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUBuffer *mesh,int vertices,int elements,
      int count,const float *basis,const float *origins,const float *colors){
    if(count<1||count>64)return;
    float geo[8+64*4]={a->width,a->height,0,0,basis[0],basis[1],basis[2],basis[3]};
    for(int i=0;i<count;i++){geo[8+i*4]=origins[i*2];geo[9+i*4]=origins[i*2+1];}
    SDL_GPUBufferBinding binding={.buffer=mesh,.offset=0};
    SDL_BindGPUGraphicsPipeline(a->pass,p);SDL_BindGPUVertexBuffers(a->pass,0,&binding,1);
    SDL_PushGPUVertexUniformData(a->command,0,geo,sizeof geo);
    SDL_PushGPUVertexUniformData(a->command,1,colors,8*sizeof(float));
    SDL_GPUBufferBinding indices={.buffer=mesh,.offset=4u*sizeof(float)*vertices};
    SDL_BindGPUIndexBuffer(a->pass,&indices,SDL_GPU_INDEXELEMENTSIZE_16BIT);
    SDL_DrawGPUIndexedPrimitives(a->pass,elements,count,0,0,0);
}
NETDOT2D_API void s2_draw_rounded_mask(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUBuffer *mesh,int vertices,int elements,
        const float *basis,const float *origins,const float *colors,int x,int y,int w,int h){
    const int bounds[4]={x,y,w,h};
    SDL_GPUTextureSamplerBinding source={.texture=a->clip_group,.sampler=a->sampler};
    SDL_BindGPUFragmentSamplers(a->pass,0,&source,1);
    SDL_PushGPUFragmentUniformData(a->command,0,bounds,sizeof bounds);
    s2_draw_rounded(a,p,mesh,vertices,elements,1,basis,origins,colors);
}
// Takes ownership of the command buffer and waits only for its submitted copy.
static int download_rgba(Host *a,SDL_GPUCommandBuffer *cmd,SDL_GPUTexture *texture,uint32_t w,uint32_t h,uint8_t *rgba){
    SDL_GPUTransferBufferCreateInfo info={.usage=SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD,.size=4u*w*h};
    SDL_GPUTransferBuffer *buf=SDL_CreateGPUTransferBuffer(a->gpu,&info);
    if(!buf){SDL_CancelGPUCommandBuffer(cmd);return 0;}
    SDL_GPUCopyPass *copy=SDL_BeginGPUCopyPass(cmd);
    SDL_GPUTextureRegion src={.texture=texture,.w=w,.h=h,.d=1};
    SDL_GPUTextureTransferInfo dst={.transfer_buffer=buf,.pixels_per_row=w,.rows_per_layer=h};
    SDL_DownloadFromGPUTexture(copy,&src,&dst);SDL_EndGPUCopyPass(copy);
    SDL_GPUFence *fence=SDL_SubmitGPUCommandBufferAndAcquireFence(cmd);
    int ok=fence && SDL_WaitForGPUFences(a->gpu,true,&fence,1);
    if(ok){
        const void *p=SDL_MapGPUTransferBuffer(a->gpu,buf,false);
        if(p){memcpy(rgba,p,info.size);SDL_UnmapGPUTransferBuffer(a->gpu,buf);}
        else ok=0;
    }
    if(fence)SDL_ReleaseGPUFence(a->gpu,fence);
    SDL_ReleaseGPUTransferBuffer(a->gpu,buf);
    return ok;
}
NETDOT2D_API int s2_read_texture_rgba(Host *a,SDL_GPUTexture *texture,int w,int h,uint8_t *rgba){
    // A loaded texture's upload has already been submitted. Do not disturb
    // any in-progress canvas command buffer to read that immutable texture.
    SDL_GPUCommandBuffer *cmd=SDL_AcquireGPUCommandBuffer(a->gpu);
    return cmd?download_rgba(a,cmd,texture,w,h,rgba):0;
}
static int end_canvas(Host *a,uint8_t *rgba){
    SDL_EndGPURenderPass(a->pass);a->pass=NULL;
    if(rgba){
        if(a->swap){
            SDL_SubmitGPUCommandBuffer(a->command);
            return SDL_SetError("a swapchain image cannot be read back");
        }
        return download_rgba(a,a->command,a->target,a->width,a->height,rgba);
    }
    bool presenting=a->direct&&a->swap;
    if(a->window&&!a->direct){
        SDL_GPUTexture *swap=a->swap;uint32_t w=a->swap_width,h=a->swap_height;
        if(!swap&&!SDL_WaitAndAcquireGPUSwapchainTexture(a->command,a->window,&swap,&w,&h)){
            SDL_CancelGPUCommandBuffer(a->command);return 0;
        }
        if(swap){
            SDL_GPUBlitInfo b={.source={.texture=a->target,.w=a->width,.h=a->height},.destination={.texture=swap,.w=w,.h=h},
                .load_op=SDL_GPU_LOADOP_DONT_CARE,.filter=SDL_GPU_FILTER_NEAREST};
            SDL_BlitGPUTexture(a->command,&b);
            presenting=true;
        }
    }
    bool submitted=SDL_SubmitGPUCommandBuffer(a->command);
    if(submitted&&presenting&&a->boot_active){
        a->boot_active=false;
        remove_boot_background(a);
    }
    return submitted;
}
NETDOT2D_API int s2_end(Host *a,uint8_t *rgba){
    int ok=end_canvas(a,rgba);
    a->command=NULL;a->pass=NULL;a->swap=NULL;a->direct=false;
    return ok;
}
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
