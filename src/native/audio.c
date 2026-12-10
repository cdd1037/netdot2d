#include "bridge_api.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>
#ifndef NETDOT2D_XIPH_VORBIS
#define STB_VORBIS_NO_STDIO
#include "vendor/stb_vorbis.c"
#endif

NETDOT2D_API const char *s2_audio_error(void){return SDL_GetError();}
NETDOT2D_API const char *s2_audio_driver(void){return SDL_GetCurrentAudioDriver();}
NETDOT2D_API SDL_AudioStream *s2_audio_open(void){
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
NETDOT2D_API int s2_audio_queued(SDL_AudioStream *s){return SDL_GetAudioStreamQueued(s);}
NETDOT2D_API double s2_audio_device_buffer_time(SDL_AudioStream *s){
    SDL_AudioSpec spec;
    int frames;
    if(!SDL_GetAudioDeviceFormat(SDL_GetAudioStreamDevice(s),&spec,&frames)||spec.freq<=0)return 0;
    return frames/(double)spec.freq;
}
NETDOT2D_API int s2_audio_put(SDL_AudioStream *s,const float *buffer,int frames){
    return SDL_PutAudioStreamData(s,buffer,frames*2*(int)sizeof(float));
}
NETDOT2D_API void s2_audio_close(SDL_AudioStream *s){SDL_DestroyAudioStream(s);SDL_QuitSubSystem(SDL_INIT_AUDIO);}

#ifndef NETDOT2D_XIPH_VORBIS
typedef struct {stb_vorbis *v; unsigned char *data;} Vorbis;
NETDOT2D_API Vorbis *s2_vorbis_open(const unsigned char *src,int len,int* rate,int* channels,int* frames){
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
NETDOT2D_API int s2_vorbis_read(Vorbis*x,float*out,int channels,int frames){
    return stb_vorbis_get_samples_float_interleaved(x->v,channels,out,channels*frames);
}
NETDOT2D_API int s2_vorbis_seek(Vorbis*x,unsigned frame){return stb_vorbis_seek(x->v,frame);}
NETDOT2D_API void s2_vorbis_close(Vorbis*x){stb_vorbis_close(x->v);free(x->data);free(x);}

#endif

#ifdef NETDOT2D_MP3
#define DR_MP3_IMPLEMENTATION
#define DR_MP3_ONLY_MP3
#define DR_MP3_NO_STDIO
#define DRMP3_API static
#include "vendor/dr_mp3.h"
#include <limits.h>

typedef struct {
    drmp3 decoder;
    drmp3_seek_point *index;
} Mp3;

NETDOT2D_API void s2_mp3_close(Mp3 *mp3)
{
    drmp3_uninit(&mp3->decoder);
    free(mp3->index);
    free(mp3);
}

// The caller pins immutable compressed bytes for this voice's lifetime.
NETDOT2D_API Mp3 *s2_mp3_open(const void *source,int size,int *rate,int *channels,int *frames)
{
    if(size<=0)return NULL;
    Mp3 *mp3=calloc(1,sizeof *mp3);
    if(!mp3)return NULL;
    if(!drmp3_init_memory(&mp3->decoder,source,(size_t)size,NULL)){
        free(mp3);return NULL;
    }
    drmp3 *d=&mp3->decoder;
    drmp3_uint64 total=drmp3_get_pcm_frame_count(d);
    if(d->sampleRate<8000||d->sampleRate>192000||d->channels<1||d->channels>2||total==0||total>INT_MAX){
        s2_mp3_close(mp3);return NULL;
    }

    // Keep seeks on long BGM bounded. Build the sparse index outside the mixer.
    drmp3_uint64 slots=total/d->sampleRate;
    if(slots>=10){
        drmp3_uint32 count=(drmp3_uint32)(slots>4096?4096:slots);
        mp3->index=calloc(count,sizeof *mp3->index);
        if(mp3->index&&drmp3_calculate_seek_points(d,&count,mp3->index))
            drmp3_bind_seek_table(d,count,mp3->index);
    }
    *rate=(int)d->sampleRate;*channels=(int)d->channels;*frames=(int)total;
    return mp3;
}
NETDOT2D_API int s2_mp3_read(Mp3 *mp3,float *out,int frames)
{
    return (int)drmp3_read_pcm_frames_f32(&mp3->decoder,(drmp3_uint64)frames,out);
}
NETDOT2D_API int s2_mp3_seek(Mp3 *mp3,int frame)
{
    return frame>=0&&drmp3_seek_to_pcm_frame(&mp3->decoder,(drmp3_uint64)frame);
}
#endif
