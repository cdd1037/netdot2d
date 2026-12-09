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
        var first=transform*new Vector2(rect[0],rect[1]);
        var second=transform*new Vector2(rect[0]+rect[2],rect[1]);
        var third=transform*new Vector2(rect[0],rect[1]+rect[3]);
        var fourth=transform*new Vector2(rect[0]+rect[2],rect[1]+rect[3]);
        float left=MathF.Min(MathF.Min(first.X,second.X),MathF.Min(third.X,fourth.X));
        float right=MathF.Max(MathF.Max(first.X,second.X),MathF.Max(third.X,fourth.X));
        float top=MathF.Min(MathF.Min(first.Y,second.Y),MathF.Min(third.Y,fourth.Y));
        float bottom=MathF.Max(MathF.Max(first.Y,second.Y),MathF.Max(third.Y,fourth.Y));
        if(!float.IsFinite(left)||!float.IsFinite(right)||!float.IsFinite(top)||!float.IsFinite(bottom))return false;

        // Keep edge-touching sprites; CPU affine and GPU raster rounding need not coincide.
        const float guard=1;
        if(!(right<clip.X-guard||left>clip.Right+guard||bottom<clip.Y-guard||top>clip.Bottom+guard))return false;
        // Shader vertices may leave the quad and SubViewport observation is a side effect of sampling.
        return texture is not ViewportTexture&&item.ResolveMaterial() is not ShaderMaterial;
    }
}
