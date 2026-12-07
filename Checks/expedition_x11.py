"""Drive Signal Trail using X11 and verify an actual process restart."""
from ctypes import CDLL, c_int, c_ulong, c_void_p, byref
from pathlib import Path
from subprocess import Popen, check_output, TimeoutExpired
from time import monotonic, sleep
import os
import sys


class Trail:
    def __init__(self, title, save_root, log, command):
        self.title,self.root,self.log,self.command=title,Path(save_root),Path(log),command
        self.root.mkdir(parents=True)
        self.env=dict(os.environ,XDG_DATA_HOME=str(self.root))
        self.trace=[]

    def wait(self, probe):
        until=monotonic()+8
        while monotonic()<until:
            assert self.p.poll() is None,self.log.read_text()
            if value:=probe():return value
            sleep(.025)
        raise AssertionError(self.log.read_text())

    def data(self):
        return [s for s in self.log.read_text().splitlines() if s.startswith("TRAIL ")]

    def line(self, message, count=1):
        self.wait(lambda:self.data().count(message)>=count)

    def window(self):
        r=check_output(["xwininfo","-root","-tree"],text=True)
        for line in r.splitlines():
            if self.title not in line or "320x200" not in line:continue
            ident=line.split()[0]
            details=check_output(["xwininfo","-id",ident],text=True)
            if "Map State: IsViewable" in details:return int(ident,16)
        return None

    def move(self,x,y):
        self.t.XTestFakeMotionEvent(self.d,0,self.x0+x,self.y0+y,0)
        self.x.XFlush(self.d)

    def click(self,x,y,button=1):
        self.move(x,y)
        self.t.XTestFakeButtonEvent(self.d,button,1,0)
        self.t.XTestFakeButtonEvent(self.d,button,0,0)
        self.x.XFlush(self.d)

    def key(self,k,down):
        keycode=self.x.XKeysymToKeycode(self.d,c_ulong(ord(k)))
        assert keycode
        self.t.XTestFakeKeyEvent(self.d,keycode,down,0)
        self.x.XFlush(self.d)

    def tap(self,k):
        self.key(k,True);sleep(.08);self.key(k,False)

    def actions(self,restart):
        self.line(f"TRAIL title continue={restart}")
        if not restart:
            self.click(160,129)
            sleep(.2)
            assert len(self.data())==1,self.data()
            self.click(160,94)
            self.line("TRAIL world restored=False pos=48,64 signal=False speed=80")
            self.key('d',True)
            self.line("TRAIL beacon recovered")
            self.key('d',False)
            self.tap('p')
            self.line("TRAIL paused")
            self.key('d',True);sleep(.25);self.key('d',False)
            self.click(160,82,4)
            self.line("TRAIL settings speed=90")
            self.click(160,116)
            self.line("TRAIL resumed frozen=True")
            self.tap('p')
            self.line("TRAIL paused",2)
        else:
            self.click(160,129)
            self.line("TRAIL world restored=True pos=112,64 signal=True speed=90")
            self.tap('p')
            self.line("TRAIL paused")
        self.click(160,151)
        self.line("TRAIL saved pos=112,64 signal=True speed=90")
        self.line("TRAIL title continue=True",2 if restart else 1)
        self.click(160,169)
        assert self.p.wait(timeout=6)==0

    def run(self,restart):
        with self.log.open('w') as output:
            self.p=Popen(self.command,env=self.env,stdout=output,stderr=output)
            try:
                self.line(f"TRAIL title continue={restart}")
                wid=c_ulong(self.wait(self.window))
                self.x=CDLL("libX11.so.6");self.t=CDLL("libXtst.so.6")
                self.x.XOpenDisplay.restype=c_void_p
                self.x.XDefaultRootWindow.argtypes=[c_void_p]
                self.x.XDefaultRootWindow.restype=c_ulong
                self.x.XCloseDisplay.argtypes=[c_void_p]
                self.d=c_void_p(self.x.XOpenDisplay(None))
                assert self.d.value
                try:
                    xx,yy,child=c_int(),c_int(),c_ulong()
                    assert self.x.XTranslateCoordinates(self.d,wid,c_ulong(self.x.XDefaultRootWindow(self.d)),0,0,byref(xx),byref(yy),byref(child))
                    self.x0,self.y0=xx.value,yy.value
                    self.x.XSetInputFocus(self.d,wid,1,c_ulong(0));self.x.XFlush(self.d)
                    self.actions(restart)
                finally:self.x.XCloseDisplay(self.d)
            finally:
                if self.p.poll() is None:
                    self.p.terminate()
                    try:self.p.wait(3)
                    except TimeoutExpired:self.p.kill();self.p.wait()
        self.trace.extend(self.data())
        matches=list(self.root.rglob('signal-trail/checkpoint.txt'))
        assert len(matches)==1,matches
        assert matches[0].read_bytes()==b'1|112|64|1|90\n'
        return matches[0].relative_to(self.root)

    def test(self):
        first=self.run(False)
        assert self.run(True)==first
        print('\n'.join(self.trace))
        print("SAVE "+first.as_posix())

if __name__=="__main__":
    Trail(*sys.argv[1:4],sys.argv[4:]).test()
