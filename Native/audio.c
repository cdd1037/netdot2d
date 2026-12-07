#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>
#define STB_VORBIS_NO_STDIO
#include "vendor/stb_vorbis.c"

const char *s2_audio_error(void){return SDL_GetError();}
const char *s2_audio_driver(void){return SDL_GetCurrentAudioDriver();}
SDL_AudioStream *s2_audio_open(void){
    if(!SDL_InitSubSystem(SDL_INIT_AUDIO))return NULL;
    SDL_AudioSpec spec={.format=SDL_AUDIO_F32,.channels=2,.freq=48000};
    SDL_AudioStream *s=SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK,&spec,NULL,NULL);
    if(s && !SDL_ResumeAudioStreamDevice(s)){SDL_DestroyAudioStream(s);s=NULL;}
    if(!s){
        char err[512];
        SDL_strlcpy(err,SDL_GetError(),sizeof err);SDL_QuitSubSystem(SDL_INIT_AUDIO);SDL_SetError("%s",err);
    }
    return s;
}
int s2_audio_queued(SDL_AudioStream *s){return SDL_GetAudioStreamQueued(s);}
int s2_audio_put(SDL_AudioStream *s,const float *buffer,int frames){
    return SDL_PutAudioStreamData(s,buffer,frames*2*(int)sizeof(float));
}
void s2_audio_close(SDL_AudioStream *s){SDL_DestroyAudioStream(s);SDL_QuitSubSystem(SDL_INIT_AUDIO);}

typedef struct {stb_vorbis *v; unsigned char *data;} Vorbis;
Vorbis *s2_vorbis_open(const unsigned char *src,int len,int* rate,int* channels,int* frames){
    Vorbis *x=calloc(1,sizeof *x); if(!x)return NULL;
    x->data=malloc(len);if(!x->data){free(x);return NULL;}
    memcpy(x->data,src,len);
    int e=0;x->v=stb_vorbis_open_memory(x->data,len,&e,NULL);
    if(!x->v){free(x->data);free(x);SDL_SetError("Vorbis open: %d",e);return NULL;}
    stb_vorbis_info info=stb_vorbis_get_info(x->v);
    *rate=(int)info.sample_rate; *channels=info.channels;
    *frames=(int)stb_vorbis_stream_length_in_samples(x->v);
    return x;
}
int s2_vorbis_read(Vorbis*x,float*out,int channels,int frames){
    return stb_vorbis_get_samples_float_interleaved(x->v,channels,out,channels*frames);
}
int s2_vorbis_seek(Vorbis*x,unsigned frame){return stb_vorbis_seek(x->v,frame);}
void s2_vorbis_close(Vorbis*x){stb_vorbis_close(x->v);free(x->data);free(x);}
