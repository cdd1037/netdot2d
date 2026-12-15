namespace NetDot2D.Pack;

public enum CanvasAspect { Ignore, Keep, KeepWidth, KeepHeight, Expand }

public sealed record CanvasRecord(
    CanvasAspect Aspect,
    bool Integer = false,
    float Factor = 1,
    bool Disabled = false)
{
    internal void Validate()
    {
        if (!float.IsFinite(Factor) || Factor <= 0)
            throw new InvalidDataException("Invalid canvas scale factor.");
    }
}

public sealed record TransformRecord(float Rotation, float ScaleX, float ScaleY, float Skew);

public sealed record CameraRecord(
    bool Enabled,
    float ZoomX,
    float ZoomY,
    float OffsetX,
    float OffsetY,
    int Anchor,
    bool IgnoreRotation,
    bool LimitEnabled = true,
    int LimitLeft = -10_000_000,
    int LimitTop = -10_000_000,
    int LimitRight = 10_000_000,
    int LimitBottom = 10_000_000,
    bool LimitSmoothed = false,
    bool PositionSmoothingEnabled = false,
    float PositionSmoothingSpeed = 5,
    int ProcessCallback = 1,
    bool RotationSmoothingEnabled = false,
    float RotationSmoothingSpeed = 5,
    bool DragHorizontalEnabled = false,
    bool DragVerticalEnabled = false,
    float DragHorizontalOffset = 0,
    float DragVerticalOffset = 0,
    float DragLeftMargin = .2f,
    float DragTopMargin = .2f,
    float DragRightMargin = .2f,
    float DragBottomMargin = .2f);

public sealed record BackBufferRecord(int Mode, float X, float Y, float Width, float Height);

public sealed record ShapeRecord(
    float[] Points,
    float[] Color,
    float Width,
    bool Closed,
    bool Antialiased,
    float OffsetX,
    float OffsetY);

public sealed record TileMapRecord(
    int Width,
    int Height,
    bool Enabled,
    bool Visible,
    TileRecord[] Definitions,
    int[] Cells);

public sealed record TileRecord(
    string Texture,
    int Source,
    int AtlasX,
    int AtlasY,
    int Alternate,
    int U,
    int V,
    bool FlipX,
    bool FlipY,
    TileFrameRecord[]? Frames = null,
    bool Transpose = false);

public sealed record TileFrameRecord(int U, int V, double End);

public sealed record PathRecord(
    Curve2DRecord? Curve = null,
    float Progress = 0,
    float HOffset = 0,
    float VOffset = 0,
    bool Rotates = true,
    bool Cubic = true,
    bool Loop = true,
    float? ProgressRatio = null);

public sealed record Curve2DRecord(string? Id, float BakeInterval, CurvePointRecord[] Points);

public sealed record CurvePointRecord(float X, float Y, float InX, float InY, float OutX, float OutY);

public sealed record ParallaxRecord(
    float ScaleX,
    float ScaleY,
    float OffsetX,
    float OffsetY,
    float RepeatX,
    float RepeatY,
    int RepeatTimes);
