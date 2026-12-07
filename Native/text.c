#include <ft2build.h>
#include FT_FREETYPE_H
#include <hb.h>
#include <hb-ft.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

typedef struct {
    FT_Library lib;
    FT_Face face;
    hb_font_t *font;
    hb_buffer_t *buffer;
    unsigned char *bytes;
    int point;
} TextFont;

void s2_font_close(TextFont *f){
    if(!f)return;
    if(f->buffer)hb_buffer_destroy(f->buffer);
    if(f->font)hb_font_destroy(f->font);
    if(f->face)FT_Done_Face(f->face);
    if(f->lib)FT_Done_FreeType(f->lib);
    free(f->bytes);free(f);
}
TextFont *s2_font_open(const uint8_t *source,int length,int point){
    TextFont *f=calloc(1,sizeof *f);
    if(!f)return NULL;
    f->bytes=malloc(length);
    if(!f->bytes)goto fail;
    memcpy(f->bytes,source,length);
    if(FT_Init_FreeType(&f->lib)||FT_New_Memory_Face(f->lib,f->bytes,length,0,&f->face)||
       FT_Set_Pixel_Sizes(f->face,0,point))goto fail;
    f->font=hb_ft_font_create_referenced(f->face);
    f->buffer=hb_buffer_create();
    if(f->font==hb_font_get_empty()||!hb_buffer_allocation_successful(f->buffer))goto fail;
    hb_ft_font_set_load_flags(f->font,FT_LOAD_DEFAULT);
    f->point=point;
    return f;
fail:
    s2_font_close(f);return NULL;
}
int s2_font_size(TextFont *f,int point){
    if(f->point==point)return 1;
    if(FT_Set_Pixel_Sizes(f->face,0,point))return 0;
    hb_ft_font_changed(f->font);f->point=point;
    return 1;
}
void s2_font_metrics(TextFont *f,int *asc,int *desc){
    *asc=(int)((f->face->size->metrics.ascender+63)/64);
    *desc=(int)((63-f->face->size->metrics.descender)/64);
}
static void shape(TextFont *f,const char *utf8,int n){
    hb_buffer_clear_contents(f->buffer);
    hb_buffer_add_utf8(f->buffer,utf8,n,0,n);
    hb_buffer_guess_segment_properties(f->buffer);
    hb_shape(f->font,f->buffer,NULL,0);
}
int s2_font_measure(TextFont *f,const char *utf8,int n){
    shape(f,utf8,n);
    unsigned len;const hb_glyph_position_t *p=hb_buffer_get_glyph_positions(f->buffer,&len);
    int width=0;for(unsigned i=0;i<len;i++)width+=p[i].x_advance;
    return width;
}
static int round26(int x){return x>=0?(x+32)/64:-((-x+32)/64);}
int s2_font_paint(TextFont *f,const char *utf8,int n,int start,int base,
      int width,int height,uint8_t *rgba){
    shape(f,utf8,n);
    unsigned len;const hb_glyph_info_t *g=hb_buffer_get_glyph_infos(f->buffer,&len);
    const hb_glyph_position_t *p=hb_buffer_get_glyph_positions(f->buffer,NULL);
    int cx=start*64,cy=base*64,missing=0;
    for(unsigned i=0;i<len;i++){
        if(g[i].codepoint==0)missing++;
        if(!FT_Load_Glyph(f->face,g[i].codepoint,FT_LOAD_DEFAULT)&&
           !FT_Render_Glyph(f->face->glyph,FT_RENDER_MODE_NORMAL)){
            FT_GlyphSlot glyph=f->face->glyph;
            FT_Bitmap *b=&glyph->bitmap;
            if(b->pixel_mode==FT_PIXEL_MODE_GRAY){
                int x=round26(cx+p[i].x_offset)+glyph->bitmap_left;
                int y=round26(cy-p[i].y_offset)-glyph->bitmap_top;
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
        }
        cx+=p[i].x_advance;cy-=p[i].y_advance;
    }
    return missing;
}
