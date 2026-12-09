/* Memory-only libpng adapter. The caller owns both source and pixel buffers. */
#include "bridge_api.h"
#include <png.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

enum { MAX_PNG_AXIS = 4096 };
typedef struct {
    png_structp png;
    png_infop info;
    const uint8_t *source;
    size_t remaining, stride;
    unsigned height, channels;
    png_colorp palette;
    unsigned colors;
    png_bytep alpha;
    int alpha_count;
} PngRead;

static void read_bytes(png_structp png,png_bytep out,png_size_t count)
{
    PngRead *r=png_get_io_ptr(png);
    if(count>r->remaining)png_error(png,"truncated PNG");
    memcpy(out,r->source,count);
    r->source+=count;
    r->remaining-=count;
}
static void fail(png_structp png,png_const_charp message){(void)message;png_longjmp(png,1);}
static void quiet(png_structp png,png_const_charp message){(void)png;(void)message;}

NETDOT2D_API void s2_png_close(PngRead *r)
{
    if(!r)return;
    png_destroy_read_struct(&r->png,&r->info,NULL);
    free(r);
}
NETDOT2D_API PngRead *s2_png_open(const uint8_t *data,int size,int *width,int *height,int *channels)
{
    PngRead *r=calloc(1,sizeof *r);
    if(!r)return NULL;
    r->png=png_create_read_struct(PNG_LIBPNG_VER_STRING,NULL,fail,quiet);
    if(!r->png){free(r);return NULL;}
    if(setjmp(png_jmpbuf(r->png))){s2_png_close(r);return NULL;}
    r->info=png_create_info_struct(r->png);
    if(!r->info)png_error(r->png,"no PNG metadata buffer");
    r->source=data;r->remaining=(size_t)size;
    png_set_user_limits(r->png,MAX_PNG_AXIS,MAX_PNG_AXIS);
    png_set_crc_action(r->png,PNG_CRC_ERROR_QUIT,PNG_CRC_ERROR_QUIT);
    png_set_benign_errors(r->png,0);
    png_set_read_fn(r->png,r,read_bytes);
    png_read_info(r->png,r->info);
    unsigned w=png_get_image_width(r->png,r->info);
    r->height=png_get_image_height(r->png,r->info);
    int color=png_get_color_type(r->png,r->info);
    int depth=png_get_bit_depth(r->png,r->info);
    if(color==PNG_COLOR_TYPE_PALETTE){
        int n=0;
        if(!png_get_PLTE(r->png,r->info,&r->palette,&n)||n<1)png_error(r->png,"missing palette");
        r->colors=(unsigned)n;
        png_get_tRNS(r->png,r->info,&r->alpha,&r->alpha_count,NULL);
        // Validate indices before expansion. libpng expands invalid indices to black.
        png_set_packing(r->png);
    }else{
        if(color==PNG_COLOR_TYPE_GRAY&&depth<8)png_set_expand_gray_1_2_4_to_8(r->png);
        png_color_16p key=NULL;
        if(png_get_tRNS(r->png,r->info,NULL,NULL,&key)&&key){
            unsigned max=(1u<<depth)-1;
            if((color==PNG_COLOR_TYPE_GRAY&&key->gray>max)||
               (color==PNG_COLOR_TYPE_RGB&&(key->red>max||key->green>max||key->blue>max)))
                png_error(r->png,"invalid transparent sample");
            png_set_tRNS_to_alpha(r->png);
        }
        if(depth==16)png_set_scale_16(r->png);
    }
    png_set_interlace_handling(r->png);
    png_read_update_info(r->png,r->info);
    r->channels=r->palette?(r->alpha?4:3):png_get_channels(r->png,r->info);
    r->stride=png_get_rowbytes(r->png,r->info);
    *width=(int)w;*height=(int)r->height;*channels=(int)r->channels;
    return r;
}
NETDOT2D_API int s2_png_read(PngRead *r,uint8_t *pixels,int capacity)
{
    if(setjmp(png_jmpbuf(r->png)))return 0;
    size_t count=r->stride*r->height;
    if(count*(r->palette?r->channels:1)!=(size_t)capacity)return 0;
    png_bytep rows[MAX_PNG_AXIS];
    for(unsigned i=0;i<r->height;i++)rows[i]=pixels+i*r->stride;
    png_read_image(r->png,rows);
    png_read_end(r->png,r->info);
    if(r->remaining!=0)return 0;
    if(r->palette){
        // Indices were decoded into the start of the output buffer. Expand backwards.
        for(size_t i=count;i>0;){
            --i;
            unsigned index=pixels[i];
            if(index>=r->colors)return 0;
            uint8_t *out=pixels+i*r->channels;
            png_color rgba=r->palette[index];
            out[0]=rgba.red;out[1]=rgba.green;out[2]=rgba.blue;
            if(r->channels==4)out[3]=index<(unsigned)r->alpha_count?r->alpha[index]:255;
        }
    }
    return 1;
}

NETDOT2D_API void *s2_png_encode(const uint8_t *pixels,int width,int height,int channels,int *length)
{
    static const unsigned formats[]={0,PNG_FORMAT_GRAY,PNG_FORMAT_GA,PNG_FORMAT_RGB,PNG_FORMAT_RGBA};
    png_image image={0};
    image.version=PNG_IMAGE_VERSION;
    image.width=(png_uint_32)width;image.height=(png_uint_32)height;
    image.format=formats[channels];
    png_alloc_size_t size=PNG_IMAGE_PNG_SIZE_MAX(image);
    void *data=malloc(size);
    if(!data)return NULL;
    if(!png_image_write_to_memory(&image,data,&size,0,pixels,0,NULL)||size>INT32_MAX){
        free(data);return NULL;
    }
    *length=(int)size;
    return data;
}
NETDOT2D_API void s2_png_release(void *data){free(data);}
