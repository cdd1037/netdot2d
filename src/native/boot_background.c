// Cover the visible client area before the GPU can present game content.
#include "host.h"

#if defined(_WIN32)
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <commctrl.h>

static HWND native_window(Host *h){
    return SDL_GetPointerProperty(SDL_GetWindowProperties(h->window),SDL_PROP_WINDOW_WIN32_HWND_POINTER,NULL);
}
static LRESULT CALLBACK erase_boot_background(HWND hwnd,UINT message,WPARAM wparam,LPARAM lparam,
                                               UINT_PTR id,DWORD_PTR data){
    (void)id;
    if(message==WM_ERASEBKGND){
        RECT rect;
        if(GetClientRect(hwnd,&rect)&&FillRect((HDC)wparam,&rect,(HBRUSH)data))return 1;
    }
    return DefSubclassProc(hwnd,message,wparam,lparam);
}
void install_boot_background(Host *h,uint32_t rgb){
    HWND hwnd=native_window(h);
    if(!hwnd)return;
    HBRUSH brush=CreateSolidBrush(RGB((rgb>>16)&255,(rgb>>8)&255,rgb&255));
    if(!brush)return;
    if(SetWindowSubclass(hwnd,erase_boot_background,1,(DWORD_PTR)brush))h->boot_background=brush;
    else DeleteObject(brush);
}
void remove_boot_background(Host *h){
    if(!h->boot_background)return;
    RemoveWindowSubclass(native_window(h),erase_boot_background,1);
    DeleteObject(h->boot_background);
    h->boot_background=NULL;
}

#elif defined(NETDOT2D_BOOT_X11)
#include <X11/Xlib.h>

static Window native_window(Host *h,Display **display){
    SDL_PropertiesID props=SDL_GetWindowProperties(h->window);
    *display=SDL_GetPointerProperty(props,SDL_PROP_WINDOW_X11_DISPLAY_POINTER,NULL);
    return (Window)SDL_GetNumberProperty(props,SDL_PROP_WINDOW_X11_WINDOW_NUMBER,0);
}
void install_boot_background(Host *h,uint32_t rgb){
    Display *display;
    Window window=native_window(h,&display);
    if(!display||!window)return;
    SDL_SharedObject *xlib=SDL_LoadObject("libX11.so.6");
    if(!xlib)return;
    Status (*get_attributes)(Display *,Window,XWindowAttributes *)=
        (Status (*)(Display *,Window,XWindowAttributes *))SDL_LoadFunction(xlib,"XGetWindowAttributes");
    Status (*alloc_color)(Display *,Colormap,XColor *)=
        (Status (*)(Display *,Colormap,XColor *))SDL_LoadFunction(xlib,"XAllocColor");
    int (*set_background)(Display *,Window,unsigned long)=
        (int (*)(Display *,Window,unsigned long))SDL_LoadFunction(xlib,"XSetWindowBackground");
    XWindowAttributes attr;
    XColor color={.red=((rgb>>16)&255)*257,.green=((rgb>>8)&255)*257,.blue=(rgb&255)*257};
    if(get_attributes&&alloc_color&&set_background&&get_attributes(display,window,&attr)
       &&alloc_color(display,attr.colormap,&color)){
        set_background(display,window,color.pixel);
        h->boot_background=xlib;
    }else SDL_UnloadObject(xlib);
}
void remove_boot_background(Host *h){
    if(!h->boot_background)return;
    SDL_SharedObject *xlib=h->boot_background;
    Display *display;
    Window window=native_window(h,&display);
    int (*set_pixmap)(Display *,Window,Pixmap)=
        (int (*)(Display *,Window,Pixmap))SDL_LoadFunction(xlib,"XSetWindowBackgroundPixmap");
    if(set_pixmap&&display&&window)set_pixmap(display,window,None); // SDL's normal X11 background.
    SDL_UnloadObject(xlib);
    h->boot_background=NULL;
}
#else
void install_boot_background(Host *h,uint32_t rgb){(void)h;(void)rgb;}
void remove_boot_background(Host *h){(void)h;}
#endif
