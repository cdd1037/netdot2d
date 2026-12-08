"""Exercise live X11 resize and click conversion in one JIT process."""
from ctypes import CDLL, c_int, c_ulong, c_void_p, byref
from pathlib import Path
from subprocess import Popen, check_output, TimeoutExpired
import sys
from time import monotonic, sleep


def wait(probe, timeout=5):
    until=monotonic()+timeout
    while monotonic()<until:
        value=probe()
        if value:
            return value
        sleep(.03)
    raise AssertionError("window/input condition timed out")


def test(log, command):
    path=Path(log)
    with path.open("w") as out:
        p=Popen(command, stdout=out, stderr=out)
        try:
            def window():
                assert p.poll() is None,path.read_text()
                entries=check_output(["xwininfo","-root","-tree"],text=True).splitlines()
                return next((int(line.split()[0],16) for line in entries if "NetDot2D SDL3 GPU" in line),None)
            wid=c_ulong(wait(window))
            wait(lambda:"STRETCH ready" in path.read_text())
            x=CDLL("libX11.so.6")
            t=CDLL("libXtst.so.6")
            x.XOpenDisplay.restype=c_void_p
            x.XDefaultRootWindow.argtypes=[c_void_p]
            x.XDefaultRootWindow.restype=c_ulong
            x.XCloseDisplay.argtypes=[c_void_p]
            d=c_void_p(x.XOpenDisplay(None))
            assert d.value
            try:
                def move(px,py):
                    xx,yy,child=c_int(),c_int(),c_ulong()
                    assert x.XTranslateCoordinates(d,wid,c_ulong(x.XDefaultRootWindow(d)),0,0,byref(xx),byref(yy),byref(child))
                    t.XTestFakeMotionEvent(d,0,xx.value+px,yy.value+py,0)
                    x.XFlush(d)
                move(268,44)
                wait(lambda:"STRETCH enter" in path.read_text())
                x.XResizeWindow(d,wid,704,400)
                x.XSync(d,0)
                wait(lambda:"Width: 704" in check_output(["xwininfo","-id",str(wid.value)],text=True))
                wait(lambda:"STRETCH exit" in path.read_text()) # No mouse motion was injected after resizing.
                def click(px,py):
                    move(px,py)
                    t.XTestFakeButtonEvent(d,1,1,0)
                    t.XTestFakeButtonEvent(d,1,0,0)
                    x.XFlush(d)
                click(16,88) # Inside the left black bar.
                click(268,44) # Unscaled coordinates; no longer on the button.
                sleep(.2)
                assert "STRETCH click" not in path.read_text(),path.read_text()
                click(568,88) # 268*2 + 32 letterbox, 44*2.
                wait(lambda:"STRETCH click" in path.read_text())
                assert path.read_text().count("STRETCH click")==1
                print("PASS live 704x400 resize, stationary hover exit and letterboxed clicks")
            finally:
                x.XCloseDisplay(d)
        finally:
            if p.poll() is None:
                p.terminate()
                try:p.wait(3)
                except TimeoutExpired:p.kill();p.wait()


if __name__=="__main__":
    test(sys.argv[1],sys.argv[2:])
