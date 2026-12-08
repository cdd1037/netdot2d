// Narrow C ABI: SDL structures and bool layout stay in code built against the SDL headers.
#include <SDL3/SDL.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

typedef struct {
    SDL_GPUDevice *gpu;
    bool shared_device,transparent_target;
    SDL_Window *window;
    SDL_GPUTexture *target,*screen_snapshot;
    SDL_GPUSampler *sampler,*linear_sampler,*screen_mip_samplers[2];
    SDL_GPUSampler *repeating[2][2]; /* [repeat/mirror][nearest/linear] */
    uint64_t epoch;
    float canvas_time;
    bool screen_captured,screen_mipped,screen_mips_ready,scissor_set;
    SDL_Rect scissor;
    SDL_GPUCommandBuffer *command;
    SDL_GPURenderPass *pass;
    uint32_t width,height;
    bool claimed;
    SDL_Keymod mods;
    SDL_Cursor *standard_cursor[17],*custom_cursor[17];
    int cursor_shape;
} Host;

int s2_open_file_dialog(Host *h,SDL_DialogFileCallback callback,void *userdata,const char *title,
        const char *directory,int folder,int multiple,const SDL_DialogFileFilter *filters,int count){
    if(!h||!h->window||!callback)return 0;
    SDL_PropertiesID props=SDL_CreateProperties();
    if(!props)return 0;
    bool ok=SDL_SetPointerProperty(props,SDL_PROP_FILE_DIALOG_WINDOW_POINTER,h->window)&&
        SDL_SetBooleanProperty(props,SDL_PROP_FILE_DIALOG_MANY_BOOLEAN,multiple!=0)&&
        (!title||!*title||SDL_SetStringProperty(props,SDL_PROP_FILE_DIALOG_TITLE_STRING,title))&&
        (!directory||!*directory||SDL_SetStringProperty(props,SDL_PROP_FILE_DIALOG_LOCATION_STRING,directory))&&
        (count==0||(SDL_SetPointerProperty(props,SDL_PROP_FILE_DIALOG_FILTERS_POINTER,(void *)filters)&&
                     SDL_SetNumberProperty(props,SDL_PROP_FILE_DIALOG_NFILTERS_NUMBER,count)));
    if(ok)SDL_ShowFileDialogWithProperties(folder?SDL_FILEDIALOG_OPENFOLDER:SDL_FILEDIALOG_OPENFILE,callback,userdata,props);
    SDL_DestroyProperties(props);
    return ok?1:0;
}

static bool apply_cursor(Host *h,int shape){
    const SDL_SystemCursor mapping[]={
        SDL_SYSTEM_CURSOR_DEFAULT,SDL_SYSTEM_CURSOR_TEXT,SDL_SYSTEM_CURSOR_POINTER,SDL_SYSTEM_CURSOR_CROSSHAIR,
        SDL_SYSTEM_CURSOR_WAIT,SDL_SYSTEM_CURSOR_PROGRESS,SDL_SYSTEM_CURSOR_MOVE,SDL_SYSTEM_CURSOR_POINTER,
        SDL_SYSTEM_CURSOR_NOT_ALLOWED,SDL_SYSTEM_CURSOR_NS_RESIZE,SDL_SYSTEM_CURSOR_EW_RESIZE,
        SDL_SYSTEM_CURSOR_NWSE_RESIZE,SDL_SYSTEM_CURSOR_NESW_RESIZE,SDL_SYSTEM_CURSOR_MOVE,
        SDL_SYSTEM_CURSOR_NS_RESIZE,SDL_SYSTEM_CURSOR_EW_RESIZE,SDL_SYSTEM_CURSOR_DEFAULT
    };
    SDL_Cursor *cursor=h->custom_cursor[shape];
    if(!cursor&&shape!=0){
        cursor=h->standard_cursor[shape];
        if(!cursor)h->standard_cursor[shape]=cursor=SDL_CreateSystemCursor(mapping[shape]);
    }
    return SDL_SetCursor(cursor?cursor:SDL_GetDefaultCursor());
}
int s2_cursor_shape(Host *h,int shape){
    if(!h||!h->window||shape<0||shape>=17)return 0;
    if(!apply_cursor(h,shape))return 0;
    h->cursor_shape=shape;
    return 1;
}
int s2_cursor_texture(Host *h,int shape,const uint8_t *pixels,int w,int ht,int x,int y){
    if(!h||!h->window||shape<0||shape>=17)return 0;
    SDL_Cursor *cursor=NULL;
    if(pixels){
        if(w<1||w>256||ht<1||ht>256||x<0||x>=w||y<0||y>=ht)return 0;
        SDL_Surface *surface=SDL_CreateSurfaceFrom(w,ht,SDL_PIXELFORMAT_RGBA32,(void *)pixels,w*4);
        if(!surface)return 0;
        cursor=SDL_CreateColorCursor(surface,x,y);
        SDL_DestroySurface(surface);
        if(!cursor)return 0;
    }
    SDL_Cursor *old=h->custom_cursor[shape];
    h->custom_cursor[shape]=cursor;
    if(shape==h->cursor_shape&&!apply_cursor(h,shape)){
        h->custom_cursor[shape]=old;
        if(cursor)SDL_DestroyCursor(cursor);
        return 0;
    }
    if(old)SDL_DestroyCursor(old);
    return 1;
}
const char *s2_error(void){return SDL_GetError();}
const char *s2_driver(Host *h){return SDL_GetGPUDeviceDriver(h->gpu);}
void s2_close(Host *h){
    if(!h)return;
    if(h->gpu){
        SDL_WaitForGPUIdle(h->gpu);
        if(!h->shared_device&&h->sampler)SDL_ReleaseGPUSampler(h->gpu,h->sampler);
        if(!h->shared_device&&h->linear_sampler)SDL_ReleaseGPUSampler(h->gpu,h->linear_sampler);
        if(h->target)SDL_ReleaseGPUTexture(h->gpu,h->target);
        if(h->screen_snapshot)SDL_ReleaseGPUTexture(h->gpu,h->screen_snapshot);
        for(int i=0;i<2;i++)if(h->screen_mip_samplers[i])SDL_ReleaseGPUSampler(h->gpu,h->screen_mip_samplers[i]);
        for(int i=0;i<2;i++)for(int j=0;j<2;j++)
            if(h->repeating[i][j])SDL_ReleaseGPUSampler(h->gpu,h->repeating[i][j]);
        if(h->claimed)SDL_ReleaseWindowFromGPUDevice(h->gpu,h->window);
        if(!h->shared_device)SDL_DestroyGPUDevice(h->gpu);
    }
    if(h->window){
        SDL_SetCursor(SDL_GetDefaultCursor());
        for(int i=0;i<17;i++){
            if(h->standard_cursor[i])SDL_DestroyCursor(h->standard_cursor[i]);
            if(h->custom_cursor[i])SDL_DestroyCursor(h->custom_cursor[i]);
        }
    }
    if(h->window)SDL_DestroyWindow(h->window);
    if(!h->shared_device)SDL_Quit();
    free(h);
}
Host *s2_open(int w,int h,int live){
    Host *a=calloc(1,sizeof *a);
    if(!a){SDL_OutOfMemory();return NULL;}
    a->width=w;a->height=h;
    SDL_SetHint(SDL_HINT_QUIT_ON_LAST_WINDOW_CLOSE,"0");
    SDL_SetHint(SDL_HINT_IME_IMPLEMENTED_UI,"composition");
    if(!SDL_Init(SDL_INIT_VIDEO))goto error;
    if(live && !(a->window=SDL_CreateWindow("NetDot2D SDL3 GPU",w,h,SDL_WINDOW_RESIZABLE|SDL_WINDOW_HIGH_PIXEL_DENSITY)))goto error;
    a->gpu=SDL_CreateGPUDevice(SDL_GPU_SHADERFORMAT_SPIRV,false,"vulkan");
    if(!a->gpu)goto error;
    if(a->window){
        if(!SDL_ClaimWindowForGPUDevice(a->gpu,a->window))goto error;
        a->claimed=true;
    }
    SDL_GPUTextureCreateInfo t={.type=SDL_GPU_TEXTURETYPE_2D,.format=SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
        .usage=SDL_GPU_TEXTUREUSAGE_COLOR_TARGET|SDL_GPU_TEXTUREUSAGE_SAMPLER,
        .width=w,.height=h,.layer_count_or_depth=1,.num_levels=1};
    if(!(a->target=SDL_CreateGPUTexture(a->gpu,&t)))goto error;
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
int s2_resize(Host *a,int w,int h);
static Host *shared_host(Host *root){
    Host *a=calloc(1,sizeof *a);
    if(!a){SDL_OutOfMemory();return NULL;}
    a->shared_device=true;a->gpu=root->gpu;a->epoch=root->epoch;
    a->sampler=root->sampler;a->linear_sampler=root->linear_sampler;
    return a;
}
Host *s2_open_offscreen(Host *root,int w,int h){
    if(!root||!root->gpu){SDL_SetError("Offscreen viewport requires a GPU device");return NULL;}
    Host *a=shared_host(root);
    if(!a)return NULL;
    if(s2_resize(a,w,h))return a;
    char message[512];SDL_strlcpy(message,SDL_GetError(),sizeof message);
    s2_close(a);SDL_SetError("%s",message);return NULL;
}
SDL_GPUTexture *s2_target(Host *a){return a->target;}
void s2_target_transparent(Host *a,int transparent){a->transparent_target=transparent!=0;}
Host *s2_open_child(Host *root,const char *title,int x,int y,int w,int h,int borderless){
    if(!root||!root->window){SDL_SetError("Child window requires a live parent");return NULL;}
    Host *a=shared_host(root);
    if(!a)return NULL;
    SDL_PropertiesID props=SDL_CreateProperties();
    if(!props)goto error;
    bool ok=SDL_SetStringProperty(props,SDL_PROP_WINDOW_CREATE_TITLE_STRING,title)&&
        SDL_SetNumberProperty(props,SDL_PROP_WINDOW_CREATE_X_NUMBER,x)&&
        SDL_SetNumberProperty(props,SDL_PROP_WINDOW_CREATE_Y_NUMBER,y)&&
        SDL_SetNumberProperty(props,SDL_PROP_WINDOW_CREATE_WIDTH_NUMBER,w)&&
        SDL_SetNumberProperty(props,SDL_PROP_WINDOW_CREATE_HEIGHT_NUMBER,h)&&
        SDL_SetBooleanProperty(props,SDL_PROP_WINDOW_CREATE_HIDDEN_BOOLEAN,true)&&
        SDL_SetBooleanProperty(props,SDL_PROP_WINDOW_CREATE_RESIZABLE_BOOLEAN,true)&&
        SDL_SetBooleanProperty(props,SDL_PROP_WINDOW_CREATE_HIGH_PIXEL_DENSITY_BOOLEAN,true)&&
        SDL_SetBooleanProperty(props,SDL_PROP_WINDOW_CREATE_BORDERLESS_BOOLEAN,borderless!=0)&&
        SDL_SetPointerProperty(props,SDL_PROP_WINDOW_CREATE_PARENT_POINTER,root->window);
    if(ok)a->window=SDL_CreateWindowWithProperties(props);
    SDL_DestroyProperties(props);
    if(!a->window||!SDL_ClaimWindowForGPUDevice(a->gpu,a->window))goto error;
    a->claimed=true;
    int pw=0,ph=0;
    if(!SDL_GetWindowSizeInPixels(a->window,&pw,&ph)||!s2_resize(a,pw,ph))goto error;
    return a;
error:{
    char message[512];SDL_strlcpy(message,SDL_GetError(),sizeof message);
    s2_close(a);SDL_SetError("%s",message);return NULL;
}}
int s2_child_visible(Host *a,int visible){return visible?SDL_ShowWindow(a->window):SDL_HideWindow(a->window);}
int s2_child_bordered(Host *a,int bordered){return SDL_SetWindowBordered(a->window,bordered!=0);}
int s2_child_raise(Host *a){return SDL_RaiseWindow(a->window);}
SDL_GPUTexture *s2_texture(Host *a,int w,int h,const uint8_t *rgba){
    SDL_GPUTextureCreateInfo t={.type=SDL_GPU_TEXTURETYPE_2D,.format=SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
        .usage=SDL_GPU_TEXTUREUSAGE_SAMPLER,.width=w,.height=h,.layer_count_or_depth=1,.num_levels=1};
    SDL_GPUTexture *tex=SDL_CreateGPUTexture(a->gpu,&t);
    if(!tex)return NULL;
    SDL_GPUTransferBufferCreateInfo info={.usage=SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,.size=4u*w*h};
    SDL_GPUTransferBuffer *buf=SDL_CreateGPUTransferBuffer(a->gpu,&info);
    if(!buf)goto fail;
    void *p=SDL_MapGPUTransferBuffer(a->gpu,buf,false);
    if(!p)goto fail;
    memcpy(p,rgba,info.size);SDL_UnmapGPUTransferBuffer(a->gpu,buf);
    SDL_GPUCommandBuffer *cmd=SDL_AcquireGPUCommandBuffer(a->gpu);
    if(!cmd)goto fail;
    SDL_GPUCopyPass *copy=SDL_BeginGPUCopyPass(cmd);
    SDL_GPUTextureTransferInfo src={.transfer_buffer=buf,.pixels_per_row=w,.rows_per_layer=h};
    SDL_GPUTextureRegion dst={.texture=tex,.w=w,.h=h,.d=1};
    SDL_UploadToGPUTexture(copy,&src,&dst,false);SDL_EndGPUCopyPass(copy);
    if(!SDL_SubmitGPUCommandBuffer(cmd))goto fail;
    SDL_ReleaseGPUTransferBuffer(a->gpu,buf);return tex;
fail:
    if(buf)SDL_ReleaseGPUTransferBuffer(a->gpu,buf);
    SDL_ReleaseGPUTexture(a->gpu,tex);return NULL;
}
void s2_free_texture(Host *a,SDL_GPUTexture *t){SDL_ReleaseGPUTexture(a->gpu,t);}

SDL_GPUGraphicsPipeline *s2_pipeline_v3(Host *a,const uint8_t *v,int vsz,const uint8_t *f,int fsz,int mode,int instanced,int extra){
    if(extra<0||extra>4||(instanced&&extra)){SDL_SetError("invalid canvas sampler count");return NULL;}
    SDL_GPUShaderCreateInfo s={.code=v,.code_size=vsz,.entrypoint="main",.format=SDL_GPU_SHADERFORMAT_SPIRV,
        .stage=SDL_GPU_SHADERSTAGE_VERTEX,.num_uniform_buffers=1};
    SDL_GPUShader *vs=SDL_CreateGPUShader(a->gpu,&s);if(!vs)return NULL;
    s.code=f;s.code_size=fsz;s.stage=SDL_GPU_SHADERSTAGE_FRAGMENT;s.num_samplers=instanced==2?0:1+extra;
    SDL_GPUShader *fs=SDL_CreateGPUShader(a->gpu,&s);
    if(!fs){SDL_ReleaseGPUShader(a->gpu,vs);return NULL;}
    SDL_GPUColorTargetDescription color={.format=SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM};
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
    SDL_GPUGraphicsPipelineCreateInfo p={.vertex_shader=vs,.fragment_shader=fs,.primitive_type=SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
        .target_info={.color_target_descriptions=&color,.num_color_targets=1}};
    const SDL_GPUVertexBufferDescription instances={.slot=0,.pitch=8*sizeof(float),.input_rate=instanced==2?SDL_GPU_VERTEXINPUTRATE_VERTEX:SDL_GPU_VERTEXINPUTRATE_INSTANCE};
    const SDL_GPUVertexAttribute attributes[]={
        {.location=0,.buffer_slot=0,.format=SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4,.offset=0},
        {.location=1,.buffer_slot=0,.format=SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4,.offset=4*sizeof(float)}};
    if(instanced)p.vertex_input_state=(SDL_GPUVertexInputState){
        .vertex_buffer_descriptions=&instances,.num_vertex_buffers=1,.vertex_attributes=attributes,.num_vertex_attributes=instanced==2?1:2};
    SDL_GPUGraphicsPipeline *out=SDL_CreateGPUGraphicsPipeline(a->gpu,&p);
    SDL_ReleaseGPUShader(a->gpu,fs);SDL_ReleaseGPUShader(a->gpu,vs);
    return out;
}
SDL_GPUGraphicsPipeline *s2_pipeline_v2(Host *a,const uint8_t *v,int vsz,const uint8_t *f,int fsz,int mode,int instanced){
    return s2_pipeline_v3(a,v,vsz,f,fsz,mode,instanced,0);
}
void s2_free_pipeline(Host *a,SDL_GPUGraphicsPipeline *p){SDL_ReleaseGPUGraphicsPipeline(a->gpu,p);}
int s2_begin(Host *a){
    if(!(a->command=SDL_AcquireGPUCommandBuffer(a->gpu)))return 0;
    SDL_GPUColorTargetInfo target={.texture=a->target,.clear_color={0,0,0,a->transparent_target?0.0f:1.0f},.load_op=SDL_GPU_LOADOP_CLEAR,.store_op=SDL_GPU_STOREOP_STORE};
    a->canvas_time=(float)((SDL_GetTicks()-a->epoch)%3600000)*0.001f;
    a->screen_captured=false;a->screen_mips_ready=false;a->scissor_set=false;
    a->pass=SDL_BeginGPURenderPass(a->command,&target,1,NULL);return 1;
}
void s2_scissor(Host *a,int x,int y,int w,int h){
    const SDL_Rect clip={x,y,w,h};
    a->scissor=clip;a->scissor_set=true;
    SDL_SetGPUScissor(a->pass,&clip);
}
// Copying or generating mipmaps breaks the draw pass, but must keep pixels and clipping.
static bool resume_canvas(Host *a){
    SDL_GPUColorTargetInfo target={.texture=a->target,.load_op=SDL_GPU_LOADOP_LOAD,.store_op=SDL_GPU_STOREOP_STORE};
    a->pass=SDL_BeginGPURenderPass(a->command,&target,1,NULL);
    if(!a->pass)return false;
    if(a->scissor_set)SDL_SetGPUScissor(a->pass,&a->scissor);
    return true;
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
int s2_copy_screen(Host *a,int x,int y,int w,int h,int full){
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
SDL_GPUTexture *s2_screen_texture(Host *a,int mip_filter){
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
void s2_draw_region(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine,const float *uv,const float *clip,int linear){
    draw_region(a,p,t,rect,paint,affine,uv,clip,linear,0,NULL,0,0,NULL,0);
}
void s2_draw_vectors(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine,const float *uv,const float *clip,int linear){
    draw_region(a,p,t,rect,paint,affine,uv,clip,linear,1,NULL,0,0,NULL,0);
}
void s2_draw_samplers(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine,const float *uv,const float *clip,int linear,int vectors,SDL_GPUTexture *const *extra,int count,unsigned linear_bits){
    if(count<1||count>4)return;
    draw_region(a,p,t,rect,paint,affine,uv,clip,linear,vectors,extra,count,linear_bits,NULL,0);
}
int s2_draw_canvas_v2(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine,const float *uv,const float *clip,int linear,int vectors,SDL_GPUTexture *const *extra,int count,unsigned linear_bits,int repeat){
    if(count<0||count>4)return 0;
    SDL_GPUSampler *primary=canvas_sampler(a,repeat,linear);
    if(!primary)return 0;
    draw_region(a,p,t,rect,paint,affine,uv,clip,linear,vectors,extra,count,linear_bits,primary,1);
    return 1;
}
void s2_draw_affine(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *t,const float *rect,const float *paint,const float *affine){
    const float uv[]={0,0,1,1};
    const float clip[]={1,1,-1,-1};
    s2_draw_region(a,p,t,rect,paint,affine,uv,clip,0);
}
SDL_GPUBuffer *s2_tiles(Host *a,const float *instances,int count){
    const uint32_t size=8u*sizeof(float)*count;
    SDL_GPUBufferCreateInfo info={.usage=SDL_GPU_BUFFERUSAGE_VERTEX,.size=size};
    SDL_GPUBuffer *buffer=SDL_CreateGPUBuffer(a->gpu,&info);
    if(!buffer)return NULL;
    SDL_GPUTransferBufferCreateInfo upload={.usage=SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,.size=size};
    SDL_GPUTransferBuffer *staging=SDL_CreateGPUTransferBuffer(a->gpu,&upload);
    if(!staging)goto fail;
    void *data=SDL_MapGPUTransferBuffer(a->gpu,staging,false);
    if(!data)goto fail;
    memcpy(data,instances,size);SDL_UnmapGPUTransferBuffer(a->gpu,staging);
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
void s2_free_tiles(Host *a,SDL_GPUBuffer *buffer){SDL_ReleaseGPUBuffer(a->gpu,buffer);}
void s2_draw_tiles_v2(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUTexture *texture,SDL_GPUBuffer *buffer,int start,int count,const float *affine,const float *tint){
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
void s2_draw_solid(Host *a,SDL_GPUGraphicsPipeline *p,SDL_GPUBuffer *buffer,int start,int count,const float *affine,const float *tint){
    const float geo[]={a->width,a->height,affine[4],affine[5],affine[0],affine[1],affine[2],affine[3]};
    SDL_GPUBufferBinding binding={.buffer=buffer,.offset=8u*sizeof(float)*start};
    SDL_BindGPUGraphicsPipeline(a->pass,p);SDL_BindGPUVertexBuffers(a->pass,0,&binding,1);
    SDL_PushGPUVertexUniformData(a->command,0,geo,sizeof geo);
    SDL_PushGPUFragmentUniformData(a->command,0,tint,4*sizeof(float));
    SDL_DrawGPUPrimitives(a->pass,count,1,0,0);
}
int s2_end(Host *a,uint8_t *rgba){
    SDL_EndGPURenderPass(a->pass);
    if(rgba){
        SDL_GPUTransferBufferCreateInfo info={.usage=SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD,.size=4*a->width*a->height};
        SDL_GPUTransferBuffer *buf=SDL_CreateGPUTransferBuffer(a->gpu,&info);
        if(!buf){SDL_CancelGPUCommandBuffer(a->command);return 0;}
        SDL_GPUCopyPass *copy=SDL_BeginGPUCopyPass(a->command);
        SDL_GPUTextureRegion src={.texture=a->target,.w=a->width,.h=a->height,.d=1};
        SDL_GPUTextureTransferInfo dst={.transfer_buffer=buf,.pixels_per_row=a->width,.rows_per_layer=a->height};
        SDL_DownloadFromGPUTexture(copy,&src,&dst);SDL_EndGPUCopyPass(copy);
        SDL_GPUFence *fence=SDL_SubmitGPUCommandBufferAndAcquireFence(a->command);
        int ok=fence && SDL_WaitForGPUFences(a->gpu,true,&fence,1);
        if(ok){const void *p=SDL_MapGPUTransferBuffer(a->gpu,buf,false);if(p){memcpy(rgba,p,info.size);SDL_UnmapGPUTransferBuffer(a->gpu,buf);}else ok=0;}
        if(fence)SDL_ReleaseGPUFence(a->gpu,fence);
        SDL_ReleaseGPUTransferBuffer(a->gpu,buf);
        return ok;
    }
    if(a->window){
        SDL_GPUTexture *swap=NULL;uint32_t w,h;
        if(!SDL_WaitAndAcquireGPUSwapchainTexture(a->command,a->window,&swap,&w,&h)){
            SDL_CancelGPUCommandBuffer(a->command);return 0;
        }
        if(swap){
            SDL_GPUBlitInfo b={.source={.texture=a->target,.w=a->width,.h=a->height},.destination={.texture=swap,.w=w,.h=h},
                .load_op=SDL_GPU_LOADOP_DONT_CARE,.filter=SDL_GPU_FILTER_NEAREST};
            SDL_BlitGPUTexture(a->command,&b);
        }
    }
    return SDL_SubmitGPUCommandBuffer(a->command);
}
int s2_resize(Host *a,int w,int h){
    if(w<1 || h<1 || w>4096 || h>4096)return 0;
    if(a->width==(uint32_t)w && a->height==(uint32_t)h)return 1;
    if(!SDL_WaitForGPUIdle(a->gpu))return 0;
    SDL_GPUTextureCreateInfo t={.type=SDL_GPU_TEXTURETYPE_2D,.format=SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
        .usage=SDL_GPU_TEXTUREUSAGE_COLOR_TARGET|SDL_GPU_TEXTUREUSAGE_SAMPLER,
        .width=w,.height=h,.layer_count_or_depth=1,.num_levels=1};
    SDL_GPUTexture *target=SDL_CreateGPUTexture(a->gpu,&t);
    if(!target)return 0;
    if(a->target)SDL_ReleaseGPUTexture(a->gpu,a->target);
    if(a->screen_snapshot){SDL_ReleaseGPUTexture(a->gpu,a->screen_snapshot);a->screen_snapshot=NULL;}
    a->screen_captured=a->screen_mipped=a->screen_mips_ready=false;
    a->target=target;a->width=w;a->height=h;return 1;
}
// Godot's small supported key set (Key::SPECIAL = 1 << 22).
static int game_key(SDL_Keycode k){
    if(k>='a'&&k<='z')return (int)k-'a'+'A';
    if(k>=32&&k<=126)return (int)k;
    if(k>=SDLK_F1&&k<=SDLK_F12)return (1<<22)|((int)(k-SDLK_F1)+28);
    if(k>=SDLK_F13&&k<=SDLK_F24)return (1<<22)|((int)(k-SDLK_F13)+40);
    if(k>=SDLK_KP_1&&k<=SDLK_KP_9)return (1<<22)|((int)(k-SDLK_KP_1)+135);
    switch(k){
        case SDLK_ESCAPE:return (1<<22)|1;
        case SDLK_TAB:return (1<<22)|2;
        case SDLK_BACKSPACE:return (1<<22)|4;
        case SDLK_RETURN:return (1<<22)|5;
        case SDLK_LEFT:return (1<<22)|15;
        case SDLK_UP:return (1<<22)|16;
        case SDLK_RIGHT:return (1<<22)|17;
        case SDLK_DOWN:return (1<<22)|18;
        case SDLK_KP_ENTER:return (1<<22)|6;
        case SDLK_INSERT:return (1<<22)|7;
        case SDLK_DELETE:return (1<<22)|8;
        case SDLK_HOME:return (1<<22)|13;
        case SDLK_END:return (1<<22)|14;
        case SDLK_PAGEUP:return (1<<22)|19;
        case SDLK_PAGEDOWN:return (1<<22)|20;
        case SDLK_LSHIFT:case SDLK_RSHIFT:return (1<<22)|21;
        case SDLK_LCTRL:case SDLK_RCTRL:return (1<<22)|22;
        case SDLK_LGUI:case SDLK_RGUI:return (1<<22)|23;
        case SDLK_LALT:case SDLK_RALT:return (1<<22)|24;
        case SDLK_CAPSLOCK:return (1<<22)|25;
        case SDLK_NUMLOCKCLEAR:return (1<<22)|26;
        case SDLK_SCROLLLOCK:return (1<<22)|27;
        case SDLK_KP_MULTIPLY:return (1<<22)|129;
        case SDLK_KP_DIVIDE:return (1<<22)|130;
        case SDLK_KP_MINUS:return (1<<22)|131;
        case SDLK_KP_DECIMAL:case SDLK_KP_PERIOD:return (1<<22)|132;
        case SDLK_KP_PLUS:return (1<<22)|133;
        case SDLK_KP_0:return (1<<22)|134;
        default:return 0;
    }
}
static int physical_key(SDL_Scancode s){
    if(s>=SDL_SCANCODE_A&&s<=SDL_SCANCODE_Z)return 'A'+(s-SDL_SCANCODE_A);
    if(s>=SDL_SCANCODE_1&&s<=SDL_SCANCODE_9)return '1'+(s-SDL_SCANCODE_1);
    if(s==SDL_SCANCODE_0)return '0';
    switch(s){
        case SDL_SCANCODE_MINUS:return '-';case SDL_SCANCODE_EQUALS:return '=';
        case SDL_SCANCODE_LEFTBRACKET:return '[';case SDL_SCANCODE_RIGHTBRACKET:return ']';
        case SDL_SCANCODE_BACKSLASH:return '\\';case SDL_SCANCODE_SEMICOLON:return ';';
        case SDL_SCANCODE_APOSTROPHE:return 39;case SDL_SCANCODE_GRAVE:return 96;
        case SDL_SCANCODE_COMMA:return ',';case SDL_SCANCODE_PERIOD:return '.';case SDL_SCANCODE_SLASH:return '/';
        case SDL_SCANCODE_SPACE:return ' ';
        case SDL_SCANCODE_ESCAPE:return (1<<22)|1;
        case SDL_SCANCODE_TAB:return (1<<22)|2;
        case SDL_SCANCODE_BACKSPACE:return (1<<22)|4;
        case SDL_SCANCODE_RETURN:return (1<<22)|5;
        case SDL_SCANCODE_LEFT:return (1<<22)|15;
        case SDL_SCANCODE_UP:return (1<<22)|16;
        case SDL_SCANCODE_RIGHT:return (1<<22)|17;
        case SDL_SCANCODE_DOWN:return (1<<22)|18;
        case SDL_SCANCODE_DELETE:return (1<<22)|8;
        default:return game_key(SDL_SCANCODE_TO_KEYCODE(s));
    }
}
void s2_window_extent(Host *h,int *pw,int *ph,int *ww,int *wh){
    *pw=*ww=(int)h->width;*ph=*wh=(int)h->height;
    if(h->window){
        SDL_GetWindowSizeInPixels(h->window,pw,ph);
        SDL_GetWindowSize(h->window,ww,wh);
    }
}
static int mouse_mods(SDL_Keymod mods){
    return ((mods&SDL_KMOD_SHIFT)?1:0)|((mods&SDL_KMOD_CTRL)?2:0)|
        ((mods&SDL_KMOD_ALT)?4:0)|((mods&SDL_KMOD_GUI)?8:0);
}
/* Root display bridge. Positions/sizes are SDL window points; framebuffer pixels are separate. */
const char *s2_window_string(Host *h,int title){
    if(!h->window)return title?"":"headless";
    return title?SDL_GetWindowTitle(h->window):SDL_GetCurrentVideoDriver();
}
int s2_window_title(Host *h,const char *title){return h->window&&SDL_SetWindowTitle(h->window,title);}
static SDL_DisplayID screen_id(Host *h,int screen){
    if(!h->window)return SDL_GetPrimaryDisplay();
    if(screen<0)return SDL_GetDisplayForWindow(h->window);
    int n=0;SDL_DisplayID *ids=SDL_GetDisplays(&n);
    SDL_DisplayID id=ids&&screen<n?ids[screen]:0;
    SDL_free(ids);return id;
}
static int screen_index(SDL_DisplayID id){
    int n=0,screen=-1;SDL_DisplayID *ids=SDL_GetDisplays(&n);
    if(ids)for(int i=0;i<n;i++)if(ids[i]==id){screen=i;break;}
    SDL_free(ids);return screen;
}
int s2_window_screen(Host*h,int from_rect,int x,int y,int w,int ht){
    if(!h->window)return 0;
    SDL_Rect rect={x,y,w,ht};
    return screen_index(from_rect?SDL_GetDisplayForRect(&rect):SDL_GetDisplayForWindow(h->window));
}
float s2_window_screen_info(Host*h,int screen,int *rect){
    SDL_DisplayID id=screen_id(h,screen);
    SDL_Rect area={0};float scale=1;
    if(id){
        if(!SDL_GetDisplayUsableBounds(id,&area))SDL_GetDisplayBounds(id,&area);
        float d=SDL_GetDisplayContentScale(id);if(d>0)scale=d;
    }
    rect[0]=area.x;rect[1]=area.y;rect[2]=area.w;rect[3]=area.h;
    return scale;
}
void s2_window_read(Host*h,int *state){
    int x=0,y=0,w=(int)h->width,ht=(int)h->height,top=0,left=0,bottom=0,right=0;
    SDL_WindowFlags flags=0;
    if(h->window){
        SDL_GetWindowPosition(h->window,&x,&y);
        SDL_GetWindowSize(h->window,&w,&ht);
        SDL_GetWindowBordersSize(h->window,&top,&left,&bottom,&right);
        flags=SDL_GetWindowFlags(h->window);
    }
    state[0]=x;state[1]=y;state[2]=w;state[3]=ht;
    state[4]=left;state[5]=top;state[6]=right;state[7]=bottom;
    state[8]=flags&SDL_WINDOW_FULLSCREEN?(SDL_GetWindowFullscreenMode(h->window)?4:3):
        flags&SDL_WINDOW_MAXIMIZED?2:flags&SDL_WINDOW_MINIMIZED?1:0;
    state[9]=(flags&SDL_WINDOW_INPUT_FOCUS)!=0;
    state[10]=h->window?(int)SDL_GetWindowID(h->window):0;
}
int s2_window_write(Host*h,int operation,int a,int b){
    if(!h->window)return 0;
    bool ok;
    switch(operation){
        case 0:ok=SDL_SetWindowPosition(h->window,a,b);break;
        case 1:ok=SDL_SetWindowSize(h->window,a,b);break;
        case 2:
            if(a<0||a>4)return SDL_SetError("Invalid window mode");
            if(a>=3){
                SDL_DisplayMode selected;
                const SDL_DisplayMode *requested=NULL;
                if(a==4){
                    SDL_DisplayID display=SDL_GetDisplayForWindow(h->window);
                    const SDL_DisplayMode *desktop=SDL_GetDesktopDisplayMode(display);
                    if(!desktop||!SDL_GetClosestFullscreenDisplayMode(display,desktop->w,desktop->h,
                            desktop->refresh_rate,true,&selected))
                        return SDL_SetError("The display has no compatible exclusive fullscreen mode");
                    requested=&selected;
                }
                if(!SDL_SetWindowFullscreenMode(h->window,requested)||
                   !SDL_SetWindowFullscreen(h->window,true)||!SDL_SyncWindow(h->window))return 0;
                if(!(SDL_GetWindowFlags(h->window)&SDL_WINDOW_FULLSCREEN)||
                   (SDL_GetWindowFullscreenMode(h->window)!=NULL)!=(a==4))
                    return SDL_SetError("The window backend did not enter the requested fullscreen mode");
                return 1;
            }
            if(SDL_GetWindowFlags(h->window)&SDL_WINDOW_FULLSCREEN){
                if(!SDL_SetWindowFullscreen(h->window,false)||!SDL_SyncWindow(h->window)||
                   !SDL_SetWindowFullscreenMode(h->window,NULL))return 0;
            }
            if(a==1)ok=SDL_MinimizeWindow(h->window);
            else if(a==2)ok=SDL_MaximizeWindow(h->window);
            else if(SDL_GetWindowFlags(h->window)&(SDL_WINDOW_MINIMIZED|SDL_WINDOW_MAXIMIZED))ok=SDL_RestoreWindow(h->window);
            else ok=true;
            break;
        case 3:
            if(!SDL_SetWindowRelativeMouseMode(h->window,a==2))return 0;
            if(!SDL_SetWindowMouseGrab(h->window,a==3||a==4))return 0;
            return a==1||a==2||a==4?SDL_HideCursor():SDL_ShowCursor();
        default:return 0;
    }
    return ok&&SDL_SyncWindow(h->window);
}
uintptr_t s2_window_handle(Host*h){
    if(!h->window)return 0;
    SDL_PropertiesID p=SDL_GetWindowProperties(h->window);
#if defined(_WIN32)
    return (uintptr_t)SDL_GetPointerProperty(p,SDL_PROP_WINDOW_WIN32_HWND_POINTER,NULL);
#elif defined(__APPLE__)
    return (uintptr_t)SDL_GetPointerProperty(p,SDL_PROP_WINDOW_COCOA_WINDOW_POINTER,NULL);
#else
    return (uintptr_t)SDL_GetNumberProperty(p,SDL_PROP_WINDOW_X11_WINDOW_NUMBER,0);
#endif
}
char *s2_clipboard_get(void){return SDL_GetClipboardText();}
void s2_clipboard_free(char *text){SDL_free(text);}
int s2_clipboard_set(const char *text){return SDL_SetClipboardText(text);}
int s2_text_session(Host *h,int enabled){
    return h->window&&(enabled?SDL_StartTextInput(h->window):SDL_StopTextInput(h->window));
}
void s2_text_reset(Host *h){if(h->window)SDL_ClearComposition(h->window);}
int s2_text_area(Host *h,int x,int y,int height){
    int w,ht,pw,ph;
    if(!h->window||!SDL_GetWindowSize(h->window,&w,&ht)||!SDL_GetWindowSizeInPixels(h->window,&pw,&ph)
       ||w<=0||ht<=0||pw<=0||ph<=0)return 0;
    SDL_Rect rect={(int)((int64_t)x*w/pw),(int)((int64_t)y*ht/ph),1,SDL_max(1,(int)((int64_t)height*ht/ph))};
    return SDL_SetTextInputArea(h->window,&rect,0);
}
int s2_poll_v9(Host *h,float *xy,int *codes,const char **text,uint32_t *window_id){
    SDL_Event e;
    while(SDL_PollEvent(&e)){
        if(e.type==SDL_EVENT_QUIT)return 1;
        *window_id=0;
        if(e.type>=SDL_EVENT_WINDOW_FIRST&&e.type<=SDL_EVENT_WINDOW_LAST)*window_id=e.window.windowID;
        else switch(e.type){
            case SDL_EVENT_TEXT_INPUT:*window_id=e.text.windowID;break;
            case SDL_EVENT_TEXT_EDITING:*window_id=e.edit.windowID;break;
            case SDL_EVENT_KEY_DOWN:case SDL_EVENT_KEY_UP:*window_id=e.key.windowID;break;
            case SDL_EVENT_MOUSE_MOTION:*window_id=e.motion.windowID;break;
            case SDL_EVENT_MOUSE_WHEEL:*window_id=e.wheel.windowID;break;
            case SDL_EVENT_MOUSE_BUTTON_DOWN:case SDL_EVENT_MOUSE_BUTTON_UP:*window_id=e.button.windowID;break;
            default:break;
        }
        if(e.type==SDL_EVENT_WINDOW_CLOSE_REQUESTED)return 17;
        if(e.type==SDL_EVENT_WINDOW_FOCUS_GAINED)return 18;
        if(e.type==SDL_EVENT_TEXT_INPUT){*text=e.text.text;return 19;}
        if(e.type==SDL_EVENT_TEXT_EDITING){
            *text=e.edit.text;codes[0]=e.edit.start;codes[1]=e.edit.length;return 20;
        }
        if(e.type==SDL_EVENT_WINDOW_RESIZED || e.type==SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED){
            SDL_Window *window=SDL_GetWindowFromID(*window_id);
            int pw,ph,ww,wh;
            if(!window||!SDL_GetWindowSizeInPixels(window,&pw,&ph)||!SDL_GetWindowSize(window,&ww,&wh))continue;
            xy[0]=pw;xy[1]=ph;xy[2]=ww;xy[3]=wh;return 4;
        }
        if(e.type==SDL_EVENT_WINDOW_MOUSE_LEAVE)return 16;
        if(e.type==SDL_EVENT_WINDOW_MOUSE_ENTER){
            SDL_GetMouseState(&xy[0],&xy[1]);return 15;
        }
        if(e.type==SDL_EVENT_WINDOW_FOCUS_LOST){h->mods=SDL_KMOD_NONE;return 11;}
        if(e.type==SDL_EVENT_KEY_DOWN||e.type==SDL_EVENT_KEY_UP){
            h->mods=e.key.mod;
            codes[0]=game_key(e.key.key);
            codes[1]=physical_key(e.key.scancode);
            codes[2]=mouse_mods(e.key.mod)|(e.key.repeat?16:0);
            SDL_Keycode printable=SDL_GetKeyFromScancode(e.key.scancode,e.key.mod,false);
            codes[3]=printable>=32&&printable<127?(int)printable:0;
            if(!codes[3]&&(e.key.mod&SDL_KMOD_NUM)){
                if(codes[0]==((1<<22)|134))codes[3]='0';
                else if(codes[0]>=((1<<22)|135)&&codes[0]<=((1<<22)|143))codes[3]='1'+codes[0]-((1<<22)|135);
            }
            return e.type==SDL_EVENT_KEY_DOWN?9:10;
        }
        if(e.type==SDL_EVENT_MOUSE_MOTION||e.type==SDL_EVENT_MOUSE_WHEEL){
            if(e.type==SDL_EVENT_MOUSE_MOTION){
                xy[0]=e.motion.x;xy[1]=e.motion.y;
                xy[2]=e.motion.xrel;xy[3]=e.motion.yrel;
                codes[2]=mouse_mods(h->mods);
                return 12;
            }
            float y=e.wheel.y,x=e.wheel.x;
            if(!x&&!y)continue;
            int sign=e.wheel.direction==SDL_MOUSEWHEEL_FLIPPED?-1:1;
            xy[2]=sign*x;xy[3]=sign*y;codes[2]=mouse_mods(h->mods);
            xy[0]=e.wheel.mouse_x;xy[1]=e.wheel.mouse_y;
            return 13;
        }
        if(e.type==SDL_EVENT_MOUSE_BUTTON_DOWN || e.type==SDL_EVENT_MOUSE_BUTTON_UP){
            codes[0]=e.button.button==SDL_BUTTON_LEFT?1:e.button.button==SDL_BUTTON_RIGHT?2:
                e.button.button==SDL_BUTTON_MIDDLE?3:e.button.button==SDL_BUTTON_X1?8:e.button.button==SDL_BUTTON_X2?9:0;
            codes[1]=e.button.clicks;codes[2]=mouse_mods(h->mods);
            if(!codes[0])continue;
            xy[0]=e.button.x;xy[1]=e.button.y;
            return e.type==SDL_EVENT_MOUSE_BUTTON_DOWN?2:3;
        }
    }
    return 0;
}
