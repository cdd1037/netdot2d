using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private int _canvasFormat;
    private readonly bool _forceOffscreenCanvas = Environment.GetEnvironmentVariable("NETDOT2D_FORCE_OFFSCREEN_CANVAS") == "1";
    private sealed class OffscreenCanvasRequired : Exception;
    private bool ReadsCanvas(Node node) => InCurrentSurface(node) && node is CanvasItem item && item.IsVisibleInTree() &&
        (item is BackBufferCopy { CopyMode: not BackBufferCopy.CopyModeEnum.Disabled } ||
         item.ResolveMaterial() is ShaderMaterial { Shader.ScreenSampler: >= 0 });
    private bool HasScreenReader(CanvasItem[] order)
    {
        foreach (var item in order) if (ReadsCanvas(item)) return true;
        return false;
    }
    private void RequireOffscreen()
    {
        if (_canvasFormat != 0) throw new OffscreenCanvasRequired();
    }

    private void CopyBackBuffer(BackBufferCopy copy, Transform2D surface)
    {
        if (copy.CopyMode == BackBufferCopy.CopyModeEnum.Disabled) return;
        RequireOffscreen();
        FlushCanvasQuads();
        if (copy.CopyMode == BackBufferCopy.CopyModeEnum.Viewport)
        {
            if (Gpu.s2_copy_screen(_gpu, 0, 0, 0, 0, 1) == 0) throw Gpu.Fail("copy viewport");
            return;
        }
        var rectangle = copy.Rect;
        if (!rectangle.HasArea()) return;
        var canvas = surface * copy.GetGlobalTransformWithCanvas();
        var (min, max) = canvas.Bounds(rectangle.Position, rectangle.End);
        if (!float.IsFinite(min.X) || !float.IsFinite(max.X) || !float.IsFinite(min.Y) || !float.IsFinite(max.Y)) return;
        int x = (int)Math.Clamp(MathF.Floor(min.X), _surface.X, _surface.X + _surface.Width);
        int y = (int)Math.Clamp(MathF.Floor(min.Y), _surface.Y, _surface.Y + _surface.Height);
        int w = (int)Math.Clamp(MathF.Ceiling(max.X), _surface.X, _surface.X + _surface.Width) - x;
        int h = (int)Math.Clamp(MathF.Ceiling(max.Y), _surface.Y, _surface.Y + _surface.Height) - y;
        if (w > 0 && h > 0 && Gpu.s2_copy_screen(_gpu, x, y, w, h, 0) == 0) throw Gpu.Fail("copy viewport region");
    }

    private bool _drawingSurface;
    private void Paint(byte* capture)
    {
#if NETDOT2D_TEXT
        _text?.Prepare();
#endif
        var order = _sceneIndex.DrawOrder(_activeViewport?.Node ?? InputViewport);
        bool root = _gpu == _rootGpu;
        bool retain = root && (_rootReadbackRequested || _tree?.HasPostDrawWaiters == true || RenderingServer.HasPostDrawListeners);
        if (root) _rootReadbackReady = false;
        bool direct = capture == null && root && !retain && !_forceOffscreenCanvas &&
            _tree?.Root.TransparentBg != true && !HasScreenReader(order);
        if (Gpu.s2_begin_v2(_gpu, direct ? 1 : 0) == 0) throw Gpu.Fail("begin");
        _canvasFormat = Gpu.s2_canvas_format(_gpu);
        _drawingSurface = true;
        try
        {
            try { PaintCanvas(order); }
            catch (OffscreenCanvasRequired) when (_canvasFormat != 0)
            {
                // A draw callback may introduce a screen reader after preflight.
                // Reuse the already acquired swapchain image for the final blit.
                _quadCount = 0;
                if (Gpu.s2_resume_offscreen(_gpu) == 0) throw Gpu.Fail("restart canvas offscreen");
                _canvasFormat = 0;
                PaintCanvas(order);
            }
            FlushCanvasQuads();
            PaintIntegerLetterbox();
            var drawsToTarget = _canvasFormat == 0;
            if (Gpu.s2_end(_gpu, capture) == 0) throw Gpu.Fail("end");
            if (root)
            {
                _rootReadbackReady = drawsToTarget;
                if (drawsToTarget) _rootReadbackRequested = false;
            }
        }
        catch
        {
            _quadCount = 0;
            Gpu.s2_abort_frame(_gpu);
            throw;
        }
        finally
        {
            _canvasFormat = 0;
            _drawingSurface = false;
            _parallaxFrames.Clear();
            if (_gpu == _rootGpu && (_surface != _rootSurface || _windowPixels != _rootPixels))
                UseSurface(_rootGpu, _rootSurface, _rootPixels, null, null);
        }
    }

    private void PaintCanvas(CanvasItem[] order)
    {
        _parallaxFrames.Clear();
        UiRect? activeClip = null;
        SetClip(null, ref activeClip);
        float* rect = stackalloc float[4];
        float* paint = stackalloc float[PaintLength];
        float* affine = stackalloc float[6];
        var surface = _surface.Transform;
        for (int i = 0; i < order.Length; i++)
        {
            if (order[i] is Control { ClipChildren: not CanvasItem.ClipChildrenMode.Disabled } owner
                && TryPaintClipGroup(order, owner, ref i, rect, paint, affine, ref activeClip)) continue;
            PaintCanvasItem(order[i], surface, rect, paint, affine, ref activeClip);
        }
    }

    private void PaintCanvasItem(Node n, Transform2D surface, float* rect, float* paint, float* affine, ref UiRect? activeClip)
    {
        if (!InCurrentSurface(n) || n is not CanvasItem item) return;
        item.FlushCanvasTransformNotification();
        if (!item.IsVisibleInTree()) return;
        if (n is Control control)
        {
            var clipping = control.AncestorClip(_clipGroupOwner);
            if (control.ClipsBuiltInDrawing) clipping = clipping?.Intersect(control.CanvasBounds(control.Size)) ?? control.CanvasBounds(control.Size);
            if (control.ClipChildren != CanvasItem.ClipChildrenMode.Only && SetClip(clipping, ref activeClip))
            {
                var controlTransform = surface * control.GetGlobalTransformWithCanvas();
                PaintControl(control, controlTransform, rect, paint, affine);
                PaintDrawList(control, controlTransform, rect, paint, affine, clipping, ref activeClip);
            }
            return;
        }
        if (n is BackBufferCopy copy) { CopyBackBuffer(copy, surface); return; }
        var clip = item.AncestorClip(_clipGroupOwner);
        if (!SetClip(clip, ref activeClip)) return;
        if (n is not Node2D canvas) return;
        if (_sceneIndex.Parallax(canvas) is { } layer)
        {
            PaintParallaxItem(canvas, layer, surface, rect, paint, affine, clip, ref activeClip);
            return;
        }
        PaintNode2D(canvas, surface * canvas.GetGlobalTransformWithCanvas(), rect, paint, affine, clip, ref activeClip);
    }

    private void PaintNode2D(Node2D item, Transform2D transform, float* rect, float* paint, float* affine,
        UiRect? clip, ref UiRect? activeClip, Transform2D? logicalTransform = null)
    {
        PaintDrawList(item, transform, rect, paint, affine, clip, ref activeClip, logicalTransform);
        Texture2D drawTexture;
        Rect2? sourceRegion = null;
        if (item is TileMapLayer { Enabled: true, Visible: true } map && _tiles.TryGetValue(map, out var mesh))
        {
            // SetClip has already snapped this rect to pixels in the current target,
            // including the origin shift of a rounded clip group.
            var bounds = activeClip ?? CanvasClipPixels(null);
            var visible = TileWindow.FromClip(mesh.Atlas.Size, transform, bounds);
            if (visible.IsEmpty) return;
            var original = mesh.Original ?? (mesh.Atlas.HasVisibleAuthoredTiles(visible, transform, bounds)
                ? _assets.AcquireOriginalTiles(mesh) : TileMesh.Empty);
            UpdateTiles(map, mesh, original, visible);
            PaintTiles(map, mesh, original, visible, transform, bounds, paint);
            return;
        }
        if (item is Sprite2D { Visible: true, Texture: { } a } s)
        {
            sourceRegion = s.GetFrameRegion();
            var size = sourceRegion?.Size ?? a.GetSize();
            rect[0] = s.Offset.X - (s.Centered ? size.X / 2 : 0); rect[1] = s.Offset.Y - (s.Centered ? size.Y / 2 : 0);
            rect[2] = size.X; rect[3] = size.Y; drawTexture = a;
        }
        else if (item is AnimatedSprite2D { Visible: true, CurrentTexture: { } frame } animated)
        {
            rect[0] = animated.Offset.X - (animated.Centered ? frame.GetWidth() / 2f : 0);
            rect[1] = animated.Offset.Y - (animated.Centered ? frame.GetHeight() / 2f : 0);
            rect[2] = frame.GetWidth(); rect[3] = frame.GetHeight(); drawTexture = frame;
            if (animated.FlipH || animated.FlipV)
            {
                transform *= new Transform2D(new(animated.FlipH ? -1 : 1, 0), new(0, animated.FlipV ? -1 : 1),
                    new(animated.FlipH ? 2 * rect[0] + rect[2] : 0, animated.FlipV ? 2 * rect[1] + rect[3] : 0));
            }
        }
        else return;
        if (IsSpriteOutside(item, drawTexture, transform, rect, activeClip)) return;
        WriteAffine(transform, affine);
        nint pipeline = 0;
        SetTint(paint, item.ResolveModulation());
        SubmitTexture(ref pipeline, item, drawTexture, sourceRegion, sourceRegion is not null, rect, paint, affine);
    }
}
