#ifndef NETDOT2D_TEXT_SYSTEM_H
#define NETDOT2D_TEXT_SYSTEM_H

#include <stdint.h>

typedef struct SystemFontMatch {
    char path[4096];
    char postscript[256];
    int index;
    float scale;
} SystemFontMatch;

#ifdef __cplusplus
extern "C" {
#endif
int netdot2d_system_font(const char *family,const char *locale,int bold,int italic,
    const char *utf8,int bytes,const uint32_t *chars,int count,SystemFontMatch *match);
#ifdef __cplusplus
}
#endif

#endif
