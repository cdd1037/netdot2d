// Narrow C ABI: SDL structures and bool layout stay in code built against the SDL headers.
#include "host.h"
#include <stdlib.h>
#include <string.h>

static bool upload_rgba(Host *a,SDL_GPUTexture *tex,int w,int h,const uint8_t *rgba,bool cycle){
    if(!tex||!rgba||w<1||h<1||(uint64_t)w*h>UINT32_MAX/4)
        return SDL_SetError("Invalid RGBA upload");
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

static SDL_GPUBuffer *upload_geometry(Host *a,const void *first,uint32_t prefix,
      const void *second,uint32_t suffix,SDL_GPUBufferUsageFlags usage){
    if(!first||!prefix||(suffix&&!second)||suffix>UINT32_MAX-prefix){
        SDL_SetError("Invalid GPU geometry payload");
        return NULL;
    }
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
    if(!copy){SDL_CancelGPUCommandBuffer(cmd);goto fail;}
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
    if(count<=0||(uint32_t)count>UINT32_MAX/(8u*sizeof(float))){
        SDL_SetError("Invalid tile instance count");
        return NULL;
    }
    return upload_geometry(a,instances,8u*sizeof(float)*count,NULL,0,SDL_GPU_BUFFERUSAGE_VERTEX);
}
NETDOT2D_API SDL_GPUBuffer *s2_rounded_buffer(Host *a,const float *vertices,int count,const uint16_t *indices,int elements){
    if(count<=0||elements<=0||(uint32_t)count>UINT32_MAX/(4u*sizeof(float))){
        SDL_SetError("Invalid rounded mesh dimensions");
        return NULL;
    }
    return upload_geometry(a,vertices,4u*sizeof(float)*count,indices,sizeof(uint16_t)*elements,
        SDL_GPU_BUFFERUSAGE_VERTEX|SDL_GPU_BUFFERUSAGE_INDEX);
}
NETDOT2D_API void s2_free_tiles(Host *a,SDL_GPUBuffer *buffer){SDL_ReleaseGPUBuffer(a->gpu,buffer);}
