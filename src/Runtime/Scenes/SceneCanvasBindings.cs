using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed partial class SceneBinder
{
    private void BindCanvasItem(CanvasItem item, NodeRecord record)
    {
        item.YSortEnabled = record.YSort;
        item.ZIndex = record.Z;
        item.TextureFilter = (CanvasItem.TextureFilterEnum)record.TextureFilter;
        item.ShowBehindParent = record.BehindParent;
        item.ZAsRelative = record.ZRelative;
        item.TextureRepeat = (CanvasItem.TextureRepeatEnum)record.TextureRepeat;
        if (record.Material is { } material) item.Material = _assets.Material(material);
    }

    private void BindNode2D(Node2D n, NodeRecord r)
    {
        n.Position = new(r.X, r.Y);
        n.Visible = r.Node2DVisible;
        if (r.Transform is { } transform)
        {
            n.Rotation = transform.Rotation;
            n.Scale = new(transform.ScaleX, transform.ScaleY);
            n.Skew = transform.Skew;
        }
        if (r.Shape is { } shape)
        {
            if (shape.Points.Length % 2 != 0 || shape.Points.Length > 8192 || shape.Color.Length != 4 ||
                Array.Exists(shape.Color, v => !float.IsFinite(v))) throw new InvalidDataException("invalid 2D shape");
            var points = new Vector2[shape.Points.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new(shape.Points[2 * i], shape.Points[2 * i + 1]);
            var tint = new Color(shape.Color[0], shape.Color[1], shape.Color[2], shape.Color[3]);
            switch (n)
            {
                case Line2D line:
                    line.Closed = shape.Closed; line.Points = points; line.Width = shape.Width;
                    line.DefaultColor = tint; line.Antialiased = shape.Antialiased; break;
                case Polygon2D polygon:
                    polygon.Polygon = points; polygon.Offset = new(shape.OffsetX, shape.OffsetY); polygon.Color = tint; break;
                default: throw new InvalidDataException("shape attached to an unsupported node");
            }
        }
        if (n is Path2D curvePath && r.Path?.Curve is { } curve) curvePath.Curve = _assets.BuildCurve2D(curve);
        if (n is PathFollow2D follow && r.Path is { } pathSettings)
        {
            follow.Loop = pathSettings.Loop; follow.CubicInterp = pathSettings.Cubic; follow.Rotates = pathSettings.Rotates;
            follow.HOffset = pathSettings.HOffset; follow.VOffset = pathSettings.VOffset; follow.Progress = pathSettings.Progress;
            follow.AuthoredProgressRatio = pathSettings.ProgressRatio;
        }
        if (n is Parallax2D layer && r.Parallax is { } parallax)
        {
            layer.ScrollScale = new(parallax.ScaleX, parallax.ScaleY);
            layer.ScrollOffset = new(parallax.OffsetX, parallax.OffsetY);
            layer.RepeatSize = new(parallax.RepeatX, parallax.RepeatY);
            layer.RepeatTimes = parallax.RepeatTimes;
        }
        if (n is BackBufferCopy copy && r.BackBuffer is { } buffer)
        {
            if (buffer.Mode is < 0 or > 2 || !float.IsFinite(buffer.X) || !float.IsFinite(buffer.Y) ||
                !float.IsFinite(buffer.Width) || !float.IsFinite(buffer.Height))
                throw new InvalidDataException("invalid BackBufferCopy");
            copy.CopyMode = (BackBufferCopy.CopyModeEnum)buffer.Mode;
            copy.Rect = new(buffer.X, buffer.Y, buffer.Width, buffer.Height);
        }
        if (n is Camera2D camera && r.Camera is { } v)
        {
            camera.Enabled = v.Enabled; camera.Zoom = new(v.ZoomX, v.ZoomY);
            camera.Offset = new(v.OffsetX, v.OffsetY); camera.AnchorMode = (Camera2D.AnchorModeEnum)v.Anchor;
            camera.IgnoreRotation = v.IgnoreRotation;
            camera.LimitEnabled = v.LimitEnabled; camera.LimitSmoothed = v.LimitSmoothed;
            camera.LimitLeft = v.LimitLeft; camera.LimitTop = v.LimitTop; camera.LimitRight = v.LimitRight; camera.LimitBottom = v.LimitBottom;
            camera.PositionSmoothingSpeed = v.PositionSmoothingSpeed; camera.PositionSmoothingEnabled = v.PositionSmoothingEnabled;
            camera.ProcessCallback = (Camera2D.Camera2DProcessCallback)v.ProcessCallback;
            camera.RotationSmoothingSpeed = v.RotationSmoothingSpeed; camera.RotationSmoothingEnabled = v.RotationSmoothingEnabled;
            camera.DragHorizontalEnabled = v.DragHorizontalEnabled; camera.DragVerticalEnabled = v.DragVerticalEnabled;
            camera.DragHorizontalOffset = v.DragHorizontalOffset; camera.DragVerticalOffset = v.DragVerticalOffset;
            camera.DragLeftMargin = v.DragLeftMargin; camera.DragTopMargin = v.DragTopMargin;
            camera.DragRightMargin = v.DragRightMargin; camera.DragBottomMargin = v.DragBottomMargin;
        }
        if (n is TileMapLayer map && r.Tiles is { } tiles)
        {
            map.Enabled = tiles.Enabled; map.Visible = tiles.Visible;
            var atlas = _assets.TileMap(tiles);
            map.Bind(atlas.Size, atlas.Cells, atlas.CellKinds);
            _registerTiles(map, atlas);
        }
        if (n is AnimatedSprite2D animated && r.Animation is { } animation)
            _assets.BindAnimation(animated, animation);
        if (n is Sprite2D s)
        {
            s.Texture = _assets.Load(r.Texture); s.Centered = r.Centered; s.Hframes = r.Hframes; s.Vframes = r.Vframes; s.Frame = r.Frame; s.Offset = new(r.SpriteOffsetX, r.SpriteOffsetY);
        }
    }
}
