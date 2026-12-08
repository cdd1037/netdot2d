"""Drive the focused test window on an isolated X11 display (xdpyinfo/XTest)."""
from ctypes import CDLL,c_void_p,c_int,c_ulong,byref
import os,re,subprocess,sys,time,pathlib

def test(window, log, command):
    path=pathlib.Path(log)
    with path.open("w",encoding="utf8") as out:
        pr=subprocess.Popen(command,stdout=out,stderr=subprocess.STDOUT)
        try:
            until=time.monotonic()+10
            while time.monotonic()<until:
                assert pr.poll() is None,path.read_text()
                r=subprocess.check_output(["xwininfo","-root","-tree"],text=True)
                ids=[line.split()[0] for line in r.splitlines() if window in line and re.search(r"0x[0-9a-f]+",line)]
                if ids and "INPUT actions=True" in path.read_text():break
                time.sleep(.1)
            else:raise AssertionError("test window did not enter ready")
            x=CDLL("libX11.so.6");t=CDLL("libXtst.so.6")
            x.XOpenDisplay.restype=c_void_p
            x.XDefaultRootWindow.argtypes=[c_void_p];x.XDefaultRootWindow.restype=c_ulong
            d=c_void_p(x.XOpenDisplay(None));assert d.value
            x.XCloseDisplay.argtypes=[c_void_p]
            wid=c_ulong(int(ids[0],16));root=c_ulong(x.XDefaultRootWindow(d))
            xx,yy,child=c_int(),c_int(),c_ulong()
            assert x.XTranslateCoordinates(d,wid,root,0,0,byref(xx),byref(yy),byref(child))
            x.XSetInputFocus(d,wid,1,c_ulong(0))
            def key(sym,down):
                c=x.XKeysymToKeycode(d,c_ulong(sym));assert c
                t.XTestFakeKeyEvent(d,c,down,0);x.XFlush(d)
            def wait_for(message,count):
                deadline=time.monotonic()+3
                while time.monotonic()<deadline:
                    if path.read_text().count(message)>=count:return
                    time.sleep(.02)
                raise AssertionError((message,count,path.read_text()))
            for count,sym in enumerate((ord("d"),0xff53),1):
                key(sym,1);wait_for("INPUT fixed moving",count)
                key(sym,0);wait_for("INPUT frame right up",count)
                wait_for("INPUT fixed right up moved=True",count)
            t.XTestFakeMotionEvent(d,0,xx.value+220,yy.value+150,0);x.XFlush(d);time.sleep(.06)
            for down in (1,0):
                t.XTestFakeButtonEvent(d,1,down,0);x.XFlush(d);time.sleep(.12)
            x.XCloseDisplay(d)
        finally:
            if pr.poll() is None:
                pr.terminate()
                try:pr.wait(3)
                except subprocess.TimeoutExpired:pr.kill();pr.wait()
    lines=[l for l in path.read_text().splitlines() if l.startswith("INPUT ")]
    expected={
        "INPUT actions=True":1,"INPUT frame right down":2,"INPUT frame right up":2,
        "INPUT fixed right down step_ok=True":2,"INPUT fixed right up moved=True":2,
        "INPUT frame fire down":1,"INPUT frame fire up":1,"INPUT fixed moving":2,
    }
    assert len(lines)==sum(expected.values()) and all(lines.count(k)==v for k,v in expected.items()),lines
    print(f"PASS {window}: physical key, logical key, mouse and 60 Hz movement",flush=True)
if __name__=="__main__":test(sys.argv[1],sys.argv[2],sys.argv[3:])
