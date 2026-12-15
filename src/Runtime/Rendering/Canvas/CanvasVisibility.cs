using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private readonly bool _forceUnculledSprites=Environment.GetEnvironmentVariable("NETDOT2D_FORCE_UNCULLED_SPRITES")=="1";

    private bool IsSpriteOutside(CanvasItem item,Texture2D texture,Transform2D transform,float* rect,UiRect? activeClip)
    {
        if(_forceUnculledSprites)return false;

        // Compare in target pixels with the same (snapped) scissor as GPU submission.
        // The uncropped quad is a conservative bound: resolving an atlas can only shrink it.
        var clip=activeClip??new UiRect(_surface.X,_surface.Y,_surface.Width,_surface.Height);
        var (min, max) = transform.Bounds(new(rect[0], rect[1]), new(rect[0] + rect[2], rect[1] + rect[3]));
        if (!float.IsFinite(min.X) || !float.IsFinite(max.X) || !float.IsFinite(min.Y) || !float.IsFinite(max.Y))
            return false;

        // Keep edge-touching sprites; CPU affine and GPU raster rounding need not coincide.
        const float guard = 1;
        if (!(max.X < clip.X - guard || min.X > clip.Right + guard || max.Y < clip.Y - guard || min.Y > clip.Bottom + guard))
            return false;
        // Shader vertices may leave the quad and SubViewport observation is a side effect of sampling.
        return texture is not ViewportTexture&&item.ResolveMaterial() is not ShaderMaterial;
    }
}
