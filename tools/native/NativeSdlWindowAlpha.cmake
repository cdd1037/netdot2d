# Scoped patch for the pinned SDL embedded on Windows and Linux.
# "netdot2d.vulkan.alpha" is private: the platform sets it only after it has
# created a native window that can participate in alpha compositing.
function(netdot2d_sdl_alpha_replace path before after)
  string(FIND "${patched}" "${before}" match)
  if(match EQUAL -1)
    message(FATAL_ERROR "SDL window alpha patch no longer matches ${path}")
  endif()
  string(REPLACE "${before}" "${after}" patched "${patched}")
  set(patched "${patched}" PARENT_SCOPE)
endfunction()

function(netdot2d_sdl_alpha_stage source staged path)
  set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${source}/${path}")
  # Always start from pristine SDL; reconfiguring does not reapply a patch.
  file(READ "${source}/${path}" patched)
  set(i 3)
  while(i LESS ARGC)
    set(before "${ARGV${i}}")
    math(EXPR i "${i}+1")
    netdot2d_sdl_alpha_replace("${path}" "${before}" "${ARGV${i}}")
    math(EXPR i "${i}+1")
  endwhile()
  file(CONFIGURE OUTPUT "${staged}/${path}" CONTENT "@patched@" @ONLY)
endfunction()

function(netdot2d_sdl_window_alpha source staged)
  netdot2d_sdl_alpha_stage("${source}" "${staged}" src/gpu/SDL_gpu.c
[=[    if ((window->flags & SDL_WINDOW_TRANSPARENT) != 0) {
        return SDL_SetError("The GPU API doesn't support transparent windows");
    }]=]
[=[    if ((window->flags & SDL_WINDOW_TRANSPARENT) != 0 &&
        (SDL_strcmp(SDL_GetGPUDeviceDriver(device), "vulkan") != 0 ||
         !SDL_GetBooleanProperty(SDL_GetWindowProperties(window), "netdot2d.vulkan.alpha", false))) {
        return SDL_SetError("Vulkan alpha composition is unavailable for this native window");
    }]=])
  netdot2d_sdl_alpha_stage("${source}" "${staged}" src/gpu/vulkan/SDL_gpu_vulkan.c
[=[    swapchainCreateInfo.sType = VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR;]=]
[=[    // NetDot2D draws premultiplied alpha. INHERIT is only allowed when the
    // platform has created the matching native surface (Win32 DWM or X11 ARGB).
    if ((windowData->window->flags & SDL_WINDOW_TRANSPARENT) &&
        compositeAlphaFlag != VK_COMPOSITE_ALPHA_PRE_MULTIPLIED_BIT_KHR &&
        compositeAlphaFlag != VK_COMPOSITE_ALPHA_INHERIT_BIT_KHR) {
        SDL_free(swapchainSupportDetails.formats);
        SDL_free(swapchainSupportDetails.presentModes);
        SDL_SetError("Vulkan swapchain does not support premultiplied native alpha");
        return 0;
    }
    swapchainCreateInfo.sType = VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR;]=])
  netdot2d_sdl_alpha_stage("${source}" "${staged}" src/video/windows/SDL_windowswindow.c
[=[            videodata->DwmEnableBlurBehindWindow(hwnd, &bb);]=]
[=[            if (rgn && SUCCEEDED(videodata->DwmEnableBlurBehindWindow(hwnd, &bb))) {
                SDL_SetBooleanProperty(SDL_GetWindowProperties(window), "netdot2d.vulkan.alpha", true);
            }]=])
  netdot2d_sdl_alpha_stage("${source}" "${staged}" src/video/x11/SDL_x11window.c
[=[        visual = displaydata->visual;
        depth = displaydata->depth;
    }

    xattr.override_redirect]=]
[=[        visual = displaydata->visual;
        depth = displaydata->depth;
    }

    const bool alpha_window = (window->flags & (SDL_WINDOW_TRANSPARENT | SDL_WINDOW_VULKAN)) ==
                              (SDL_WINDOW_TRANSPARENT | SDL_WINDOW_VULKAN);
    if (alpha_window) {
        char selection[32];
        SDL_snprintf(selection, sizeof(selection), "_NET_WM_CM_S%d", screen);
        Atom owner = X11_XInternAtom(display, selection, True);
        XVisualInfo info;
        if (owner == None || X11_XGetSelectionOwner(display, owner) == None ||
            !X11_XMatchVisualInfo(display, screen, 32, TrueColor, &info) ||
            info.red_mask != 0xff0000 || info.green_mask != 0xff00 || info.blue_mask != 0xff) {
            return SDL_SetError("X11 transparency requires a compositing manager and ARGB visual");
        }
        visual = info.visual;
        depth = info.depth;
        SDL_SetBooleanProperty(SDL_GetWindowProperties(window), "netdot2d.vulkan.alpha", true);
    }

    xattr.override_redirect]=]
[=[    if (SDL_GetHintBoolean(SDL_HINT_VIDEO_X11_NET_WM_BYPASS_COMPOSITOR, true)) {]=]
[=[    if (alpha_window) {
        compositor = 2; // Keep the compositor active for the ARGB visual.
    }
    if (SDL_GetHintBoolean(SDL_HINT_VIDEO_X11_NET_WM_BYPASS_COMPOSITOR, true)) {]=])
endfunction()
