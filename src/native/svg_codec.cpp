#include "bridge_api.h"
#include <thorvg.h>

#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <memory>
#include <mutex>

namespace {
struct SvgRuntime {
    bool ready = tvg::Initializer::init(0) == tvg::Result::Success;
    std::mutex lock;
    ~SvgRuntime() { if (ready) tvg::Initializer::term(); }
};
}

extern "C" NETDOT2D_API uint8_t *s2_svg_decode(const uint8_t *bytes, int length, float scale,
                                  int *width, int *height, int *channels) {
    if (!bytes || length <= 0 || length > 72 * 1024 * 1024 ||
        !std::isfinite(scale) || scale <= 0) return nullptr;

    static SvgRuntime runtime;
    if (!runtime.ready) return nullptr;
    std::lock_guard guard(runtime.lock);
    using tvg::Result;
    std::unique_ptr<tvg::Picture, decltype(&tvg::Paint::rel)> picture(tvg::Picture::gen(), &tvg::Paint::rel);
    if (!picture || picture->load(reinterpret_cast<const char *>(bytes), length, "svg", nullptr, true)
        != Result::Success) return nullptr;

    float fw = 0, fh = 0;
    if (picture->size(&fw, &fh) != Result::Success || fw <= 0 || fh <= 0) return nullptr;
    const float sw = std::round(fw * scale), sh = std::round(fh * scale);
    if (!std::isfinite(sw) || !std::isfinite(sh) || sw > 4096 || sh > 4096) return nullptr;
    const int w = sw < 1 ? 1 : static_cast<int>(sw), h = sh < 1 ? 1 : static_cast<int>(sh);
    if (picture->size(w, h) != Result::Success) return nullptr;

    std::unique_ptr<uint32_t, decltype(&std::free)> pixels(
        static_cast<uint32_t *>(std::calloc(static_cast<size_t>(w) * h, sizeof(uint32_t))), &std::free);
    if (!pixels) return nullptr;
    // Destroy the canvas before its backing pixels and transfer paint ownership after add().
    auto canvas = std::unique_ptr<tvg::SwCanvas>(tvg::SwCanvas::gen());
    if (!canvas || canvas->target(pixels.get(), w, w, h, tvg::ColorSpace::ABGR8888S) != Result::Success ||
        canvas->add(picture.get()) != Result::Success) return nullptr;
    picture.release();
    if (canvas->draw(true) != Result::Success || canvas->sync() != Result::Success) return nullptr;
    canvas.reset();
    *width = w;
    *height = h;
    *channels = 4;
    return reinterpret_cast<uint8_t *>(pixels.release());
}
