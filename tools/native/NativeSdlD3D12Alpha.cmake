# Add DirectComposition to the pinned, embedded desktop Windows SDL only.
function(netdot2d_sdl_d3d12_alpha source staged)
  netdot2d_sdl_alpha_stage("${source}" "${staged}" src/gpu/d3d12/SDL_gpu_d3d12.c
[=[#include "../SDL_sysgpu.h"]=]
[=[#include "../SDL_sysgpu.h"

#if defined(SDL_PLATFORM_WIN32) && !defined(SDL_PLATFORM_XBOXONE) && !defined(SDL_PLATFORM_XBOXSERIES)
#define NETDOT2D_D3D12_COMPOSITION
typedef struct NetDot2DComposition NetDot2DComposition;
extern HRESULT NetDot2D_CreateComposition(HWND window, IUnknown *swapchain, NetDot2DComposition **out);
extern void NetDot2D_DestroyComposition(NetDot2DComposition *composition);
#endif]=]
[=[    IDXGISwapChain3 *swapchain;
#endif
    SDL_GPUPresentMode present_mode;]=]
[=[    IDXGISwapChain3 *swapchain;
#ifdef NETDOT2D_D3D12_COMPOSITION
    NetDot2DComposition *composition;
#endif
#endif
    SDL_GPUPresentMode present_mode;]=]
[=[    if (windowData == NULL) {
        SET_STRING_ERROR_AND_RETURN("Must claim window before querying swapchain composition support!", false);
    }

    // Check the color space support]=]
[=[    if (windowData == NULL) {
        SET_STRING_ERROR_AND_RETURN("Must claim window before querying swapchain composition support!", false);
    }
#ifdef NETDOT2D_D3D12_COMPOSITION
    if (window->flags & SDL_WINDOW_TRANSPARENT) {
        return swapchainComposition == SDL_GPU_SWAPCHAINCOMPOSITION_SDR;
    }
#endif

    // Check the color space support]=]
[=[    (void)driverData;
    (void)window;

    switch (presentMode)]=]
[=[    (void)driverData;
    (void)window;
#ifdef NETDOT2D_D3D12_COMPOSITION
    if (window->flags & SDL_WINDOW_TRANSPARENT) {
        return presentMode == SDL_GPU_PRESENTMODE_VSYNC;
    }
#endif

    switch (presentMode)]=]
[=[static bool D3D12_INTERNAL_ResizeSwapchain(
    D3D12Renderer *renderer,
    D3D12WindowData *windowData)
{
    // Wait so we don't release in-flight views
    D3D12_Wait((SDL_GPURenderer *)renderer);

    // Release views and clean up
    for (Uint32 i = 0; i < windowData->swapchainTextureCount; i += 1) {
        D3D12_INTERNAL_ReleaseStagingDescriptorHandle(
            &windowData->textureContainers[i].activeTexture->srvHandle);
        D3D12_INTERNAL_ReleaseStagingDescriptorHandle(
            &windowData->textureContainers[i].activeTexture->subresources[0].rtvHandles[0]);

        SDL_free(windowData->textureContainers[i].activeTexture->subresources[0].rtvHandles);
        SDL_free(windowData->textureContainers[i].activeTexture->subresources);
        SDL_free(windowData->textureContainers[i].activeTexture);
        SDL_free(windowData->textureContainers[i].textures);
    }

    // Resize the swapchain
    HRESULT res = IDXGISwapChain_ResizeBuffers(
        windowData->swapchain,
        0, // Keep buffer count the same
        0, // use client window width
        0, // use client window height
        DXGI_FORMAT_UNKNOWN, // Keep the old format
        renderer->supportsTearing ? DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING : 0);
    CHECK_D3D12_ERROR_AND_RETURN("Could not resize swapchain buffers", false);

    // Create texture object for the swapchain
    for (Uint32 i = 0; i < windowData->swapchainTextureCount; i += 1) {
        if (!D3D12_INTERNAL_InitializeSwapchainTexture(
                renderer,
                windowData->swapchain,
                windowData->swapchainComposition,
                i,
                &windowData->textureContainers[i])) {
            return false;
        }
    }

    DXGI_SWAP_CHAIN_DESC1 swapchainDesc;
    IDXGISwapChain3_GetDesc1(windowData->swapchain, &swapchainDesc);
    CHECK_D3D12_ERROR_AND_RETURN("Failed to retrieve swapchain descriptor!", false);

    windowData->width = swapchainDesc.Width;
    windowData->height = swapchainDesc.Height;
    windowData->needsSwapchainRecreate = false;
    return true;
}

static void D3D12_INTERNAL_DestroySwapchain(
    D3D12Renderer *renderer,
    D3D12WindowData *windowData)
{
    // Release views and clean up
    for (Uint32 i = 0; i < windowData->swapchainTextureCount; i += 1) {
        D3D12_INTERNAL_ReleaseStagingDescriptorHandle(
            &windowData->textureContainers[i].activeTexture->srvHandle);
        D3D12_INTERNAL_ReleaseStagingDescriptorHandle(
            &windowData->textureContainers[i].activeTexture->subresources[0].rtvHandles[0]);

        SDL_free(windowData->textureContainers[i].activeTexture->subresources[0].rtvHandles);
        SDL_free(windowData->textureContainers[i].activeTexture->subresources);
        SDL_free(windowData->textureContainers[i].activeTexture);
        SDL_free(windowData->textureContainers[i].textures);
    }

    IDXGISwapChain_Release(windowData->swapchain);
    windowData->swapchain = NULL;
}]=]
[=[static void D3D12_INTERNAL_ClearSwapchainTextures(D3D12WindowData *windowData)
{
    for (Uint32 i = 0; i < windowData->swapchainTextureCount; i += 1) {
        D3D12TextureContainer *container = &windowData->textureContainers[i];
        D3D12Texture *texture = container->activeTexture;
        if (texture) {
            D3D12_INTERNAL_ReleaseStagingDescriptorHandle(&texture->srvHandle);
            D3D12_INTERNAL_ReleaseStagingDescriptorHandle(&texture->subresources[0].rtvHandles[0]);
            SDL_free(texture->subresources[0].rtvHandles);
            SDL_free(texture->subresources);
            SDL_free(texture);
            SDL_free(container->textures);
            SDL_zero(*container);
        }
    }
}

static bool D3D12_INTERNAL_ResizeSwapchain(
    D3D12Renderer *renderer,
    D3D12WindowData *windowData)
{
    UINT flags = renderer->supportsTearing ? DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING : 0;
    int w = 0, h = 0; // HWND swapchains infer the size; composition swapchains cannot.
#ifdef NETDOT2D_D3D12_COMPOSITION
    if (windowData->composition) {
        flags = 0;
        if (!SDL_GetWindowSizeInPixels(windowData->window, &w, &h)) {
            return false;
        }
        if (w < 1 || h < 1) {
            return true; // No drawable while minimized; retry on the next acquire.
        }
        if ((Uint32)w == windowData->width && (Uint32)h == windowData->height &&
            windowData->textureContainers[0].activeTexture) {
            windowData->needsSwapchainRecreate = false;
            return true;
        }
    }
#endif

    // Wait so we don't release in-flight views.
    if (!D3D12_Wait((SDL_GPURenderer *)renderer)) {
        return false;
    }
    D3D12_INTERNAL_ClearSwapchainTextures(windowData);

    HRESULT res = IDXGISwapChain_ResizeBuffers(windowData->swapchain, 0, (UINT)w, (UINT)h, DXGI_FORMAT_UNKNOWN, flags);
    CHECK_D3D12_ERROR_AND_RETURN("Could not resize swapchain buffers", false);

    for (Uint32 i = 0; i < windowData->swapchainTextureCount; i += 1) {
        if (!D3D12_INTERNAL_InitializeSwapchainTexture(renderer, windowData->swapchain,
                windowData->swapchainComposition, i, &windowData->textureContainers[i])) {
            D3D12_INTERNAL_ClearSwapchainTextures(windowData);
            return false;
        }
    }

    DXGI_SWAP_CHAIN_DESC1 swapchainDesc;
    res = IDXGISwapChain3_GetDesc1(windowData->swapchain, &swapchainDesc);
    CHECK_D3D12_ERROR_AND_RETURN("Failed to retrieve swapchain descriptor!", false);

    windowData->width = swapchainDesc.Width;
    windowData->height = swapchainDesc.Height;
    windowData->needsSwapchainRecreate = false;
    return true;
}

static void D3D12_INTERNAL_DestroySwapchain(
    D3D12Renderer *renderer,
    D3D12WindowData *windowData)
{
    (void)renderer;
#ifdef NETDOT2D_D3D12_COMPOSITION
    NetDot2D_DestroyComposition(windowData->composition);
    windowData->composition = NULL;
#endif
    D3D12_INTERNAL_ClearSwapchainTextures(windowData);
    if (windowData->swapchain) {
        IDXGISwapChain_Release(windowData->swapchain);
        windowData->swapchain = NULL;
    }
}]=]
[=[    // Create the swapchain!
    res = IDXGIFactory4_CreateSwapChainForHwnd(]=]
[=[    // Only explicitly transparent native windows use compositor presentation.
    bool composition = false;
#ifdef NETDOT2D_D3D12_COMPOSITION
    composition = (windowData->window->flags & SDL_WINDOW_TRANSPARENT) != 0;
    if (composition) {
        int w, h;
        if (swapchainComposition != SDL_GPU_SWAPCHAINCOMPOSITION_SDR || presentMode != SDL_GPU_PRESENTMODE_VSYNC) {
            return SDL_SetError("DirectComposition transparency requires SDR and VSYNC");
        }
        if (!SDL_GetWindowSizeInPixels(windowData->window, &w, &h)) {
            return false;
        }
        swapchainDesc.Width = (UINT)SDL_max(w, 1);
        swapchainDesc.Height = (UINT)SDL_max(h, 1);
        swapchainDesc.Scaling = DXGI_SCALING_STRETCH;
        swapchainDesc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL;
        swapchainDesc.AlphaMode = DXGI_ALPHA_MODE_PREMULTIPLIED;
        swapchainDesc.Flags = 0;
        res = IDXGIFactory4_CreateSwapChainForComposition(
            renderer->factory, (IUnknown *)renderer->commandQueue, &swapchainDesc, NULL, &swapchain);
    } else
#endif
    {
        res = IDXGIFactory4_CreateSwapChainForHwnd(]=]
[=[        &fullscreenDesc,
        NULL,
        &swapchain);
    CHECK_D3D12_ERROR_AND_RETURN("Could not create swapchain", false);]=]
[=[            &fullscreenDesc,
            NULL,
            &swapchain);
    }
    CHECK_D3D12_ERROR_AND_RETURN("Could not create swapchain", false);]=]
[=[    /*
     * The swapchain's parent is a separate factory from the factory that
     * we used to create the swapchain, and only that parent can be used to
     * set the window association. Trying to set an association on our factory
     * will silently fail and doesn't even verify arguments or return errors.
     * See https://gamedev.net/forums/topic/634235-dxgidisabling-altenter/4999955/
     */
    res = IDXGISwapChain3_GetParent(
        swapchain3,
        D3D_GUID(D3D_IID_IDXGIFactory1),
        (void **)&pParent);
    if (FAILED(res)) {
        SDL_LogWarn(
            SDL_LOG_CATEGORY_GPU,
            "Could not get swapchain parent! Error Code: " HRESULT_FMT,
            res);
    } else {
        // Disable DXGI window crap
        res = IDXGIFactory1_MakeWindowAssociation(
            pParent,
            dxgiHandle,
            DXGI_MWA_NO_WINDOW_CHANGES);
        if (FAILED(res)) {
            SDL_LogWarn(
                SDL_LOG_CATEGORY_GPU,
                "MakeWindowAssociation failed! Error Code: " HRESULT_FMT,
                res);
        }

        // We're done with the parent now
        IDXGIFactory1_Release(pParent);
    }

    IDXGISwapChain3_GetDesc1(swapchain3, &swapchainDesc);
    CHECK_D3D12_ERROR_AND_RETURN("Failed to retrieve swapchain descriptor!", false);]=]
[=[    if (!composition) {
        /*
         * The swapchain's parent is a separate factory from the factory that
         * we used to create the swapchain, and only that parent can be used to
         * set the window association. Trying to set an association on our factory
         * will silently fail and doesn't even verify arguments or return errors.
         * See https://gamedev.net/forums/topic/634235-dxgidisabling-altenter/4999955/
         */
        res = IDXGISwapChain3_GetParent(
            swapchain3,
            D3D_GUID(D3D_IID_IDXGIFactory1),
            (void **)&pParent);
        if (FAILED(res)) {
            SDL_LogWarn(
                SDL_LOG_CATEGORY_GPU,
                "Could not get swapchain parent! Error Code: " HRESULT_FMT,
                res);
        } else {
            // Disable DXGI window crap
            res = IDXGIFactory1_MakeWindowAssociation(
                pParent,
                dxgiHandle,
                DXGI_MWA_NO_WINDOW_CHANGES);
            if (FAILED(res)) {
                SDL_LogWarn(
                    SDL_LOG_CATEGORY_GPU,
                    "MakeWindowAssociation failed! Error Code: " HRESULT_FMT,
                    res);
            }

            // We're done with the parent now
            IDXGIFactory1_Release(pParent);
        }
    }

    res = IDXGISwapChain3_GetDesc1(swapchain3, &swapchainDesc);
    if (FAILED(res)) {
        IDXGISwapChain3_Release(swapchain3);
        D3D12_INTERNAL_SetError(renderer, "Failed to retrieve swapchain descriptor!", res);
        return false;
    }]=]
[=[            IDXGISwapChain3_Release(swapchain3);
            return false;
        }
    }

    return true;
}
#endif]=]
[=[            D3D12_INTERNAL_DestroySwapchain(renderer, windowData);
            return false;
        }
    }

#ifdef NETDOT2D_D3D12_COMPOSITION
    if (composition) {
        res = NetDot2D_CreateComposition(dxgiHandle, (IUnknown *)swapchain3, &windowData->composition);
        if (FAILED(res)) {
            D3D12_INTERNAL_DestroySwapchain(renderer, windowData);
            D3D12_INTERNAL_SetError(renderer, "Could not attach transparent swapchain to DirectComposition", res);
            return false;
        }
    }
#endif
    return true;
}
#endif]=]
[=[    if (windowData->needsSwapchainRecreate) {
        if (!D3D12_INTERNAL_ResizeSwapchain(renderer, windowData)) {
            return false;
        }
    }]=]
[=[#if !defined(SDL_PLATFORM_XBOXONE) && !defined(SDL_PLATFORM_XBOXSERIES)
    if (!windowData->swapchain) {
        return SDL_SetError("Window swapchain is unavailable");
    }
#endif
#ifdef NETDOT2D_D3D12_COMPOSITION
    if (windowData->composition) {
        int w, h;
        if (window->flags & (SDL_WINDOW_HIDDEN | SDL_WINDOW_MINIMIZED)) {
            return true;
        }
        if (!SDL_GetWindowSizeInPixels(window, &w, &h)) {
            return false;
        }
        if (w < 1 || h < 1) {
            return true;
        }
        if ((Uint32)w != windowData->width || (Uint32)h != windowData->height) {
            windowData->needsSwapchainRecreate = true;
        }
    }
#endif
    if (windowData->needsSwapchainRecreate) {
        if (!D3D12_INTERNAL_ResizeSwapchain(renderer, windowData)) {
            return false;
        }
    }]=])
endfunction()
