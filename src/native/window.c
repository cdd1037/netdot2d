#include "host.h"

#ifdef NETDOT2D_BOOT_X11
#include <X11/Xlib.h>
#endif

NETDOT2D_API int s2_show_startup_error(const char *message){
    return SDL_ShowSimpleMessageBox(SDL_MESSAGEBOX_ERROR,"NetDot2D",message,NULL)?1:0;
}

NETDOT2D_API int s2_open_file_dialog(Host *h,SDL_DialogFileCallback callback,void *userdata,const char *title,
        const char *directory,int mode,int multiple,const SDL_DialogFileFilter *filters,int count){
    if(!h||!h->window||!callback)return 0;
    SDL_PropertiesID props=SDL_CreateProperties();
    if(!props)return 0;
    bool ok=SDL_SetPointerProperty(props,SDL_PROP_FILE_DIALOG_WINDOW_POINTER,h->window)&&
        SDL_SetBooleanProperty(props,SDL_PROP_FILE_DIALOG_MANY_BOOLEAN,multiple!=0)&&
        (!title||!*title||SDL_SetStringProperty(props,SDL_PROP_FILE_DIALOG_TITLE_STRING,title))&&
        (!directory||!*directory||SDL_SetStringProperty(props,SDL_PROP_FILE_DIALOG_LOCATION_STRING,directory))&&
        (count==0||(SDL_SetPointerProperty(props,SDL_PROP_FILE_DIALOG_FILTERS_POINTER,(void *)filters)&&
                     SDL_SetNumberProperty(props,SDL_PROP_FILE_DIALOG_NFILTERS_NUMBER,count)));
    if(ok)SDL_ShowFileDialogWithProperties(mode==2?SDL_FILEDIALOG_SAVEFILE:mode==1?SDL_FILEDIALOG_OPENFOLDER:SDL_FILEDIALOG_OPENFILE,callback,userdata,props);
    SDL_DestroyProperties(props);
    return ok?1:0;
}

static bool apply_cursor(Host *h,int shape){
    const SDL_SystemCursor mapping[]={
        SDL_SYSTEM_CURSOR_DEFAULT,SDL_SYSTEM_CURSOR_TEXT,SDL_SYSTEM_CURSOR_POINTER,SDL_SYSTEM_CURSOR_CROSSHAIR,
        SDL_SYSTEM_CURSOR_WAIT,SDL_SYSTEM_CURSOR_PROGRESS,SDL_SYSTEM_CURSOR_MOVE,SDL_SYSTEM_CURSOR_POINTER,
        SDL_SYSTEM_CURSOR_NOT_ALLOWED,SDL_SYSTEM_CURSOR_NS_RESIZE,SDL_SYSTEM_CURSOR_EW_RESIZE,
        SDL_SYSTEM_CURSOR_NWSE_RESIZE,SDL_SYSTEM_CURSOR_NESW_RESIZE,SDL_SYSTEM_CURSOR_MOVE,
        SDL_SYSTEM_CURSOR_NS_RESIZE,SDL_SYSTEM_CURSOR_EW_RESIZE,SDL_SYSTEM_CURSOR_DEFAULT
    };
    SDL_Cursor *cursor=h->custom_cursor[shape];
    if(!cursor&&shape!=0){
        cursor=h->standard_cursor[shape];
        if(!cursor)h->standard_cursor[shape]=cursor=SDL_CreateSystemCursor(mapping[shape]);
    }
    return SDL_SetCursor(cursor?cursor:SDL_GetDefaultCursor());
}
NETDOT2D_API int s2_cursor_shape(Host *h,int shape){
    if(!h||!h->window||shape<0||shape>=17)return 0;
    if(!apply_cursor(h,shape))return 0;
    h->cursor_shape=shape;
    return 1;
}
NETDOT2D_API int s2_cursor_texture(Host *h,int shape,const uint8_t *pixels,int w,int ht,int x,int y){
    if(!h||!h->window||shape<0||shape>=17)return 0;
    SDL_Cursor *cursor=NULL;
    if(pixels){
        if(w<1||w>256||ht<1||ht>256||x<0||x>=w||y<0||y>=ht)return 0;
        SDL_Surface *surface=SDL_CreateSurfaceFrom(w,ht,SDL_PIXELFORMAT_RGBA32,(void *)pixels,w*4);
        if(!surface)return 0;
        cursor=SDL_CreateColorCursor(surface,x,y);
        SDL_DestroySurface(surface);
        if(!cursor)return 0;
    }
    SDL_Cursor *old=h->custom_cursor[shape];
    h->custom_cursor[shape]=cursor;
    if(shape==h->cursor_shape&&!apply_cursor(h,shape)){
        h->custom_cursor[shape]=old;
        if(cursor)SDL_DestroyCursor(cursor);
        return 0;
    }
    if(old)SDL_DestroyCursor(old);
    return 1;
}
void destroy_window(Host *h){
    if(!h->window)return;
    SDL_SetCursor(SDL_GetDefaultCursor());
    for(int i=0;i<17;i++){
        if(h->standard_cursor[i])SDL_DestroyCursor(h->standard_cursor[i]);
        if(h->custom_cursor[i])SDL_DestroyCursor(h->custom_cursor[i]);
    }
    SDL_DestroyWindow(h->window);
}

// Godot's small supported key set (Key::SPECIAL = 1 << 22).
static int game_key(SDL_Keycode k){
    if(k>='a'&&k<='z')return (int)k-'a'+'A';
    if(k>=32&&k<=126)return (int)k;
    if(k>=SDLK_F1&&k<=SDLK_F12)return (1<<22)|((int)(k-SDLK_F1)+28);
    if(k>=SDLK_F13&&k<=SDLK_F24)return (1<<22)|((int)(k-SDLK_F13)+40);
    if(k>=SDLK_KP_1&&k<=SDLK_KP_9)return (1<<22)|((int)(k-SDLK_KP_1)+135);
    switch(k){
        case SDLK_ESCAPE:return (1<<22)|1;
        case SDLK_TAB:return (1<<22)|2;
        case SDLK_BACKSPACE:return (1<<22)|4;
        case SDLK_RETURN:return (1<<22)|5;
        case SDLK_LEFT:return (1<<22)|15;
        case SDLK_UP:return (1<<22)|16;
        case SDLK_RIGHT:return (1<<22)|17;
        case SDLK_DOWN:return (1<<22)|18;
        case SDLK_KP_ENTER:return (1<<22)|6;
        case SDLK_INSERT:return (1<<22)|7;
        case SDLK_DELETE:return (1<<22)|8;
        case SDLK_HOME:return (1<<22)|13;
        case SDLK_END:return (1<<22)|14;
        case SDLK_PAGEUP:return (1<<22)|19;
        case SDLK_PAGEDOWN:return (1<<22)|20;
        case SDLK_LSHIFT:case SDLK_RSHIFT:return (1<<22)|21;
        case SDLK_LCTRL:case SDLK_RCTRL:return (1<<22)|22;
        case SDLK_LGUI:case SDLK_RGUI:return (1<<22)|23;
        case SDLK_LALT:case SDLK_RALT:return (1<<22)|24;
        case SDLK_CAPSLOCK:return (1<<22)|25;
        case SDLK_NUMLOCKCLEAR:return (1<<22)|26;
        case SDLK_SCROLLLOCK:return (1<<22)|27;
        case SDLK_KP_MULTIPLY:return (1<<22)|129;
        case SDLK_KP_DIVIDE:return (1<<22)|130;
        case SDLK_KP_MINUS:return (1<<22)|131;
        case SDLK_KP_DECIMAL:case SDLK_KP_PERIOD:return (1<<22)|132;
        case SDLK_KP_PLUS:return (1<<22)|133;
        case SDLK_KP_0:return (1<<22)|134;
        default:return 0;
    }
}
static int physical_key(SDL_Scancode s){
    if(s>=SDL_SCANCODE_A&&s<=SDL_SCANCODE_Z)return 'A'+(s-SDL_SCANCODE_A);
    if(s>=SDL_SCANCODE_1&&s<=SDL_SCANCODE_9)return '1'+(s-SDL_SCANCODE_1);
    if(s==SDL_SCANCODE_0)return '0';
    switch(s){
        case SDL_SCANCODE_MINUS:return '-';case SDL_SCANCODE_EQUALS:return '=';
        case SDL_SCANCODE_LEFTBRACKET:return '[';case SDL_SCANCODE_RIGHTBRACKET:return ']';
        case SDL_SCANCODE_BACKSLASH:return '\\';case SDL_SCANCODE_SEMICOLON:return ';';
        case SDL_SCANCODE_APOSTROPHE:return 39;case SDL_SCANCODE_GRAVE:return 96;
        case SDL_SCANCODE_COMMA:return ',';case SDL_SCANCODE_PERIOD:return '.';case SDL_SCANCODE_SLASH:return '/';
        case SDL_SCANCODE_SPACE:return ' ';
        case SDL_SCANCODE_ESCAPE:return (1<<22)|1;
        case SDL_SCANCODE_TAB:return (1<<22)|2;
        case SDL_SCANCODE_BACKSPACE:return (1<<22)|4;
        case SDL_SCANCODE_RETURN:return (1<<22)|5;
        case SDL_SCANCODE_LEFT:return (1<<22)|15;
        case SDL_SCANCODE_UP:return (1<<22)|16;
        case SDL_SCANCODE_RIGHT:return (1<<22)|17;
        case SDL_SCANCODE_DOWN:return (1<<22)|18;
        case SDL_SCANCODE_DELETE:return (1<<22)|8;
        default:return game_key(SDL_SCANCODE_TO_KEYCODE(s));
    }
}
NETDOT2D_API void s2_window_extent(Host *h,int *pw,int *ph,int *ww,int *wh){
    *pw=*ww=(int)h->width;*ph=*wh=(int)h->height;
    if(h->window){
        SDL_GetWindowSizeInPixels(h->window,pw,ph);
        SDL_GetWindowSize(h->window,ww,wh);
    }
}
static int mouse_mods(SDL_Keymod mods){
    return ((mods&SDL_KMOD_SHIFT)?1:0)|((mods&SDL_KMOD_CTRL)?2:0)|
        ((mods&SDL_KMOD_ALT)?4:0)|((mods&SDL_KMOD_GUI)?8:0);
}
/* Root display bridge. Positions/sizes are SDL window points; framebuffer pixels are separate. */
NETDOT2D_API const char *s2_window_string(Host *h,int title){
    if(!h->window)return title?"":"headless";
    return title?SDL_GetWindowTitle(h->window):SDL_GetCurrentVideoDriver();
}
NETDOT2D_API int s2_window_title(Host *h,const char *title){return h->window&&SDL_SetWindowTitle(h->window,title);}
static SDL_DisplayID screen_id(Host *h,int screen){
    if(!h->window)return SDL_GetPrimaryDisplay();
    if(screen<0)return SDL_GetDisplayForWindow(h->window);
    int n=0;SDL_DisplayID *ids=SDL_GetDisplays(&n);
    SDL_DisplayID id=ids&&screen<n?ids[screen]:0;
    SDL_free(ids);return id;
}
static int screen_index(SDL_DisplayID id){
    int n=0,screen=-1;SDL_DisplayID *ids=SDL_GetDisplays(&n);
    if(ids)for(int i=0;i<n;i++)if(ids[i]==id){screen=i;break;}
    SDL_free(ids);return screen;
}
NETDOT2D_API int s2_window_screen(Host*h,int from_rect,int x,int y,int w,int ht){
    if(!h->window)return 0;
    SDL_Rect rect={x,y,w,ht};
    return screen_index(from_rect?SDL_GetDisplayForRect(&rect):SDL_GetDisplayForWindow(h->window));
}
NETDOT2D_API float s2_window_screen_info(Host*h,int screen,int *rect){
    SDL_DisplayID id=screen_id(h,screen);
    SDL_Rect area={0};float scale=1;
    if(id){
        if(!SDL_GetDisplayUsableBounds(id,&area))SDL_GetDisplayBounds(id,&area);
        float d=SDL_GetDisplayContentScale(id);if(d>0)scale=d;
    }
    rect[0]=area.x;rect[1]=area.y;rect[2]=area.w;rect[3]=area.h;
    return scale;
}
NETDOT2D_API void s2_window_read(Host*h,int *state){
    int x=0,y=0,w=(int)h->width,ht=(int)h->height,top=0,left=0,bottom=0,right=0;
    SDL_WindowFlags flags=0;
    if(h->window){
        SDL_GetWindowPosition(h->window,&x,&y);
        SDL_GetWindowSize(h->window,&w,&ht);
        SDL_GetWindowBordersSize(h->window,&top,&left,&bottom,&right);
        flags=SDL_GetWindowFlags(h->window);
    }
    state[0]=x;state[1]=y;state[2]=w;state[3]=ht;
    state[4]=left;state[5]=top;state[6]=right;state[7]=bottom;
    state[8]=flags&SDL_WINDOW_FULLSCREEN?(SDL_GetWindowFullscreenMode(h->window)?4:3):
        flags&SDL_WINDOW_MAXIMIZED?2:flags&SDL_WINDOW_MINIMIZED?1:0;
    state[9]=(flags&SDL_WINDOW_INPUT_FOCUS)!=0;
    state[10]=h->window?(int)SDL_GetWindowID(h->window):0;
}
// X11 may drop focus to the root when a transient is unmapped. Restore the
// owner only in that gap: if any real window already has focus, leave it alone.
// A regular SDL raise uses the owner's older input timestamp and may be ignored.
static bool restore_owner_focus(Host *h){
#ifdef NETDOT2D_BOOT_X11
    const char *driver=SDL_GetCurrentVideoDriver();
    if(!driver||SDL_strcmp(driver,"x11")!=0)return false;
    SDL_PropertiesID props=SDL_GetWindowProperties(h->window);
    Display *display=SDL_GetPointerProperty(props,SDL_PROP_WINDOW_X11_DISPLAY_POINTER,NULL);
    Window window=(Window)SDL_GetNumberProperty(props,SDL_PROP_WINDOW_X11_WINDOW_NUMBER,0);
    if(!display||!window)return false;
    SDL_SharedObject *xlib=SDL_LoadObject("libX11.so.6");
    if(!xlib)return false;
    int (*get_focus)(Display *,Window *,int *)=(void *)SDL_LoadFunction(xlib,"XGetInputFocus");
    Status (*get_attributes)(Display *,Window,XWindowAttributes *)=(void *)SDL_LoadFunction(xlib,"XGetWindowAttributes");
    int (*set_focus)(Display *,Window,int,Time)=(void *)SDL_LoadFunction(xlib,"XSetInputFocus");
    int (*flush)(Display *)=(void *)SDL_LoadFunction(xlib,"XFlush");
    bool handled=get_focus&&get_attributes&&set_focus&&flush;
    if(handled){
        XWindowAttributes attributes;
        Window focused;
        int revert;
        if(get_attributes(display,window,&attributes)&&attributes.map_state==IsViewable&&
            get_focus(display,&focused,&revert)&&
            (focused==None||focused==PointerRoot||focused==attributes.root)){
            set_focus(display,window,RevertToPointerRoot,CurrentTime);
            flush(display);
        }
    }
    SDL_UnloadObject(xlib);
    return handled;
#else
    (void)h;
    return false;
#endif
}
NETDOT2D_API int s2_window_write(Host*h,int operation,int a,int b){
    if(!h->window)return 0;
    bool ok;
    switch(operation){
        case 0:{
            // Compositors that own placement have no global position setter.
            const char *driver=SDL_GetCurrentVideoDriver();
            if(driver&&(!strcmp(driver,"offscreen")||!strcmp(driver,"wayland")))return 1;
            ok=SDL_SetWindowPosition(h->window,a,b);break;
        }
        case 1: {
            bool sync=h->boot_active||
                (SDL_GetWindowFlags(h->window)&(SDL_WINDOW_HIDDEN|SDL_WINDOW_FULLSCREEN|SDL_WINDOW_MAXIMIZED|SDL_WINDOW_MINIMIZED));
            ok=SDL_SetWindowSize(h->window,a,b);
            // Value 2 is an accepted request, not an OS-confirmed extent.
            if(ok&&!sync)return 2;
            break;
        }
        case 2:
            if(a<0||a>4)return SDL_SetError("Invalid window mode");
            if(a>=3){
                SDL_DisplayMode selected;
                const SDL_DisplayMode *requested=NULL;
                if(a==4){
                    SDL_DisplayID display=SDL_GetDisplayForWindow(h->window);
                    const SDL_DisplayMode *desktop=SDL_GetDesktopDisplayMode(display);
                    if(!desktop||!SDL_GetClosestFullscreenDisplayMode(display,desktop->w,desktop->h,
                            desktop->refresh_rate,true,&selected))
                        return SDL_SetError("The display has no compatible exclusive fullscreen mode");
                    requested=&selected;
                }
                if(!SDL_SetWindowFullscreenMode(h->window,requested)||
                   !SDL_SetWindowFullscreen(h->window,true)||!SDL_SyncWindow(h->window))return 0;
                if(!(SDL_GetWindowFlags(h->window)&SDL_WINDOW_FULLSCREEN)||
                   (SDL_GetWindowFullscreenMode(h->window)!=NULL)!=(a==4))
                    return SDL_SetError("The window backend did not enter the requested fullscreen mode");
                if(!present_boot_color(h))SDL_LogWarn(SDL_LOG_CATEGORY_VIDEO,"NetDot2D boot redraw: %s",SDL_GetError());
                return 1;
            }
            if(SDL_GetWindowFlags(h->window)&SDL_WINDOW_FULLSCREEN){
                if(!SDL_SetWindowFullscreen(h->window,false)||!SDL_SyncWindow(h->window)||
                   !SDL_SetWindowFullscreenMode(h->window,NULL))return 0;
            }
            if(a==1)ok=SDL_MinimizeWindow(h->window);
            else if(a==2)ok=SDL_MaximizeWindow(h->window);
            else if(SDL_GetWindowFlags(h->window)&(SDL_WINDOW_MINIMIZED|SDL_WINDOW_MAXIMIZED))ok=SDL_RestoreWindow(h->window);
            else ok=true;
            break;
        case 3:
            if(!SDL_SetWindowRelativeMouseMode(h->window,a==2))return 0;
            if(!SDL_SetWindowMouseGrab(h->window,a==3||a==4))return 0;
            return a==1||a==2||a==4?SDL_HideCursor():SDL_ShowCursor();
        case 4:ok=SDL_SetWindowMinimumSize(h->window,a,b);break;
        case 5:ok=SDL_SetWindowResizable(h->window,a!=0);break;
        case 6:ok=SDL_SetWindowFocusable(h->window,a!=0);break;
        case 7:ok=SDL_RaiseWindow(h->window);break;
        case 8:ok=SDL_SetWindowModal(h->window,a!=0);break;
        case 9:return restore_owner_focus(h);
        default:return 0;
    }
    if(!ok||!SDL_SyncWindow(h->window))return 0;
    if((operation==1||operation==2)&&!present_boot_color(h))
        SDL_LogWarn(SDL_LOG_CATEGORY_VIDEO,"NetDot2D boot redraw: %s",SDL_GetError());
    return 1;
}
NETDOT2D_API void s2_global_mouse(float *xy){SDL_GetGlobalMouseState(xy,xy+1);}
NETDOT2D_API void s2_warp_mouse(Host*h,float x,float y){if(h->window)SDL_WarpMouseInWindow(h->window,x,y);}
NETDOT2D_API int s2_window_icon(Host*h,int w,int height,const uint8_t *rgba){
    if(!h->window||!rgba||w<=0||height<=0)return 0;
    SDL_Surface *pixels=SDL_CreateSurfaceFrom(w,height,SDL_PIXELFORMAT_RGBA32,(void*)rgba,w*4);
    if(!pixels)return 0;
    int ok=SDL_SetWindowIcon(h->window,pixels);
    SDL_DestroySurface(pixels);
    return ok;
}
NETDOT2D_API uintptr_t s2_window_handle(Host*h){
    if(!h->window)return 0;
    SDL_PropertiesID p=SDL_GetWindowProperties(h->window);
#if defined(_WIN32)
    return (uintptr_t)SDL_GetPointerProperty(p,SDL_PROP_WINDOW_WIN32_HWND_POINTER,NULL);
#elif defined(__APPLE__)
    return (uintptr_t)SDL_GetPointerProperty(p,SDL_PROP_WINDOW_COCOA_WINDOW_POINTER,NULL);
#else
    return (uintptr_t)SDL_GetNumberProperty(p,SDL_PROP_WINDOW_X11_WINDOW_NUMBER,0);
#endif
}
NETDOT2D_API char *s2_clipboard_get(void){return SDL_GetClipboardText();}
NETDOT2D_API void s2_clipboard_free(char *text){SDL_free(text);}
NETDOT2D_API int s2_clipboard_set(const char *text){return SDL_SetClipboardText(text);}
NETDOT2D_API int s2_text_session(Host *h,int enabled){
    return h->window&&(enabled?SDL_StartTextInput(h->window):SDL_StopTextInput(h->window));
}
NETDOT2D_API void s2_text_reset(Host *h){if(h->window)SDL_ClearComposition(h->window);}
NETDOT2D_API int s2_text_area(Host *h,int x,int y,int height){
    int w,ht,pw,ph;
    if(!h->window||!SDL_GetWindowSize(h->window,&w,&ht)||!SDL_GetWindowSizeInPixels(h->window,&pw,&ph)
       ||w<=0||ht<=0||pw<=0||ph<=0)return 0;
    SDL_Rect rect={(int)((int64_t)x*w/pw),(int)((int64_t)y*ht/ph),1,SDL_max(1,(int)((int64_t)height*ht/ph))};
    return SDL_SetTextInputArea(h->window,&rect,0);
}
typedef struct {
    void (*frame)(void *);
    void *context;
} LiveResize;
static bool SDLCALL live_resize_tick(void *context,SDL_Event *event){
    LiveResize *live=context;
    // SDL sends these ticks from the main thread even while its OS event pump is blocked.
    if(event->type==SDL_EVENT_WINDOW_EXPOSED&&event->window.data1==1&&SDL_IsMainThread())
        live->frame(live->context);
    return true;
}
NETDOT2D_API int s2_pump_live(void (*frame)(void *),void *context){
    LiveResize live={frame,context};
    if(!SDL_AddEventWatch(live_resize_tick,&live))return 0;
    SDL_PumpEvents();
    SDL_RemoveEventWatch(live_resize_tick,&live);
    return 1;
}
static int poll_window_event(Host *h,float *xy,int *codes,const char **text,uint32_t *window_id,bool pump){
    SDL_Event e;
    for(;;){
        int result=pump?SDL_PollEvent(&e):SDL_PeepEvents(&e,1,SDL_GETEVENT,SDL_EVENT_FIRST,SDL_EVENT_LAST);
        if(result<=0)return result;
        if(e.type==SDL_EVENT_QUIT)return 1;
        *window_id=0;
        if(e.type>=SDL_EVENT_WINDOW_FIRST&&e.type<=SDL_EVENT_WINDOW_LAST)*window_id=e.window.windowID;
        else switch(e.type){
            case SDL_EVENT_TEXT_INPUT:*window_id=e.text.windowID;break;
            case SDL_EVENT_TEXT_EDITING:*window_id=e.edit.windowID;break;
            case SDL_EVENT_KEY_DOWN:case SDL_EVENT_KEY_UP:*window_id=e.key.windowID;break;
            case SDL_EVENT_MOUSE_MOTION:*window_id=e.motion.windowID;break;
            case SDL_EVENT_MOUSE_WHEEL:*window_id=e.wheel.windowID;break;
            case SDL_EVENT_MOUSE_BUTTON_DOWN:case SDL_EVENT_MOUSE_BUTTON_UP:*window_id=e.button.windowID;break;
            default:break;
        }
        if(e.type==SDL_EVENT_WINDOW_CLOSE_REQUESTED)return 17;
        if(e.type==SDL_EVENT_WINDOW_FOCUS_GAINED)return 18;
        if(e.type==SDL_EVENT_TEXT_INPUT){*text=e.text.text;return 19;}
        if(e.type==SDL_EVENT_TEXT_EDITING){
            *text=e.edit.text;codes[0]=e.edit.start;codes[1]=e.edit.length;return 20;
        }
        if(e.type==SDL_EVENT_WINDOW_RESIZED||e.type==SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED||
           e.type==SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED||e.type==SDL_EVENT_WINDOW_DISPLAY_CHANGED){
            SDL_Window *window=SDL_GetWindowFromID(*window_id);
            int pw,ph,ww,wh;
            if(!window||!SDL_GetWindowSizeInPixels(window,&pw,&ph)||!SDL_GetWindowSize(window,&ww,&wh))continue;
            xy[0]=pw;xy[1]=ph;xy[2]=ww;xy[3]=wh;return 4;
        }
        if(e.type==SDL_EVENT_WINDOW_MOUSE_LEAVE)return 16;
        if(e.type==SDL_EVENT_WINDOW_MOUSE_ENTER){
            SDL_GetMouseState(&xy[0],&xy[1]);return 15;
        }
        if(e.type==SDL_EVENT_WINDOW_FOCUS_LOST){h->mods=SDL_KMOD_NONE;return 11;}
        if(e.type==SDL_EVENT_KEY_DOWN||e.type==SDL_EVENT_KEY_UP){
            h->mods=e.key.mod;
            codes[0]=game_key(e.key.key);
            codes[1]=physical_key(e.key.scancode);
            codes[2]=mouse_mods(e.key.mod)|(e.key.repeat?16:0);
            SDL_Keycode printable=SDL_GetKeyFromScancode(e.key.scancode,e.key.mod,false);
            codes[3]=printable>=32&&printable<127?(int)printable:0;
            if(!codes[3]&&(e.key.mod&SDL_KMOD_NUM)){
                if(codes[0]==((1<<22)|134))codes[3]='0';
                else if(codes[0]>=((1<<22)|135)&&codes[0]<=((1<<22)|143))codes[3]='1'+codes[0]-((1<<22)|135);
            }
            return e.type==SDL_EVENT_KEY_DOWN?9:10;
        }
        if(e.type==SDL_EVENT_MOUSE_MOTION||e.type==SDL_EVENT_MOUSE_WHEEL){
            if(e.type==SDL_EVENT_MOUSE_MOTION){
                xy[0]=e.motion.x;xy[1]=e.motion.y;
                xy[2]=e.motion.xrel;xy[3]=e.motion.yrel;
                codes[2]=mouse_mods(h->mods);
                return 12;
            }
            float y=e.wheel.y,x=e.wheel.x;
            if(!x&&!y)continue;
            int sign=e.wheel.direction==SDL_MOUSEWHEEL_FLIPPED?-1:1;
            xy[2]=sign*x;xy[3]=sign*y;codes[2]=mouse_mods(h->mods);
            xy[0]=e.wheel.mouse_x;xy[1]=e.wheel.mouse_y;
            return 13;
        }
        if(e.type==SDL_EVENT_MOUSE_BUTTON_DOWN || e.type==SDL_EVENT_MOUSE_BUTTON_UP){
            codes[0]=e.button.button==SDL_BUTTON_LEFT?1:e.button.button==SDL_BUTTON_RIGHT?2:
                e.button.button==SDL_BUTTON_MIDDLE?3:e.button.button==SDL_BUTTON_X1?8:e.button.button==SDL_BUTTON_X2?9:0;
            codes[1]=e.button.clicks;codes[2]=mouse_mods(h->mods);
            if(!codes[0])continue;
            xy[0]=e.button.x;xy[1]=e.button.y;
            return e.type==SDL_EVENT_MOUSE_BUTTON_DOWN?2:3;
        }
    }
}

NETDOT2D_API int s2_poll_v9(Host *h,float *xy,int *codes,const char **text,uint32_t *window_id){
    return poll_window_event(h,xy,codes,text,window_id,true);
}
NETDOT2D_API int s2_poll_queued(Host *h,float *xy,int *codes,const char **text,uint32_t *window_id){
    return poll_window_event(h,xy,codes,text,window_id,false);
}
