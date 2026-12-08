"""Exercise an offset/scaled SubViewportContainer using real X11 input."""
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
display = c.c_void_p(x.XOpenDisplay(None))
assert display.value
log = Path(sys.argv[1])
with log.open("w") as out:
    proc = sp.Popen(sys.argv[2:], stdout=out, stderr=out)
    try:
        def wait(predicate):
            until = time.monotonic() + 12
            while time.monotonic() < until:
                assert proc.poll() is None, log.read_text()
                if result := predicate():
                    return result
                time.sleep(.025)
            raise AssertionError(log.read_text())

        def count(line):
            return log.read_text().splitlines().count(f"SUBINPUT {line}")

        def find_window():
            listing = sp.check_output(["xwininfo", "-root", "-tree"], text=True)
            for line in listing.splitlines():
                if '"NetDot SubViewport Input"' in line:
                    wid = re.search(r"0x[0-9a-f]+", line).group()
                    info = sp.check_output(["xwininfo", "-id", wid], text=True)
                    if "IsViewable" in info:
                        xy = [int(re.search(rf"Absolute upper-left {axis}:\s+(-?\d+)", info).group(1)) for axis in ("X","Y")]
                        return int(wid, 16), xy

        wait(lambda: count("ready"))
        wid, (origin_x, origin_y) = wait(find_window)
        x.XSetInputFocus(display, c.c_ulong(wid), 1, c.c_ulong(0))
        x.XFlush(display)
        time.sleep(.15)

        def move(px, py):
            assert t.XTestFakeMotionEvent(display, 0, origin_x+px, origin_y+py, 0)
            x.XFlush(display)

        def button(index, down):
            assert t.XTestFakeButtonEvent(display, index, down, 0)
            x.XFlush(display)

        def click(index=1):
            button(index, 1)
            time.sleep(.06)
            button(index, 0)

        def key(symbol):
            code = x.XKeysymToKeycode(display, c.c_ulong(symbol))
            assert code
            for down in (1, 0):
                assert t.XTestFakeKeyEvent(display, code, down, 0)
                x.XFlush(display)
                time.sleep(.06)

        # Host position (150,55) maps to viewport (20,12), then button-local (8,7).
        move(150,55)
        wait(lambda: count("hover entered"))
        click()
        wait(lambda: count("inner pressed") == 1 and count("inner local=8,7") == 1)
        click(5)
        wait(lambda: count("inner wheel"))
        button(1, 1)
        wait(lambda: count("inner local=8,7") == 2)
        move(280,165)
        wait(lambda: count("hover exited"))
        button(1, 0)
        time.sleep(.18)
        assert count("inner pressed") == 1, log.read_text()
        key(0xFF0D)
        wait(lambda: count("inner pressed") == 2)
        key(0xFF09)
        key(ord("a"))
        wait(lambda: count("text=a"))
        move(40,150)
        time.sleep(.08)
        click()
        move(34,28)
        time.sleep(.08)
        click()
        wait(lambda: count("host pressed") == 1)
        key(0xFF0D)
        wait(lambda: count("host pressed") == 2)
        assert count("inner pressed") == 2 and not count("INERT"), log.read_text()
        msg = Event()
        msg.client.type = 33
        msg.client.display = display
        msg.client.window = wid
        msg.client.message_type = x.XInternAtom(display, b"WM_PROTOCOLS", 0)
        msg.client.format = 32
        msg.client.data[0] = x.XInternAtom(display, b"WM_DELETE_WINDOW", 0)
        x.XSendEvent(display, c.c_ulong(wid), 0, c.c_long(0), c.byref(msg))
        x.XFlush(display)
        assert proc.wait(timeout=6) == 0 and count("close"), log.read_text()
        print("PASS scaled local coordinates, hover, wheel, outside release, keyboard focus, text and disabled viewport input")
    finally:
        if proc.poll() is None:
            proc.kill()
            proc.wait()
        x.XCloseDisplay(display)
