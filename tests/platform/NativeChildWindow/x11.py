"""Drive two native children and the main window on an isolated X11 display."""
import ctypes as c
import re
import subprocess as sp
import sys
import time
from pathlib import Path

class Message(c.Structure):
    _fields_ = [("type", c.c_int), ("serial", c.c_ulong), ("send_event", c.c_int),
                ("display", c.c_void_p), ("window", c.c_ulong), ("message_type", c.c_ulong),
                ("format", c.c_int), ("data", c.c_long * 5)]

class Event(c.Union):
    _fields_ = [("client", Message), ("padding", c.c_long * 24)]

x = c.CDLL("libX11.so.6")
t = c.CDLL("libXtst.so.6")
x.XOpenDisplay.restype = c.c_void_p
x.XInternAtom.restype = c.c_ulong
x.XGetImage.restype = c.c_void_p
x.XGetPixel.restype = c.c_ulong
display = c.c_void_p(x.XOpenDisplay(None))
assert display.value
protocol = x.XInternAtom(display, b"WM_PROTOCOLS", 0)
close_atom = x.XInternAtom(display, b"WM_DELETE_WINDOW", 0)
log = Path(sys.argv[1])
with log.open("w") as out:
    process = sp.Popen(sys.argv[2:], stdout=out, stderr=out)
    try:
        def wait(predicate):
            deadline = time.monotonic() + 10
            while time.monotonic() < deadline:
                assert process.poll() is None, log.read_text()
                if result := predicate():
                    return result
                time.sleep(.04)
            raise AssertionError(log.read_text())

        def trace(line):
            return f"MULTI {line}" in log.read_text()

        def matching_window(title, viewable=True):
            listing = sp.check_output(["xwininfo", "-root", "-tree"], text=True)
            for line in listing.splitlines():
                if f'"NetDot Native {title}"' not in line:
                    continue
                wid = re.search(r"0x[0-9a-f]+", line).group(0)
                info = sp.check_output(["xwininfo", "-id", wid], text=True)
                if not viewable or "IsViewable" in info:
                    return int(wid, 16)
            return None

        def click(wid, px=25, py=20):
            info = sp.check_output(["xwininfo", "-id", str(wid)], text=True)
            px += int(re.search(r"Absolute upper-left X:\s+(-?\d+)", info).group(1))
            py += int(re.search(r"Absolute upper-left Y:\s+(-?\d+)", info).group(1))
            x.XSetInputFocus(display, c.c_ulong(wid), 1, c.c_ulong(0))
            t.XTestFakeMotionEvent(display, 0, px, py, 0)
            x.XFlush(display)
            time.sleep(.16)
            for down in (1, 0):
                t.XTestFakeButtonEvent(display, 1, down, 0)
                x.XFlush(display)
                time.sleep(.06)

        def pixel(wid, px, py):
            raw = x.XGetImage(display, c.c_ulong(wid), px, py, 1, 1, c.c_ulong(-1), 2)
            if not raw:
                return -1
            image = c.c_void_p(raw)
            result = x.XGetPixel(image, 0, 0) & 0xFFFFFF
            x.XDestroyImage(image)
            return result

        def key(symbol):
            code = x.XKeysymToKeycode(display, c.c_ulong(symbol))
            assert code
            for down in (1, 0):
                assert t.XTestFakeKeyEvent(display, code, down, 0)
                x.XFlush(display)
                time.sleep(.06)

        def close(wid):
            event = Event()
            event.client.type = 33
            event.client.display = display
            event.client.window = wid
            event.client.message_type = protocol
            event.client.format = 32
            event.client.data[0] = close_atom
            assert x.XSendEvent(display, c.c_ulong(wid), 0, c.c_long(0), c.byref(event))
            x.XFlush(display)

        wait(lambda: trace("ready native=True distinct=True viewport=True"))
        parent, tool, other = [wait(lambda title=title: matching_window(title)) for title in ("Parent", "Tool", "Other")]
        nested=wait(lambda: matching_window("Nested"))
        owner = sp.check_output(["xprop", "-id", str(nested), "WM_TRANSIENT_FOR"], text=True)
        assert f"{tool:#x}" in owner,owner
        click(nested)
        wait(lambda: trace("nested click"))
        wait(lambda: pixel(tool, 140, 90) == 0xFF0000 and pixel(other, 120, 80) == 0x00FF00)
        assert pixel(parent, 140, 90) not in (0xFF0000, 0x00FF00)
        click(tool)
        wait(lambda: trace("tool click"))
        key(0xFF0D)  # Enter on the tool's focused button.
        wait(lambda: log.read_text().count("MULTI tool click") == 2)
        x.XResizeWindow(display, c.c_ulong(tool), 220, 140)
        x.XFlush(display)
        wait(lambda: "Width: 220" in sp.check_output(["xwininfo", "-id", str(tool)], text=True))
        click(tool, 205, 20)  # Beyond its old client width.
        wait(lambda: log.read_text().count("MULTI tool click") == 3)
        click(tool,30,80)
        wait(lambda: trace("popup show=True"))
        key(0xFF1B)
        wait(lambda: trace("popup show=False"))
        key(0xFFC5)  # F8: keep the native client at 220x140 but use a logical 180x120 canvas.
        wait(lambda: trace("scaled view=180x120"))
        wait(lambda: pixel(tool, 204, 10) == 0x0000FF)
        click(tool,204,10)
        wait(lambda: trace("right-anchored click"))
        click(other)
        wait(lambda: trace("other click"))
        assert not trace("main click"), log.read_text()
        close(tool)
        wait(lambda: trace("tool close") and not matching_window("Tool") and not matching_window("Nested"))
        close(other)
        wait(lambda: trace("other close") and not matching_window("Other", viewable=False))
        click(parent)
        wait(lambda: trace("main click") and matching_window("Nested"))
        close(parent)
        assert process.wait(timeout=8) == 0, log.read_text()
        assert trace("main close"), log.read_text()
        print("PASS native sibling colors, nested ownership, scoped popup and input, scaled layout and hit-test, resize, hide/resume and parent close")
    finally:
        if process.poll() is None:
            process.kill()
            process.wait()
        x.XCloseDisplay(display)
