#include "text_system.h"
#include <SDL3/SDL_loadso.h>
#include <string.h>

// Fontconfig is a system service, not a dependency of the portable bridge.
typedef struct FcPattern FcPattern;
typedef struct FcCharSet FcCharSet;
typedef struct FcConfig FcConfig;
static struct {
    int (*init)(void);
    FcPattern *(*pattern_create)(void);
    void (*pattern_destroy)(FcPattern *);
    FcCharSet *(*charset_create)(void);
    void (*charset_destroy)(FcCharSet *);
    int (*charset_add)(FcCharSet *,uint32_t);
    int (*add_charset)(FcPattern *,const char *,const FcCharSet *);
    int (*add_string)(FcPattern *,const char *,const unsigned char *);
    int (*add_integer)(FcPattern *,const char *,int);
    int (*substitute)(FcConfig *,FcPattern *,int);
    void (*defaults)(FcPattern *);
    FcPattern *(*match)(FcConfig *,FcPattern *,int *);
    int (*get_string)(const FcPattern *,const char *,int,unsigned char **);
    int (*get_integer)(const FcPattern *,const char *,int,int *);
} fc;

static int load_fontconfig(void){
    static int loaded=-1;
    if(loaded>=0)return loaded;
    loaded=0; // Font layout is confined to the player thread.
    SDL_SharedObject *library=SDL_LoadObject("libfontconfig.so.1");
    if(!library)return 0;
#define FC(field,name) do { SDL_FunctionPointer p=SDL_LoadFunction(library,name); \
    if(!p)goto fail; memcpy(&fc.field,&p,sizeof p); } while(0)
    FC(init,"FcInit");FC(pattern_create,"FcPatternCreate");FC(pattern_destroy,"FcPatternDestroy");
    FC(charset_create,"FcCharSetCreate");FC(charset_destroy,"FcCharSetDestroy");FC(charset_add,"FcCharSetAddChar");
    FC(add_charset,"FcPatternAddCharSet");FC(add_string,"FcPatternAddString");FC(add_integer,"FcPatternAddInteger");
    FC(substitute,"FcConfigSubstitute");FC(defaults,"FcDefaultSubstitute");FC(match,"FcFontMatch");
    FC(get_string,"FcPatternGetString");FC(get_integer,"FcPatternGetInteger");
#undef FC
    if(!fc.init())goto fail;
    return loaded=1; // Keep the function pointers valid for the process lifetime.
fail:
    SDL_UnloadObject(library);
    return 0;
}

int netdot2d_system_font(const char *family,const char *locale,int bold,int italic,
    const char *utf8,int bytes,const uint32_t *chars,int count,SystemFontMatch *out){
    (void)utf8;(void)bytes;
    if(!load_fontconfig())return 0;
    FcPattern *pattern=fc.pattern_create(),*result=NULL;
    FcCharSet *charset=fc.charset_create();
    int ok=0,status=0;
    if(!pattern||!charset)goto done;
    for(int i=0;i<count;i++)if(!fc.charset_add(charset,chars[i]))goto done;
    if(!fc.add_charset(pattern,"charset",charset))goto done;
    fc.add_string(pattern,"family",(const unsigned char *)(family&&*family?family:"sans-serif"));
    if(locale&&*locale)fc.add_string(pattern,"lang",(const unsigned char *)locale);
    fc.add_integer(pattern,"weight",bold?200:80);
    fc.add_integer(pattern,"slant",italic?100:0);
    fc.substitute(NULL,pattern,0); // FcMatchPattern
    fc.defaults(pattern);
    result=fc.match(NULL,pattern,&status);
    unsigned char *name=NULL;
    if(result&&fc.get_string(result,"file",0,&name)==0&&name&&strlen((const char *)name)<sizeof out->path){
        strcpy(out->path,(const char *)name);
        if(fc.get_integer(result,"index",0,&out->index)!=0)out->index=0;
        ok=1;
    }
done:
    if(result)fc.pattern_destroy(result);
    if(pattern)fc.pattern_destroy(pattern);
    if(charset)fc.charset_destroy(charset);
    return ok;
}
