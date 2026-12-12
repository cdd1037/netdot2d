#include "bridge_api.h"
#include <ft2build.h>
#include FT_FREETYPE_H
#include FT_GLYPH_H
#include FT_STROKER_H
#include FT_OUTLINE_H
#include <hb.h>
#include <hb-ft.h>
#include "io_slice.h"
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

typedef struct TextFont {
    FT_Library lib;
    FT_Face face;
    hb_font_t *font;
    hb_buffer_t *buffer;
    SDL_IOStream *file;
    FT_StreamRec stream;
    Sint64 file_base, file_position;
    int point;
    int load_flags,subpixel;
    struct TextFont **faces;
    int count;
} TextFont;

NETDOT2D_API void s2_font_close(TextFont *f){
    if(!f)return;
    if(f->buffer)hb_buffer_destroy(f->buffer);
    if(f->font)hb_font_destroy(f->font);
    if(f->face)FT_Done_Face(f->face);
    if(f->lib)FT_Done_FreeType(f->lib);
    if(f->file)SDL_CloseIO(f->file);
    free(f->faces);free(f);
}
/* FreeType reads only the tables it needs, even for multi-face TTC files.
   Keep the UTF-8 SDL handle open until the face and HarfBuzz are destroyed. */
static unsigned long read_font(FT_Stream stream,unsigned long offset,
                               unsigned char *buffer,unsigned long count){
    TextFont *f=stream->descriptor.pointer;
    if(offset>stream->size)return count?0:1;
    if(f->file_position!=(Sint64)offset){
        Sint64 absolute=f->file_base+(Sint64)offset;
        if(SDL_SeekIO(f->file,absolute,SDL_IO_SEEK_SET)!=absolute){
            f->file_position=-1;
            return count?0:1;
        }
        f->file_position=(Sint64)offset;
    }
    if(count==0)return 0;
    if(count>stream->size-offset)count=stream->size-offset;
    size_t read=SDL_ReadIO(f->file,buffer,count);
    f->file_position+=(Sint64)read;
    return (unsigned long)read;
}
/* Takes ownership of the SDL stream, even when opening the face fails. */
static TextFont *open_font_stream(SDL_IOStream *io,Sint64 offset,Sint64 length,int point,int index,int limit,int *bytes){
    if(bytes)*bytes=0;
    if(!io)return NULL;
    if(point<=0||index<0||limit<=0||!bytes||length<=0||length>limit){
        SDL_CloseIO(io);return NULL;
    }
    TextFont *f=calloc(1,sizeof *f);
    if(!f){SDL_CloseIO(io);return NULL;}
    f->file=io;
    f->file_base=offset;
    f->stream.size=(unsigned long)length;
    f->stream.descriptor.pointer=f;
    f->stream.read=read_font;
    FT_Open_Args args={.flags=FT_OPEN_STREAM,.stream=&f->stream};
    if(FT_Init_FreeType(&f->lib)||FT_Open_Face(f->lib,&args,index,&f->face)||
       FT_Set_Pixel_Sizes(f->face,0,point))goto fail;
    f->font=hb_ft_font_create_referenced(f->face);
    f->buffer=hb_buffer_create();
    if(f->font==hb_font_get_empty()||!hb_buffer_allocation_successful(f->buffer))goto fail;
    hb_ft_font_set_load_flags(f->font,FT_LOAD_DEFAULT);
    f->point=point;
    *bytes=(int)length;
    return f;
fail:
    s2_font_close(f);return NULL;
}
static TextFont *open_font(const char *path,Sint64 offset,Sint64 region,int point,int index,int limit,int *bytes){
    Sint64 length=0;
    SDL_IOStream *io=open_file_slice(path,offset,region,&length);
    return open_font_stream(io,offset,length,point,index,limit,bytes);
}
NETDOT2D_API TextFont *s2_font_open_file(const char *path,int point,int index,int limit,int *bytes){
    return open_font(path,0,-1,point,index,limit,bytes);
}
NETDOT2D_API TextFont *s2_font_open_slice(const char *path,Sint64 offset,Sint64 length,int point,int index,int limit,int *bytes){
    if(length<=0)return NULL;
    return open_font(path,offset,length,point,index,limit,bytes);
}
NETDOT2D_API TextFont *s2_font_open_reader(NetDot2DReadAt read_at,void *context,Sint64 length,int point,int index,int limit,int *bytes){
    return open_font_stream(open_reader_slice(read_at,context,length),0,length,point,index,limit,bytes);
}
NETDOT2D_API void s2_font_system_profile(TextFont *f,int disable_bitmaps,int subpixel){
    if(!f||!f->face)return;
    f->load_flags=disable_bitmaps?FT_LOAD_NO_BITMAP:FT_LOAD_DEFAULT;
    f->subpixel=subpixel;
    // Match the unhinted HarfBuzz metrics for subpixel positioning. Glyph bitmaps
    // still use the face's normal raster hinting.
    hb_ft_font_set_load_flags(f->font,f->load_flags|(subpixel?FT_LOAD_NO_HINTING:0));
}
NETDOT2D_API void s2_font_disable_bitmaps(TextFont *f){s2_font_system_profile(f,1,0);}
static int subpixel_grid(const TextFont *f){
    if(f->subpixel==3||(f->subpixel==1&&f->point<=16))return 16;
    if(f->subpixel==2||(f->subpixel==1&&f->point<=20))return 32;
    return 0;
}
/* A chain borrows immutable face identities; the caller owns their lifetimes. */
NETDOT2D_API TextFont *s2_font_chain(TextFont *const *faces,int count){
    if(!faces||count<2||count>32)return NULL;
    for(int i=0;i<count;i++)if(!faces[i]||!faces[i]->face)return NULL;
    TextFont *f=calloc(1,sizeof *f);
    if(!f)return NULL;
    f->faces=malloc((size_t)count*sizeof *f->faces);
    f->buffer=hb_buffer_create();
    if(!f->faces||!hb_buffer_allocation_successful(f->buffer)){
        s2_font_close(f);return NULL;
    }
    memcpy(f->faces,faces,(size_t)count*sizeof *f->faces);
    f->count=count;
    return f;
}
NETDOT2D_API int s2_font_size(TextFont *f,int point){
    if(f->count){
        for(int i=0;i<f->count;i++)if(!s2_font_size(f->faces[i],point))return 0;
        return 1;
    }
    if(f->point==point)return 1;
    if(FT_Set_Pixel_Sizes(f->face,0,point))return 0;
    hb_ft_font_changed(f->font);f->point=point;
    return 1;
}
NETDOT2D_API void s2_font_metrics(TextFont *f,int *asc,int *desc){
    if(f->count){
        *asc=0;*desc=0;
        for(int i=0;i<f->count;i++){
            int a,d;s2_font_metrics(f->faces[i],&a,&d);
            if(a>*asc)*asc=a;
            if(d>*desc)*desc=d;
        }
        return;
    }
    *asc=(int)((f->face->size->metrics.ascender+63)/64);
    *desc=(int)((63-f->face->size->metrics.descender)/64);
}
static void shape(TextFont *f,const char *utf8,int n){
    hb_buffer_clear_contents(f->buffer);
    hb_buffer_add_utf8(f->buffer,utf8,n,0,n);
    hb_buffer_guess_segment_properties(f->buffer);
    hb_shape(f->font,f->buffer,NULL,0);
}
/* Trim at HarfBuzz cluster boundaries, never through half a ligature or combining sequence. */
static int bold_advance(int strength){return (strength+(strength<0?-2:2))/4;}
static unsigned fit(TextFont *f,int limit,int *width,int embolden){
    unsigned len; const hb_glyph_info_t *g=hb_buffer_get_glyph_infos(f->buffer,&len);
    const hb_glyph_position_t *p=hb_buffer_get_glyph_positions(f->buffer,NULL);
    unsigned i=0;*width=0;
    int extra=bold_advance(embolden);
    while(i<len){
        unsigned end=i+1;int advance=p[i].x_advance+extra;
        while(end<len&&g[end].cluster==g[i].cluster)advance+=p[end++].x_advance+extra;
        if(limit>=0&&*width+advance>limit)break;
        *width+=advance;i=end;
    }
    return i;
}
static int round26(int x){return x>=0?(x+32)/64:-((-x+32)/64);}
static void merge(const FT_Bitmap *b,int x,int y,int width,int height,uint8_t *rgba){
    if(b->pixel_mode!=FT_PIXEL_MODE_GRAY)return;
    for(unsigned j=0;j<b->rows;j++){
        int yy=y+(int)j;if(yy<0||yy>=height)continue;
        const unsigned char *row=b->pitch>=0?b->buffer+j*b->pitch:
            b->buffer+((int)b->rows-1-(int)j)*(-b->pitch);
        for(unsigned k=0;k<b->width;k++){
            int xx=x+(int)k;if(xx<0||xx>=width)continue;
            unsigned a=row[k];
            uint8_t *pixel=&rgba[4*(yy*width+xx)];
            pixel[0]=pixel[1]=pixel[2]=255;
            pixel[3]=(uint8_t)(a+(pixel[3]*(255-a)+127)/255);
        }
    }
}
static int paint_shaped(TextFont *f,unsigned len,int start,int phase,int base,
      int width,int height,uint8_t *rgba,int radius,int embolden){
    const hb_glyph_info_t *g=hb_buffer_get_glyph_infos(f->buffer,NULL);
    const hb_glyph_position_t *p=hb_buffer_get_glyph_positions(f->buffer,NULL);
    FT_Stroker stroker=NULL;
    if(radius){
        if(FT_Stroker_New(f->lib,&stroker))return -1;
        FT_Stroker_Set(stroker,radius,FT_STROKER_LINECAP_BUTT,FT_STROKER_LINEJOIN_ROUND,0);
    }
    int cx=start,cy=base*64,missing=0,extra=bold_advance(embolden);
    int grid=subpixel_grid(f);
    for(unsigned i=0;i<len;i++){
        if(g[i].codepoint==0)missing++;
        if(!FT_Load_Glyph(f->face,g[i].codepoint,f->load_flags|((radius||embolden)?FT_LOAD_NO_BITMAP:0))){
            FT_GlyphSlot glyph=f->face->glyph;
            int x=round26(cx+p[i].x_offset),y=round26(cy-p[i].y_offset);
            if(glyph->format==FT_GLYPH_FORMAT_OUTLINE){
                if(grid){
                    // Quantize the accumulated pen to quarters/halves, not each advance to a pixel.
                    int pen=cx+p[i].x_offset+phase+grid/2;
                    int fraction=(pen%64+64)%64;
                    x=(pen-fraction)/64;
                    FT_Outline_Translate(&glyph->outline,(fraction/grid)*grid,0);
                }
                if(embolden)FT_Outline_Embolden(&glyph->outline,embolden);
            }
            if(stroker){
                FT_Glyph stroked;
                if(!FT_Get_Glyph(glyph,&stroked)){
                    if(!FT_Glyph_Stroke(&stroked,stroker,1)&&!FT_Glyph_To_Bitmap(&stroked,FT_RENDER_MODE_NORMAL,NULL,1)){
                        FT_BitmapGlyph b=(FT_BitmapGlyph)stroked;
                        merge(&b->bitmap,x+b->left,y-b->top,width,height,rgba);
                    }
                    FT_Done_Glyph(stroked);
                }
            }else if(!FT_Render_Glyph(glyph,FT_RENDER_MODE_NORMAL))
                merge(&glyph->bitmap,x+glyph->bitmap_left,y-glyph->bitmap_top,width,height,rgba);
        }
        cx+=p[i].x_advance+extra;cy-=p[i].y_advance;
    }
    if(stroker)FT_Stroker_Done(stroker);
    return missing;
}
static int is_ignorable(hb_codepoint_t c){
    return c==0x200c||c==0x200d||(c>=0xfe00&&c<=0xfe0f)||(c>=0xe0100&&c<=0xe01ef);
}
static int attaches(hb_codepoint_t c){
    hb_unicode_general_category_t cat=hb_unicode_general_category(hb_unicode_funcs_get_default(),c);
    return is_ignorable(c)||(c>=0x1f3fb&&c<=0x1f3ff)||cat==HB_UNICODE_GENERAL_CATEGORY_NON_SPACING_MARK||
        cat==HB_UNICODE_GENERAL_CATEGORY_SPACING_MARK||cat==HB_UNICODE_GENERAL_CATEGORY_ENCLOSING_MARK;
}
static unsigned cluster_end(const hb_glyph_info_t *input,unsigned from,unsigned count){
    unsigned end=from+1;
    while(end<count&&(attaches(input[end].codepoint)||input[end-1].codepoint==0x200d))end++;
    return end;
}
static TextFont *choose(TextFont *f,const hb_glyph_info_t *input,unsigned from,unsigned end){
    for(int i=0;i<f->count;i++){
        unsigned at=from;
        while(at<end&&(is_ignorable(input[at].codepoint)||FT_Get_Char_Index(f->faces[i]->face,input[at].codepoint)))at++;
        if(at==end)return f->faces[i];
    }
    // Keep a partially covered cluster intact rather than splitting its combining marks.
    for(int i=0;i<f->count;i++)if(FT_Get_Char_Index(f->faces[i]->face,input[from].codepoint))return f->faces[i];
    return f->faces[0];
}
static int layout(TextFont *f,const char *utf8,int n,int limit,int* advance,
      int start_26_6,int base,int width,int height,uint8_t *rgba,int radius,int embolden){
    int phase=start_26_6%64;
    int start=start_26_6-phase;
    *advance=0;
    if(!f->count){
        shape(f,utf8,n);
        unsigned len=fit(f,limit,advance,embolden);
        return rgba?paint_shaped(f,len,start,phase,base,width,height,rgba,radius,embolden):0;
    }
    hb_buffer_clear_contents(f->buffer);
    hb_buffer_add_utf8(f->buffer,utf8,n,0,n);
    if(!hb_buffer_allocation_successful(f->buffer))return -1;
    unsigned count;
    const hb_glyph_info_t *input=hb_buffer_get_glyph_infos(f->buffer,&count);
    if(!count)return 0;
    unsigned at=0,next=cluster_end(input,0,count);
    TextFont *face=choose(f,input,at,next);
    int missing=0;
    while(at<count){
        unsigned end=next;
        TextFont *following=NULL;
        while(end<count){
            next=cluster_end(input,end,count);
            following=choose(f,input,end,next);
            if(following!=face)break;
            end=next;
        }
        int begin=(int)input[at].cluster, stop=end<count?(int)input[end].cluster:n;
        shape(face,utf8+begin,stop-begin);
        int used;
        unsigned len=fit(face,limit<0?-1:limit-*advance,&used,embolden);
        if(rgba){
            int mark=paint_shaped(face,len,start+*advance,phase,base,width,height,rgba,radius,embolden);
            if(mark<0)return -1;
            missing+=mark;
        }
        *advance+=used;
        if(len<hb_buffer_get_length(face->buffer))break;
        at=end;face=following;
    }
    return missing;
}
NETDOT2D_API int s2_font_measure_fit_bold(TextFont *f,const char *utf8,int n,int limit,int strength){
    int advance;
    return layout(f,utf8,n,limit,&advance,0,0,0,0,NULL,0,strength)<0?0:advance;
}
NETDOT2D_API int s2_font_measure_fit(TextFont *f,const char *utf8,int n,int limit){
    return s2_font_measure_fit_bold(f,utf8,n,limit,0);
}
NETDOT2D_API int s2_font_measure(TextFont *f,const char *utf8,int n){
    if(f->count)return s2_font_measure_fit(f,utf8,n,-1);
    shape(f,utf8,n);
    unsigned len;const hb_glyph_position_t *p=hb_buffer_get_glyph_positions(f->buffer,&len);
    int width=0;for(unsigned i=0;i<len;i++)width+=p[i].x_advance;
    return width;
}
NETDOT2D_API int s2_font_paint(TextFont *f,const char *utf8,int n,int start,int base,
      int width,int height,uint8_t *rgba){
    int advance;
    return layout(f,utf8,n,-1,&advance,start*64,base,width,height,rgba,0,0);
}
NETDOT2D_API int s2_font_canvas_paint_26_6(TextFont *f,const char *utf8,int n,int start_26_6,int base,
      int width,int height,uint8_t *rgba,int limit,int radius,int embolden){
    int advance;
    return layout(f,utf8,n,limit,&advance,start_26_6,base,width,height,rgba,radius,embolden);
}
