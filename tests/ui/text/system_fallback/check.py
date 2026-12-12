"""Linux desktop probe; needs Fontconfig and installed Unicode fallback faces."""
import ctypes as c
import os
import subprocess
import sys

lib = c.CDLL(sys.argv[1])
ptr, num, string = c.c_void_p, c.c_int, c.c_char_p
rgba = c.c_uint8 * (256 * 80 * 4)
lib.s2_font_open_file.argtypes = [string, num, num, num, c.POINTER(num)]
lib.s2_font_open_file.restype = ptr
lib.s2_font_chain.argtypes = [c.POINTER(ptr), num]
lib.s2_font_chain.restype = ptr
lib.s2_font_with_system_fallback.argtypes = [ptr, string]
lib.s2_font_with_system_fallback.restype = ptr
lib.s2_font_close.argtypes = [ptr]
lib.s2_font_close.restype = None
lib.s2_font_paint.argtypes = [ptr, string, num, num, num, num, num, rgba]
lib.s2_font_paint.restype = num
lib.s2_font_measure_fit.argtypes = [ptr, string, num, num]
lib.s2_font_measure_fit.restype = num

def open_font(path, index=0):
    handle = lib.s2_font_open_file(os.fsencode(path), 28, index, 32 << 20, c.byref(num()))
    assert handle, f"could not open {path}"
    return handle

def paint(font, text):
    utf8 = text.encode()
    pixels = rgba()
    missing = lib.s2_font_paint(font, utf8, len(utf8), 2, 44, 256, 80, pixels)
    advance = lib.s2_font_measure_fit(font, utf8, len(utf8), -1)
    return missing, advance, bytes(pixels)

primary = open_font(sys.argv[2])
auto = lib.s2_font_with_system_fallback(primary, b"en-US")
assert auto
try:
    # Include letters outside the primary font's repertoire, not just UI symbols.
    for text in ("▾", "✓", "ა", "A ▾ ✓ ა", "ά"):
        baseline = paint(primary, text)
        matched = paint(auto, text)
        assert matched[0] == 0 and any(matched[2]), (text, baseline[0], matched[0])
        assert matched == paint(auto, text), "cached drawing and measurement differ"
        if text in ("▾", "✓", "ა"):
            assert baseline[0] > 0 and matched[2] != baseline[2], text
    assert paint(primary, "Office") == paint(auto, "Office"), "primary shaping changed"

    # Verify the explicit chain wins over a platform candidate for the same glyph.
    path, index = subprocess.check_output(
        ["fc-match", "--format", "%{file}\n%{index}\n", ":charset=25be"], text=True
    ).splitlines()
    explicit = open_font(path, int(index))
    chain = lib.s2_font_chain((ptr * 2)(primary, explicit), 2)
    chained_auto = lib.s2_font_with_system_fallback(chain, b"en-US")
    assert chain and chained_auto
    try:
        assert paint(chain, "A ▾")[0] == 0
        assert paint(chain, "A ▾") == paint(chained_auto, "A ▾")
    finally:
        lib.s2_font_close(chained_auto)
        lib.s2_font_close(chain)
        lib.s2_font_close(explicit)
finally:
    lib.s2_font_close(auto)
    lib.s2_font_close(primary)
print("PASS desktop glyph fallback: symbols, Georgian, combining text, cache, and explicit priority")
