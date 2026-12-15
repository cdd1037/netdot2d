// Narrow C ABI: SDL structures and bool layout stay in code built against the SDL headers.
#include "host.h"
#include <stdlib.h>
#include <string.h>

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
static bool copy_texture(Host *a,SDL_GPUTexture *src,SDL_GPUTexture *dst,int x,int y,int w,int h){
    SDL_EndGPURenderPass(a->pass);
    a->pass=NULL;
    SDL_GPUCopyPass *copy=SDL_BeginGPUCopyPass(a->command);
    if(!copy)return false;
    SDL_GPUTextureLocation source={.texture=src,.x=x,.y=y},target={.texture=dst,.x=x,.y=y};
    // A partial explicit copy leaves the rest of the snapshot untouched.
    bool full=x==0&&y==0&&(uint32_t)w==a->width&&(uint32_t)h==a->height;
    SDL_CopyGPUTextureToTexture(copy,&source,&target,w,h,1,full);
    SDL_EndGPUCopyPass(copy);
    return true;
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
        bool copied=copy_texture(a,old,texture,0,0,a->width,a->height);
        SDL_ReleaseGPUTexture(a->gpu,old);
        return copied&&resume_canvas(a);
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
    if(!copy_texture(a,a->target,a->screen_snapshot,x,y,w,h))return 0;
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
    if(!texture||!rgba||!w||!h||(uint64_t)w*h>UINT32_MAX/4){
        SDL_CancelGPUCommandBuffer(cmd);
        return SDL_SetError("Invalid RGBA readback");
    }
    SDL_GPUTransferBufferCreateInfo info={.usage=SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD,.size=4u*w*h};
    SDL_GPUTransferBuffer *buf=SDL_CreateGPUTransferBuffer(a->gpu,&info);
    if(!buf){SDL_CancelGPUCommandBuffer(cmd);return 0;}
    SDL_GPUCopyPass *copy=SDL_BeginGPUCopyPass(cmd);
    if(!copy){
        SDL_CancelGPUCommandBuffer(cmd);
        SDL_ReleaseGPUTransferBuffer(a->gpu,buf);
        return 0;
    }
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
