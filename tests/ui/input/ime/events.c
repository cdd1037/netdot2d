#include <SDL3/SDL.h>

int ime_push(int kind) {
    SDL_Window *window=SDL_GetKeyboardFocus();
    if(!window)return 0;
    SDL_Event e={0};
    switch(kind){
        case 0: case 1:
            e.edit.type=SDL_EVENT_TEXT_EDITING;
            e.edit.windowID=SDL_GetWindowID(window);
            e.edit.text=kind==0?"拼𠮷":"";
            e.edit.start=kind==0?1:-1;
            e.edit.length=kind==0?1:-1;
            break;
        case 2:
            e.text.type=SDL_EVENT_TEXT_INPUT;
            e.text.windowID=SDL_GetWindowID(window);
            e.text.text="丞相𠮷";
            break;
        case 3: case 4:
            e.key.type=kind==3?SDL_EVENT_KEY_DOWN:SDL_EVENT_KEY_UP;
            e.key.windowID=SDL_GetWindowID(window);
            e.key.scancode=SDL_SCANCODE_RETURN;
            e.key.key=SDLK_RETURN;
            e.key.down=kind==3;
            break;
        case 5: case 6:
            e.button.type=kind==5?SDL_EVENT_MOUSE_BUTTON_DOWN:SDL_EVENT_MOUSE_BUTTON_UP;
            e.button.windowID=SDL_GetWindowID(window);
            e.button.button=SDL_BUTTON_LEFT;
            e.button.down=kind==5;
            e.button.clicks=1;
            e.button.x=35;
            e.button.y=110;
            break;
        case 7: case 8: case 9: case 10: case 11: case 12:
            e.key.type=(kind&1)?SDL_EVENT_KEY_DOWN:SDL_EVENT_KEY_UP;
            e.key.windowID=SDL_GetWindowID(window);
            e.key.scancode=kind<=8?SDL_SCANCODE_C:kind<=10?SDL_SCANCODE_X:SDL_SCANCODE_V;
            e.key.key=kind<=8?SDLK_C:kind<=10?SDLK_X:SDLK_V;
            e.key.mod=SDL_KMOD_LCTRL;
            e.key.down=(kind&1)!=0;
            break;
        default:return 0;
    }
    return SDL_PushEvent(&e)?1:0;
}
int ime_area_y(void){
    SDL_Window *window=SDL_GetKeyboardFocus();
    SDL_Rect rect={0};
    return window&&SDL_GetTextInputArea(window,&rect,NULL)?rect.y:-1;
}
