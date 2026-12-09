/* Optional still-image importer: no player or render dependencies. */
#include "bridge_api.h"
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <setjmp.h>


#define MAX_AXIS 4096
#define MAX_SOURCE (72u * 1024u * 1024u)

#ifdef NETDOT2D_JPEG
#include <jpeglib.h>

typedef struct {
    struct jpeg_decompress_struct decoder;
    struct jpeg_error_mgr error;
    jmp_buf recover;
    uint8_t *pixels;
} JpegDecode;

static void jpeg_fail(j_common_ptr decoder){
    JpegDecode *ctx=decoder->client_data;
    longjmp(ctx->recover,1);
}

static void jpeg_warning(j_common_ptr decoder,int level){
    // libjpeg normally substitutes an end marker on a short read. Imports reject that partial image.
    if(level<0)jpeg_fail(decoder);
}

NETDOT2D_API uint8_t *s2_jpeg_decode(const uint8_t *data,int length,int *width,int *height,int *channels){
    if(!data||length<=0||(unsigned)length>MAX_SOURCE)return NULL;
    JpegDecode *ctx=calloc(1,sizeof *ctx);
    if(!ctx)return NULL;
    ctx->decoder.err=jpeg_std_error(&ctx->error);
    ctx->error.error_exit=jpeg_fail;
    ctx->error.emit_message=jpeg_warning;
    ctx->decoder.client_data=ctx;
    if(setjmp(ctx->recover)){
        jpeg_destroy_decompress(&ctx->decoder);
        free(ctx->pixels);
        free(ctx);
        return NULL;
    }
    jpeg_create_decompress(&ctx->decoder);
    ctx->decoder.mem->max_memory_to_use=128L*1024L*1024L;
    jpeg_mem_src(&ctx->decoder,data,(unsigned long)length);
    if(jpeg_read_header(&ctx->decoder,TRUE)!=JPEG_HEADER_OK||
       !ctx->decoder.image_width||ctx->decoder.image_width>MAX_AXIS||
       !ctx->decoder.image_height||ctx->decoder.image_height>MAX_AXIS||
       ctx->decoder.data_precision!=8||
       (ctx->decoder.jpeg_color_space!=JCS_GRAYSCALE&&ctx->decoder.jpeg_color_space!=JCS_RGB&&
        ctx->decoder.jpeg_color_space!=JCS_YCbCr))jpeg_fail((j_common_ptr)&ctx->decoder);
    int depth=ctx->decoder.jpeg_color_space==JCS_GRAYSCALE?1:3;
    ctx->decoder.out_color_space=depth==1?JCS_GRAYSCALE:JCS_RGB;
    if(!jpeg_start_decompress(&ctx->decoder)||ctx->decoder.output_width!=ctx->decoder.image_width||
       ctx->decoder.output_height!=ctx->decoder.image_height||ctx->decoder.output_components!=depth)
        jpeg_fail((j_common_ptr)&ctx->decoder);
    size_t stride=(size_t)ctx->decoder.output_width*(size_t)depth;
    ctx->pixels=malloc(stride*ctx->decoder.output_height);
    if(!ctx->pixels)jpeg_fail((j_common_ptr)&ctx->decoder);
    while(ctx->decoder.output_scanline<ctx->decoder.output_height){
        JSAMPROW row=ctx->pixels+stride*ctx->decoder.output_scanline;
        if(jpeg_read_scanlines(&ctx->decoder,&row,1)!=1)jpeg_fail((j_common_ptr)&ctx->decoder);
    }
    if(!jpeg_finish_decompress(&ctx->decoder))jpeg_fail((j_common_ptr)&ctx->decoder);
    *width=(int)ctx->decoder.output_width;
    *height=(int)ctx->decoder.output_height;
    *channels=depth;
    uint8_t *pixels=ctx->pixels;
    jpeg_destroy_decompress(&ctx->decoder);
    free(ctx);
    return pixels;
}

#endif

#ifdef NETDOT2D_WEBP
#include <webp/decode.h>
NETDOT2D_API uint8_t *s2_webp_decode(const uint8_t *data,int length,int *width,int *height,int *channels){
    if(!data||length<=0||(unsigned)length>MAX_SOURCE)return NULL;
    WebPBitstreamFeatures features;
    if(WebPGetFeatures(data,length,&features)!=VP8_STATUS_OK||features.has_animation||
       features.width<1||features.width>MAX_AXIS||features.height<1||features.height>MAX_AXIS)
        return NULL;
    int depth=features.has_alpha?4:3;
    int stride=features.width*depth;
    size_t size=(size_t)stride*(size_t)features.height;
    uint8_t *pixels=malloc(size);
    if(!pixels)return NULL;
    uint8_t *ok=depth==4?WebPDecodeRGBAInto(data,length,pixels,size,stride):
        WebPDecodeRGBInto(data,length,pixels,size,stride);
    if(!ok){free(pixels);return NULL;}
    *width=features.width;
    *height=features.height;
    *channels=depth;
    return pixels;
}

#endif

#if defined(NETDOT2D_JPEG) || defined(NETDOT2D_WEBP) || defined(NETDOT2D_SVG)
NETDOT2D_API void s2_image_release(uint8_t *pixels){free(pixels);}
#endif
