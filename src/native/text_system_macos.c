#include "text_system.h"
#include <CoreText/CoreText.h>
#include <stdbool.h>

int netdot2d_system_font(const char *family,const char *locale,int bold,int italic,
    const char *utf8,int bytes,const uint32_t *chars,int count,SystemFontMatch *out){
    (void)chars;(void)count;
    CFStringRef name=family&&*family?CFStringCreateWithCString(NULL,family,kCFStringEncodingUTF8):NULL;
    CTFontRef base=CTFontCreateWithName(name?name:CFSTR("Helvetica"),12,NULL);
    if(name)CFRelease(name);
    if(!base)return 0;
    CTFontSymbolicTraits traits=(bold?kCTFontBoldTrait:0)|(italic?kCTFontItalicTrait:0);
    if(traits){
        CTFontRef styled=CTFontCreateCopyWithSymbolicTraits(base,0,NULL,traits,traits);
        if(styled){CFRelease(base);base=styled;}
    }
    CFStringRef text=CFStringCreateWithBytes(NULL,(const UInt8 *)utf8,bytes,kCFStringEncodingUTF8,false);
    CFStringRef lang=locale&&*locale?CFStringCreateWithCString(NULL,locale,kCFStringEncodingUTF8):NULL;
    CTFontRef font=text?CTFontCreateForStringWithLanguage(base,text,CFRangeMake(0,CFStringGetLength(text)),lang):NULL;
    int ok=0;
    if(font){
        CFURLRef url=CTFontCopyAttribute(font,kCTFontURLAttribute);
        CFStringRef postscript=CTFontCopyPostScriptName(font);
        if(url&&postscript&&CFURLGetFileSystemRepresentation(url,true,(UInt8 *)out->path,sizeof out->path)&&
           CFStringGetCString(postscript,out->postscript,sizeof out->postscript,kCFStringEncodingUTF8)){
            out->index=-1; // A TTC is identified by PostScript name, not by the family name.
            ok=1;
        }
        if(postscript)CFRelease(postscript);
        if(url)CFRelease(url);
        CFRelease(font);
    }
    if(lang)CFRelease(lang);
    if(text)CFRelease(text);
    CFRelease(base);
    return ok;
}
