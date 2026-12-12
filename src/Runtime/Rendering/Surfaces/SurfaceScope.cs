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
            host.UseSurface(gpu,canvas,pixels,child,viewport);
        }

        public void Dispose()
        {
            var (gpu,canvas,pixels,child,viewport)=_previous;
            if(viewport is null)
            {
                // Scene callbacks inside a child pass can resize the owner (or vice versa).
                // Resume the current surface, not the size at scope entry.
                (canvas,pixels)=child is null?(_host._rootSurface,_host._rootPixels):(child.Surface,child.Pixels);
            }
            _host.UseSurface(gpu,canvas,pixels,child,viewport);
        }
    }

    private void UseSurface(nint gpu,CanvasSurface canvas,WindowPixels pixels,ChildWindow? child,OffscreenViewport? viewport)
    {
        (_gpu,_surface,_windowPixels,_activeChild,_activeViewport)=(gpu,canvas,pixels,child,viewport);
#if NETDOT2D_TEXT
        if(_text is {} text)text.RasterScale=canvas.TextScale;
#endif
    }
}
