"""Drive real X11 controls and record semantic behavior, not theme pixels."""
from ctypes import CDLL, c_int, c_ulong, c_void_p, byref
from pathlib import Path
from subprocess import Popen, check_output, TimeoutExpired
import sys
from time import monotonic, sleep


def run(title, log, command):
    path=Path(log)
    def wait_for(probe):
        until=monotonic()+8
        while monotonic()<until:
            assert p.poll() is None,path.read_text()
            if result:=probe():
                return result
            sleep(.03)
        raise AssertionError(path.read_text())
    def wait_line(line):
        return wait_for(lambda:line in path.read_text().splitlines())

    with path.open("w") as out:
        p=Popen(command,stdout=out,stderr=out)
        try:
            def window():
                entries=check_output(["xwininfo","-root","-tree"],text=True).splitlines()
                return next((int(line.split()[0],16) for line in entries if title in line and "320x200" in line),None)
            wid=c_ulong(wait_for(window))
            wait_line("COMMON ready")
            x=CDLL("libX11.so.6");t=CDLL("libXtst.so.6")
            x.XOpenDisplay.restype=c_void_p
            x.XDefaultRootWindow.argtypes=[c_void_p]
            x.XDefaultRootWindow.restype=c_ulong
            x.XCloseDisplay.argtypes=[c_void_p]
            d=c_void_p(x.XOpenDisplay(None))
            assert d.value
            try:
                xx,yy,child=c_int(),c_int(),c_ulong()
                assert x.XTranslateCoordinates(d,wid,c_ulong(x.XDefaultRootWindow(d)),0,0,byref(xx),byref(yy),byref(child))
                x.XSetInputFocus(d,wid,1,c_ulong(0));x.XFlush(d)
                def move(px,py):
                    t.XTestFakeMotionEvent(d,0,xx.value+px,yy.value+py,0);x.XFlush(d);sleep(.08)
                def button(code,down):
                    t.XTestFakeButtonEvent(d,code,down,0);x.XFlush(d);sleep(.08)
                def click(px,py,code=1):
                    move(px,py);button(code,1);button(code,0)
                click(50,100)
                wait_line("COMMON check True")
                click(50,100)
                wait_line("COMMON check False")
                click(176,100)
                wait_line("COMMON box True")
                move(88,136);button(1,1)
                wait_line("COMMON horizontal 50 progress 50")
                move(155,136);button(1,0)
                wait_line("COMMON horizontal 100 progress 100")
                wait_line("COMMON horizontal end True")
                key=x.XKeysymToKeycode(d,c_ulong(0xff51))
                assert key
                t.XTestFakeKeyEvent(d,key,1,0);t.XTestFakeKeyEvent(d,key,0,0);x.XFlush(d)
                wait_line("COMMON horizontal 75 progress 75")
                click(92,136,4)
                wait_for(lambda:path.read_text().count("COMMON horizontal 100 progress 100")==2)
                move(236,156);button(1,1)
                wait_line("COMMON vertical 50")
                move(236,130);button(1,0)
                wait_line("COMMON vertical 100")
                wait_line("COMMON vertical end True")
            finally:
                x.XCloseDisplay(d)
        finally:
            if p.poll() is None:
                p.terminate()
                try:p.wait(3)
                except TimeoutExpired:p.kill();p.wait()
    lines=[line for line in path.read_text().splitlines() if line.startswith("COMMON ")]
    print("\n".join(lines))
    assert len(lines)>=24,lines


if __name__=="__main__":
    run(sys.argv[1],sys.argv[2],sys.argv[3:])
