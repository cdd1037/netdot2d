// DirectComposition's Windows SDK interfaces require C++. Keep the rest of SDL's
// D3D12 backend in C, and load the Windows compositor only for transparent windows.
#include <windows.h>
#include <dxgi.h>
#include <dcomp.h>
#include <SDL3/SDL_stdinc.h>

struct NetDot2DComposition {
    HMODULE module;
    IDCompositionDevice *device;
    IDCompositionTarget *target;
    IDCompositionVisual *visual;
};

extern "C" void NetDot2D_DestroyComposition(NetDot2DComposition *composition)
{
    if (!composition) {
        return;
    }
    if (composition->target) {
        composition->target->SetRoot(nullptr);
    }
    if (composition->visual) {
        composition->visual->SetContent(nullptr);
    }
    if (composition->device) {
        composition->device->Commit();
    }
    if (composition->visual) {
        composition->visual->Release();
    }
    if (composition->target) {
        composition->target->Release();
    }
    if (composition->device) {
        composition->device->Release();
    }
    if (composition->module) {
        FreeLibrary(composition->module);
    }
    SDL_free(composition);
}

extern "C" HRESULT NetDot2D_CreateComposition(HWND window, IUnknown *swapchain, NetDot2DComposition **out)
{
    // Avoid a dependency on a GUID library or a MinGW-specific __uuidof implementation.
    static const IID deviceId = {0xc37ea93a, 0xe7aa, 0x450d, {0xb1, 0x6f, 0x97, 0x46, 0xcb, 0x04, 0x07, 0xf3}};
    using CreateDevice = HRESULT (WINAPI *)(IDXGIDevice *, REFIID, void **);

    *out = nullptr;
    auto *composition = static_cast<NetDot2DComposition *>(SDL_calloc(1, sizeof(NetDot2DComposition)));
    if (!composition) {
        return E_OUTOFMEMORY;
    }

    composition->module = LoadLibraryExW(L"dcomp.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    HRESULT result;
    if (!composition->module) {
        result = HRESULT_FROM_WIN32(GetLastError());
    } else {
        auto create = reinterpret_cast<CreateDevice>(reinterpret_cast<void *>(GetProcAddress(composition->module, "DCompositionCreateDevice")));
        result = create ? create(nullptr, deviceId, reinterpret_cast<void **>(&composition->device))
                        : HRESULT_FROM_WIN32(ERROR_PROC_NOT_FOUND);
    }
    if (SUCCEEDED(result)) {
        result = composition->device->CreateTargetForHwnd(window, TRUE, &composition->target);
    }
    if (SUCCEEDED(result)) {
        result = composition->device->CreateVisual(&composition->visual);
    }
    if (SUCCEEDED(result)) {
        result = composition->visual->SetContent(swapchain);
    }
    if (SUCCEEDED(result)) {
        result = composition->target->SetRoot(composition->visual);
    }
    if (SUCCEEDED(result)) {
        result = composition->device->Commit();
    }
    if (FAILED(result)) {
        NetDot2D_DestroyComposition(composition);
    } else {
        *out = composition;
    }
    return result;
}
