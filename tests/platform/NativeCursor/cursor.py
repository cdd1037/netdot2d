"""Read the active hardware cursor, not the game's framebuffer."""
import ctypes as c
import hashlib


class Cursor(c.Structure):
    _fields_ = [
        ("x", c.c_short), ("y", c.c_short), ("width", c.c_ushort),
        ("height", c.c_ushort), ("hot_x", c.c_ushort), ("hot_y", c.c_ushort),
        ("serial", c.c_ulong), ("pixels", c.POINTER(c.c_ulong)),
    ]


x = c.CDLL("libX11.so.6")
x.XOpenDisplay.restype = c.c_void_p
x.XCloseDisplay.argtypes = [c.c_void_p]
x.XFree.argtypes = [c.c_void_p]
fixes = c.CDLL("libXfixes.so.3")
fixes.XFixesGetCursorImage.argtypes = [c.c_void_p]
fixes.XFixesGetCursorImage.restype = c.POINTER(Cursor)
display = x.XOpenDisplay(None)
assert display
try:
    image = fixes.XFixesGetCursorImage(display)
    assert image
    try:
        cursor = image.contents
        size = cursor.width * cursor.height * c.sizeof(c.c_ulong)
        digest = hashlib.sha256(c.string_at(cursor.pixels, size)).hexdigest()
        print(cursor.width, cursor.height, cursor.hot_x, cursor.hot_y, digest)
    finally:
        x.XFree(image)
finally:
    x.XCloseDisplay(display)
