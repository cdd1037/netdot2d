namespace NetDot2D.Runtime;

internal sealed partial class PlayerHost
{
    // GPU resources are shared, but each window or offscreen pass has its own canvas.
    private readonly ref struct SurfaceScope
    {
        private readonly PlayerHost _host;
        private readonly (nint Gpu,CanvasSurface Canvas,WindowPixels Pixels,ChildWindow? Child,OffscreenViewport? Viewport) _previous;

        public SurfaceScope(PlayerHost host,nint gpu,CanvasSurface canvas,WindowPixels pixels,ChildWindow? child,OffscreenViewport? viewport)
        {
            _host=host;
            _previous=(host._gpu,host._surface,host._windowPixels,host._activeChild,host._activeViewport);
            Apply(gpu,canvas,pixels,child,viewport);
        }

        public void Dispose()=>Apply(_previous.Gpu,_previous.Canvas,_previous.Pixels,_previous.Child,_previous.Viewport);

        private void Apply(nint gpu,CanvasSurface canvas,WindowPixels pixels,ChildWindow? child,OffscreenViewport? viewport)
        {
            (_host._gpu,_host._surface,_host._windowPixels,_host._activeChild,_host._activeViewport)=(gpu,canvas,pixels,child,viewport);
#if NETDOT2D_TEXT
            if(_host._text is {} text)text.RasterScale=canvas.TextScale;
#endif
        }
    }
}
