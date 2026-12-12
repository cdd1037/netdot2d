#include "text_system.h"
#include <windows.h>
#include <dwrite_2.h>

template<class T> struct Com {
    T *ptr=nullptr;
    ~Com(){if(ptr)ptr->Release();}
    T *operator->() const{return ptr;}
};

class TextSource final : public IDWriteTextAnalysisSource {
    const wchar_t *text,*locale;
    UINT32 length;
public:
    TextSource(const wchar_t *text,UINT32 length,const wchar_t *locale):text(text),locale(locale),length(length){}
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid,void **out) override {
        *out=nullptr;
        if(iid!=__uuidof(IUnknown)&&iid!=__uuidof(IDWriteTextAnalysisSource))return E_NOINTERFACE;
        *out=static_cast<IDWriteTextAnalysisSource *>(this);AddRef();return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override{return ++refs;}
    ULONG STDMETHODCALLTYPE Release() override{return --refs;}
    HRESULT STDMETHODCALLTYPE GetTextAtPosition(UINT32 pos,const wchar_t **start,UINT32 *count) override {
        *start=pos<length?text+pos:nullptr;*count=pos<length?length-pos:0;return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetTextBeforePosition(UINT32 pos,const wchar_t **start,UINT32 *count) override {
        *start=pos&&pos<=length?text:nullptr;*count=*start?pos:0;return S_OK;
    }
    DWRITE_READING_DIRECTION STDMETHODCALLTYPE GetParagraphReadingDirection() override {
        return DWRITE_READING_DIRECTION_LEFT_TO_RIGHT;
    }
    HRESULT STDMETHODCALLTYPE GetLocaleName(UINT32 pos,UINT32 *count,const wchar_t **name) override {
        *name=locale;*count=pos<length?length-pos:0;return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetNumberSubstitution(UINT32 pos,UINT32 *count,IDWriteNumberSubstitution **substitution) override {
        *substitution=nullptr;*count=pos<length?length-pos:0;return S_OK;
    }
private:
    ULONG refs=1; // The analyzer only uses this stack source during MapCharacters.
};

int netdot2d_system_font(const char *family,const char *locale,int bold,int italic,
    const char *utf8,int bytes,const uint32_t *chars,int count,SystemFontMatch *out){
    (void)chars;(void)count;
    wchar_t text[96],base[256]={},language[LOCALE_NAME_MAX_LENGTH]={};
    int length=MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,utf8,bytes,text,96);
    if(!length)return 0;
    if(family)MultiByteToWideChar(CP_UTF8,0,family,-1,base,256);
    if(locale&&*locale)MultiByteToWideChar(CP_UTF8,0,locale,-1,language,LOCALE_NAME_MAX_LENGTH);
    if(!*language)GetUserDefaultLocaleName(language,LOCALE_NAME_MAX_LENGTH);
    Com<IDWriteFactory2> factory;
    Com<IDWriteFontFallback> fallback;
    if(FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED,__uuidof(IDWriteFactory2),
        reinterpret_cast<IUnknown **>(&factory.ptr)))||FAILED(factory->GetSystemFontFallback(&fallback.ptr)))return 0;
    TextSource source(text,static_cast<UINT32>(length),language);
    Com<IDWriteFont> font;
    UINT32 mapped=0;
    if(FAILED(fallback->MapCharacters(&source,0,length,nullptr,*base?base:nullptr,
        bold?DWRITE_FONT_WEIGHT_BOLD:DWRITE_FONT_WEIGHT_NORMAL,italic?DWRITE_FONT_STYLE_ITALIC:DWRITE_FONT_STYLE_NORMAL,
        DWRITE_FONT_STRETCH_NORMAL,&mapped,&font.ptr,&out->scale))||!font.ptr||mapped!=static_cast<UINT32>(length))return 0;
    Com<IDWriteFontFace> face;
    Com<IDWriteFontFile> file;
    UINT32 files=0;
    if(FAILED(font->CreateFontFace(&face.ptr))||FAILED(face->GetFiles(&files,nullptr))||files!=1||
       FAILED(face->GetFiles(&files,&file.ptr)))return 0;
    Com<IDWriteFontFileLoader> loader;
    Com<IDWriteLocalFontFileLoader> local;
    const void *key=nullptr;
    UINT32 key_size=0,path_length=0;
    if(FAILED(file->GetLoader(&loader.ptr))||FAILED(loader->QueryInterface(__uuidof(IDWriteLocalFontFileLoader),
        reinterpret_cast<void **>(&local.ptr)))||FAILED(file->GetReferenceKey(&key,&key_size))||
        FAILED(local->GetFilePathLengthFromKey(key,key_size,&path_length))||path_length>=4096)return 0;
    wchar_t path[4096];
    if(FAILED(local->GetFilePathFromKey(key,key_size,path,path_length+1))||
       !WideCharToMultiByte(CP_UTF8,0,path,-1,out->path,sizeof out->path,nullptr,nullptr))return 0;
    out->index=static_cast<int>(face->GetIndex());
    return 1;
}
