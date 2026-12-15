using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private readonly bool _forceSplitNinePatch = Environment.GetEnvironmentVariable("NETDOT2D_FORCE_SPLIT_NINE_PATCH") == "1";
    private bool PaintNinePatch(CanvasItem item, StyleBoxTexture.NinePatch patch, Color tint, Transform2D transform)
    {
        var material = item.ResolveMaterial();
        bool linear = item.UsesLinearTextureFilter();
        if (_forceSplitNinePatch || !_assets.HasNinePatch || material is ShaderMaterial ||
            patch.Texture is ViewportTexture || item.ResolveTextureRepeat() != CanvasItem.TextureRepeatEnum.Disabled)
            return false;
        float patternX = patch.Source.Size.X - patch.Insets.X - patch.Insets.Z;
        float patternY = patch.Source.Size.Y - patch.Insets.Y - patch.Insets.W;
        if (!linear)
        {
            // Nearest filtering is discontinuous on texel boundaries; the one-quad rasterizer
            // interpolates slightly differently there. Keep the old path when a tie is possible.
            bool aligned = transform.X == new Vector2(1, 0) && transform.Y == new Vector2(0, 1) &&
                IsInteger(patch.Target.Position.X + transform.Origin.X) && IsInteger(patch.Target.Position.Y + transform.Origin.Y);
            if (!SafeNearest(patch.Horizontal, patch.Target.Size.X, patch.Source.Position.X, patternX, patch.Insets.X, patch.Insets.Z, aligned) ||
               !SafeNearest(patch.Vertical, patch.Target.Size.Y, patch.Source.Position.Y, patternY, patch.Insets.Y, patch.Insets.W, aligned))
                return false;
        }
        if ((patch.Horizontal != StyleBoxTexture.AxisStretchMode.Stretch || patch.Vertical != StyleBoxTexture.AxisStretchMode.Stretch) &&
            _assets.ProgramDescriptor("nine_patch").VectorNames?.Contains("patch_modes") != true) return false;
        var program = _assets.Pipeline("nine_patch", Blend(material), _canvasFormat);
        var rect = stackalloc float[] { patch.Target.Position.X, patch.Target.Position.Y, patch.Target.Size.X, patch.Target.Size.Y };
        var paint = stackalloc float[PaintLength];
        new Span<float>(paint, PaintLength).Clear();
        SetTint(paint, tint);
        paint[8] = patch.Source.Position.X; paint[9] = patch.Source.Position.Y;
        paint[10] = patch.Source.Size.X; paint[11] = patch.Source.Size.Y;
        paint[12] = patch.Target.Size.X; paint[13] = patch.Target.Size.Y; paint[14] = patch.DrawCenter ? 1 : 0;
        paint[16] = patch.Insets.X; paint[17] = patch.Insets.Y; paint[18] = patch.Insets.Z; paint[19] = patch.Insets.W;
        var affine = stackalloc float[6];
        WriteAffine(transform, affine);
        paint[20] = (int)patch.Horizontal; paint[21] = (int)patch.Vertical;
        FlushCanvasQuads();
        Gpu.s2_draw_vectors(_gpu, program, _assets.Get(patch.Texture), rect, paint, affine, null, null, linear ? 1 : 0);
        return true;
    }

    private static bool IsInteger(float x) => float.IsFinite(x) && x == MathF.Truncate(x);
    private static bool SafeNearest(StyleBoxTexture.AxisStretchMode mode, float extent, float offset, float pattern,
        float start, float end, bool aligned)
    {
        if (mode == StyleBoxTexture.AxisStretchMode.Stretch) return pattern == 1;
        if (!aligned || !IsInteger(extent) || !IsInteger(offset) || !IsInteger(pattern) || !IsInteger(start) || !IsInteger(end) ||
            extent > 16384 || pattern > 16384) return false;
        int center = (int)(extent - start - end);
        if (center <= 0 || mode == StyleBoxTexture.AxisStretchMode.Tile) return true;
        int cycles = Math.Max(1, (int)MathF.Floor(center / pattern + .5f));
        // At a pixel center, (2*x+1) * cycles * pattern / (2*center) must not be integral.
        int a = cycles * (int)pattern, b = 2 * center;
        while (b != 0) (a, b) = (b, a % b);
        return (2 * center / a) % 2 == 0;
    }
}
