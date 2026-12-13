using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private long _lastFrameTick,_nativeWindowFrame;
    private long NativeWindowFrame()=>_nativeWindowFrame;
    private bool _explicitEventPump,_liveFrameActive,_nativeQuit;
    private ExceptionDispatchInfo? _liveFrameError;

    public void Run()
    {
        _explicitEventPump=BridgeContract.SupportsLiveWindowPump();
        var context=_explicitEventPump?GCHandle.Alloc(this):default;
        try
        {
            _lastFrameTick=System.Diagnostics.Stopwatch.GetTimestamp();
            while(!_tree!.QuitRequested&&!_nativeQuit)
            {
                if(_explicitEventPump)
                {
                    if(Gpu.s2_pump_live(&OnLiveResize,GCHandle.ToIntPtr(context))==0)
                        throw Gpu.Fail("pump live events");
                    _liveFrameError?.Throw();
                }
                RunFrame();
            }
        }
        finally { if(context.IsAllocated)context.Free(); }
    }

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static void OnLiveResize(nint context)
    {
        var host=(PlayerHost)GCHandle.FromIntPtr(context).Target!;
        // A frame can itself make SDL window calls. Never run a frame recursively,
        // and never let a managed exception escape through the native event pump.
        if(host._liveFrameActive||host._liveFrameError is not null)return;
        host._liveFrameActive=true;
        try { host.RunFrame(); }
        catch(Exception error) { host._liveFrameError=ExceptionDispatchInfo.Capture(error); }
        finally { host._liveFrameActive=false; }
    }

    private void RunFrame()
    {
        if(_tree!.QuitRequested||_nativeQuit)return;
        _nativeWindowFrame++;
#if NETDOT2D_AUDIO
        _audio?.PumpSignals();
#endif
        InChild(_keyboardChild,RefreshTextInput);
        if(!DrainWindowEvents())return;
        FlushApplicationFocus();
        _frames.Drain();
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        double elapsed=(now-_lastFrameTick)/(double)System.Diagnostics.Stopwatch.Frequency;
        _lastFrameTick=now;
        TickScene(elapsed);
        if(_tree.Root.GuiIsDragging()&&!DragSourceIsAvailable())FinishGuiDrag();
        SyncInputLayout();
        InChild(_pointerChild,()=>
        {
            RefreshHover();
            TickTooltip(elapsed);
        });
        DrainReleasedWindows();
        // Complete the scene's hide/free sequence before returning focus. A
        // native modal may be hidden in an input callback and freed this frame.
        RestoreChildOwnerFocus();
        UpdateCursorShape();
        PaintOffscreenViewports();
        Paint(null);
        PaintChildren();
        FinishRenderFrame();
    }

    private bool DrainWindowEvents()
    {
        float* xy=stackalloc float[4];
        int* code=stackalloc int[4];
        while(true)
        {
            // In SDL's modal drag callback only drain already queued events.
            // Calling SDL_PollEvent there would try to pump OS messages again.
            var e=(WindowEvent)(_explicitEventPump
                ?Gpu.s2_poll_queued(_rootGpu,xy,code,out var utf8,out var windowId)
                :Gpu.s2_poll_v9(_rootGpu,xy,code,out utf8,out windowId));
            if((int)e<0)throw Gpu.Fail("drain window events");
            if(e==WindowEvent.None)return true;
            if(e==WindowEvent.Quit){_nativeQuit=true;return false;}
            ChildWindow? child=null;
            if(windowId!=0&&windowId!=_rootWindowId&&!_childIds.TryGetValue(windowId,out child))continue;
            if(child is null)DispatchWindowEvent(e,null,xy,code,utf8);
            else InChild(child,()=>DispatchWindowEvent(e,child,xy,code,utf8));
            DrainReleasedWindows();
            if(_tree!.QuitRequested)return false;
        }
    }

    private void FinishRenderFrame()
    {
        _assets.CollectUnusedTextures();
        _tree?.EmitPostDraw();
        Godot.RenderingServer.EmitFramePostDraw();
    }
}
