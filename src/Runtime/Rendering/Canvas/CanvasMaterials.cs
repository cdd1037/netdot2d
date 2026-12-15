using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    // Four tint values, four scalar uniforms and six vec4 uniforms precede draw flags.
    private const int PaintFlags = 32, PaintLength = PaintFlags + 1;
    private const int VectorUniforms = 1, ExtraSamplers = 2, CanvasBuiltins = 4;

    private nint CanvasPipeline(CanvasItem item, float* paint, bool tiles = false)
    {
        var material = item.ResolveMaterial();
        var shader = material as ShaderMaterial;
        for (int i = 0; i < 4; i++) paint[4 + i] = shader is null ? 0 : shader.Values[i];
        paint[PaintFlags] = 0;
        if (shader?.Shader is { } shaderAsset)
        {
            if (tiles) throw new NotSupportedException("external shaders on instanced TileMapLayer");
            if (!shader.VectorValues.IsEmpty)
            {
                shader.VectorValues.CopyTo(new Span<float>(paint + 8, 24));
                paint[PaintFlags] = VectorUniforms;
            }
            if (!shader.SamplerTextures.IsEmpty) paint[PaintFlags] += ExtraSamplers;
            if (shaderAsset.CanvasBuiltins) paint[PaintFlags] += CanvasBuiltins;
            return _assets.Pipeline(shaderAsset.ProgramId, format: _canvasFormat);
        }
        return _assets.Pipeline(tiles ? "tiles" : "default", Blend(material), _canvasFormat);
    }
    private static int? Blend(Material? material) => (material as CanvasItemMaterial)?.BlendMode switch
    {
        null or CanvasItemMaterial.BlendModeEnum.Mix => null,
        CanvasItemMaterial.BlendModeEnum.Add => 1,
        CanvasItemMaterial.BlendModeEnum.Sub => 3,
        CanvasItemMaterial.BlendModeEnum.Mul => 4,
        CanvasItemMaterial.BlendModeEnum.PremultAlpha => 5,
        _ => throw new NotSupportedException("unsupported canvas blend mode")
    };
    private static void SetTint(float* paint, Color color)
    {
        paint[0] = color.R; paint[1] = color.G; paint[2] = color.B; paint[3] = color.A;
    }
    private static void WriteAffine(Transform2D transform, float* affine)
    {
        affine[0] = transform.X.X; affine[1] = transform.X.Y; affine[2] = transform.Y.X; affine[3] = transform.Y.Y;
        affine[4] = transform.Origin.X; affine[5] = transform.Origin.Y;
    }
}
