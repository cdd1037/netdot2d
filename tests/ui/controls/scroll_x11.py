"""Send actual X11 wheel, focus, button and vertical scrollbar drag events."""
from ctypes import CDLL, c_int, c_ulong, c_void_p, byref
from pathlib import Path
from subprocess import Popen, check_output, TimeoutExpired
from time import monotonic, sleep
import re
import sys


def run(title, dest, command):
    log = Path(dest)
    with log.open("w") as out:
        process = Popen(command, stdout=out, stderr=out)
        def await_value(fn):
            until=monotonic()+6
            while monotonic()<until:
                assert process.poll() is None,log.read_text()
                if value:=fn():return value
                sleep(.025)
            raise AssertionError(log.read_text())
        def lines():return [x for x in log.read_text().splitlines() if x.startswith("SCROLL ")]
        def window():
            for row in check_output(["xwininfo","-root","-tree"],text=True).splitlines():
                if title not in row or "320x200" not in row:continue
                wid=row.split()[0]
                if "Map State: IsViewable" in check_output(["xwininfo","-id",wid],text=True):return int(wid,16)
        try:
            initial=await_value(lambda:next((x for x in lines() if x.startswith("SCROLL at 0,0")),None))
            _,_,_,pages=initial.split()
            page_x,page_y=map(int,pages[5:].split(","))
            assert min(page_x,page_y)>50
            # The bars occupy the difference between the scroll rect and its range page.
            bar_x=32+page_x+(180-page_x)//2
            wid=c_ulong(await_value(window)); x=CDLL("libX11.so.6"); t=CDLL("libXtst.so.6")
            x.XOpenDisplay.restype=c_void_p
            x.XDefaultRootWindow.argtypes=[c_void_p];x.XDefaultRootWindow.restype=c_ulong
            x.XCloseDisplay.argtypes=[c_void_p]
            d=c_void_p(x.XOpenDisplay(None));assert d.value
            try:
                xx,yy,child=c_int(),c_int(),c_ulong()
                assert x.XTranslateCoordinates(d,wid,c_ulong(x.XDefaultRootWindow(d)),0,0,byref(xx),byref(yy),byref(child))
                x.XSetInputFocus(d,wid,1,c_ulong(0));x.XFlush(d)
                def move(a,b):t.XTestFakeMotionEvent(d,0,xx.value+a,yy.value+b,0);x.XFlush(d)
                def button(code,down):t.XTestFakeButtonEvent(d,code,down,0);x.XFlush(d)
                def click(a,b,code=1):move(a,b);button(code,1);button(code,0)
                def key(code,down):
                    t.XTestFakeKeyEvent(d,x.XKeysymToKeycode(d,c_ulong(code)),down,0);x.XFlush(d)
                def tap(code):key(code,1);sleep(.08);key(code,0)
                click(118,45,5)
                vertical=await_value(lambda:lines()[-1] if len(lines())>1 else None)
                assert vertical.startswith(f"SCROLL at 0,{page_y//8} "),vertical
                key(0xffe1,1);click(118,45,5);key(0xffe1,0)
                horizontal=await_value(lambda:lines()[-1] if len(lines())>2 else None)
                assert horizontal.startswith(f"SCROLL at {page_x//8},{page_y//8} "),horizontal
                click(234,53);sleep(.2)
                assert not any("BAD" in r for r in lines()),lines()
                tap(ord("p"))
                focus=await_value(lambda:next((r for r in lines() if r.startswith("SCROLL focus=True")),None))
                focused=await_value(lambda:lines()[-1] if lines()[-1].startswith("SCROLL at") and lines()[-1]!=horizontal else None)
                bounds=re.fullmatch(r"SCROLL focus=True y=([.0-9]+) bottom=([.0-9]+)",focus)
                assert bounds and 24<=float(bounds[1])<=float(bounds[2])<=24+page_y,focus
                tap(0xff0d)
                await_value(lambda:"SCROLL activated last" in lines())
                tap(ord("w"))
                await_value(lambda:lines().count(initial)==2)
                # Start inside the thumb and drag far enough to reach its bottom limit.
                move(bar_x,30);button(1,1);sleep(.1);move(bar_x,160);sleep(.1);button(1,0)
                await_value(lambda:lines()[-1].startswith(f"SCROLL at 0,{260-page_y} "))
                for line in (initial,vertical,horizontal,focus,focused,"SCROLL activated last",initial,lines()[-1]):
                    print(line)
            finally:x.XCloseDisplay(d)
        finally:
            if process.poll() is None:
                process.terminate()
                try:process.wait(3)
                except TimeoutExpired:process.kill();process.wait()


if __name__=="__main__":
    run(sys.argv[1],sys.argv[2],sys.argv[3:])
