using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private void DrawMaskedQuad(CanvasItem item, Texture2D texture, Vector2[] fan, float* rect, Color color, float* affine)
    {
        var material = item.ResolveMaterial();
        if (material is ShaderMaterial) throw new NotSupportedException("external shader on a radial TextureProgressBar");
        var paint = stackalloc float[PaintLength];
        SetTint(paint, color);
        paint[4] = fan.Length; paint[5] = paint[6] = paint[7] = 0;
        new Span<float>(paint + 8, 24).Clear();
        for (int i = 0; i < fan.Length; i++) { paint[8 + 2 * i] = fan[i].X; paint[9 + 2 * i] = fan[i].Y; }
        // Keep the untrimmed destination for local UVs even if an AtlasTexture
        // margin causes SubmitTexture to clip and relocate the actual quad.
        new ReadOnlySpan<float>(rect, 4).CopyTo(new Span<float>(paint + 24, 4));
        paint[PaintFlags] = VectorUniforms;
        nint program = 0;
        SubmitTexture(ref program, item, texture, null, false, rect, paint, affine, builtin: "radial");
    }

    private void DrawAffine(nint program, CanvasItem item, nint texture, float* rect, float* paint, float* affine) =>
        DrawShaderQuad(program, item, texture, rect, paint, affine, null, null, false);

    private void DrawShaderQuad(nint program, CanvasItem item, nint primary, float* rect, float* paint, float* affine, float* uv, float* clip, bool linear, bool tile = false, int textureWidth = 0, int textureHeight = 0, CanvasItem.TextureRepeatEnum repeatOverride = default)
    {
        int flags = (int)paint[PaintFlags];
        var repeat = tile ? CanvasItem.TextureRepeatEnum.Enabled : repeatOverride != default ? repeatOverride : item.ResolveTextureRepeat();
        if (flags == 0 && QueueCanvasQuad(program, primary, rect, paint, affine, uv, clip, linear, repeat, textureWidth, textureHeight)) return;
        FlushCanvasQuads(); // Custom programs and screen snapshots form an ordering barrier.
        if ((flags & (ExtraSamplers | CanvasBuiltins)) != 0)
        {
            var material = (ShaderMaterial)item.ResolveMaterial()!;
            var textures = material.SamplerTextures;
            var filters = material.Shader!.SamplerLinear;
            var handles = stackalloc nint[4];
            uint bits = 0; // Low bits: linear filtering. Bits 8–11: mip filtering for this sampler.
            for (int i = 0; i < textures.Length; i++)
            {
                if (i == material.Shader.ScreenSampler)
                {
                    RequireOffscreen();
                    int mipFilter = material.Shader.ScreenMipmaps ? (filters[i] ? 2 : 1) : 0;
                    handles[i] = Gpu.s2_screen_texture(_gpu, mipFilter);
                    if (mipFilter != 0) bits |= 1u << (8 + i);
                    if (handles[i] == 0) throw Gpu.Fail("copy canvas for screen shader");
                }
                else if (textures[i] is ViewportTexture)
                    throw new NotSupportedException("ViewportTexture is not supported as an extra shader sampler");
                else handles[i] = textures[i] is { } texture ? _assets.Get(texture) : _white;
                if (filters[i]) bits |= 1u << i;
            }
            if ((flags & CanvasBuiltins) != 0 || repeat is CanvasItem.TextureRepeatEnum.Enabled or CanvasItem.TextureRepeatEnum.Mirror)
            {
                if (Gpu.s2_draw_canvas_v2(_gpu, program, primary, rect, paint, affine, uv, clip, linear ? 1 : 0,
                    (flags & VectorUniforms) != 0 ? 1 : 0, handles, textures.Length, bits, (int)repeat) == 0)
                    throw Gpu.Fail("draw external canvas shader");
            }
            else Gpu.s2_draw_samplers(_gpu, program, primary, rect, paint, affine, uv, clip, linear ? 1 : 0,
                (flags & VectorUniforms) != 0 ? 1 : 0, handles, textures.Length, bits);
        }
        else if (repeat is CanvasItem.TextureRepeatEnum.Enabled or CanvasItem.TextureRepeatEnum.Mirror)
        {
            if (Gpu.s2_draw_canvas_v2(_gpu, program, primary, rect, paint, affine, uv, clip, linear ? 1 : 0,
                (flags & VectorUniforms) != 0 ? 1 : 0, null, 0, 0, (int)repeat) == 0)
                throw Gpu.Fail("draw repeating canvas texture");
        }
        else if ((flags & VectorUniforms) != 0) Gpu.s2_draw_vectors(_gpu, program, primary, rect, paint, affine, uv, clip, linear ? 1 : 0);
        else Gpu.s2_draw_region(_gpu, program, primary, rect, paint, affine, uv, clip, linear ? 1 : 0);
    }
    private void SubmitTexture(ref nint program, CanvasItem item, Texture2D texture, Rect2? source, bool filterClip, float* rect, float* paint, float* affine,
        bool tile = false, CanvasItem.TextureRepeatEnum repeatOverride = default, string? builtin = null)
    {
        bool linear = item.UsesLinearTextureFilter();
        if (texture is ViewportTexture viewport)
        {
            if (_activeViewport is not null)
                throw new NotSupportedException("Sampling a ViewportTexture from inside a SubViewport is not supported");
            if (viewport.Source is not { } view) return;
            view.TextureObserved = true;
            if (CurrentViewportTarget(view) is not { } target) return;
            var tint = new Color(paint[0], paint[1], paint[2], paint[3]);
            nint viewportProgram;
            if (target.Premultiplied)
            {
                if (item.ResolveMaterial() is not null)
                    throw new NotSupportedException("A transparent ViewportTexture requires the default canvas material");
                viewportProgram = _assets.Pipeline("default", 5, _canvasFormat);
                paint[PaintFlags] = 0;
                SetTint(paint, new(tint.R * tint.A, tint.G * tint.A, tint.B * tint.A, tint.A));
            }
            else
            {
                if (program == 0) program = TexturePipeline(item, paint, builtin);
                viewportProgram = program;
            }
            if (source is null && !linear) DrawAffine(viewportProgram, item, target.Texture, rect, paint, affine);
            else
            {
                var viewportRegion = source ?? new Rect2(0, 0, viewport.GetWidth(), viewport.GetHeight());
                var coords = stackalloc float[]{viewportRegion.Position.X/viewport.GetWidth(),viewportRegion.Position.Y/viewport.GetHeight(),
                    viewportRegion.Size.X/viewport.GetWidth(),viewportRegion.Size.Y/viewport.GetHeight()};
                var bounds = stackalloc float[] { 1, 1, -1, -1 };
                DrawShaderQuad(viewportProgram, item, target.Texture, rect, paint, affine, coords, bounds, linear);
            }
            SetTint(paint, tint);
            return;
        }
        if (texture is not AtlasTexture && source is null && !linear)
        {
            if (program == 0) program = TexturePipeline(item, paint, builtin);
            DrawShaderQuad(program, item, _assets.Get(texture), rect, paint, affine, null, null, false, tile,
                texture.GetWidth(), texture.GetHeight(), repeatOverride); return;
        }
        if (texture is AtlasTexture)
        {
            float x = rect[0], y = rect[1], signX = rect[2] < 0 ? -1 : 1, signY = rect[3] < 0 ? -1 : 1;
            var output = new Rect2(x, y, MathF.Abs(rect[2]), MathF.Abs(rect[3]));
            if (!TextureRegions.Resolve(texture, output, source, filterClip, out var sheet, out var mapped, out source, out filterClip)) return;
            rect[0] = x + (mapped.Position.X - x) * signX; rect[1] = y + (mapped.Position.Y - y) * signY;
            rect[2] = mapped.Size.X * signX; rect[3] = mapped.Size.Y * signY;
            texture = sheet;
        }
        var w = texture.GetWidth(); var h = texture.GetHeight();
        var region = source ?? new Rect2(0, 0, w, h);
        var uv = stackalloc float[] { region.Position.X / w, region.Position.Y / h, region.Size.X / w, region.Size.Y / h };
        var clip = stackalloc float[] { 1, 1, -1, -1 };
        if (filterClip)
        {
            float x = MathF.Min(.5f, region.Size.X / 2), y = MathF.Min(.5f, region.Size.Y / 2);
            clip[0] = (region.Position.X + x) / w; clip[1] = (region.Position.Y + y) / h;
            clip[2] = (region.End.X - x) / w; clip[3] = (region.End.Y - y) / h;
        }
        if (program == 0) program = TexturePipeline(item, paint, builtin);
        var handle = _assets.Get(texture);
        DrawShaderQuad(program, item, handle, rect, paint, affine, uv, clip, linear, tile, w, h, repeatOverride);
    }

    private nint TexturePipeline(CanvasItem item, float* paint, string? builtin) =>
        builtin is null ? CanvasPipeline(item, paint) : _assets.Pipeline(builtin, Blend(item.ResolveMaterial()), _canvasFormat);
}
