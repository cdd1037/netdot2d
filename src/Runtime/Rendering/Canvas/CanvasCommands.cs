using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private void PaintDrawList(CanvasItem item, Transform2D transform, float* rect, float* paint, float* affine,
        UiRect? itemClip, ref UiRect? activeClip, Transform2D? logicalTransform = null)
    {
        var commands = item.DrawList();
        var solids = GetSolidBatch(item, commands);
        if (commands.Count == 0) return;
        nint program = 0;
        var modulation = item.ResolveModulation();
        var previous = transform;
        WriteAffine(transform, affine);
        int solidOffset = 0, clipIndex = 0;
        bool restoreClip = false;
        var clips = item.DrawClips;
        float* roundedOrigins = stackalloc float[2 * 64];
        for (int i = 0; i < commands.Count; i++)
        {
            if (clips is not null && clipIndex < clips.Count && clips[clipIndex].Start == i)
            {
                var clip = clips[clipIndex++];
                var logical = (logicalTransform ?? item.GetGlobalTransformWithCanvas()).UiBounds(clip.Bounds);
                if (!clip.Bounds.HasArea() || !SetClip(itemClip?.Intersect(logical) ?? logical, ref activeClip))
                {
                    if (restoreClip) { SetClip(itemClip, ref activeClip); restoreClip = false; }
                    for (; i < clip.End; i++) solidOffset += commands[i].Geometry?.Length ?? 0;
                    i--; continue;
                }
                restoreClip = true;
            }
            else if (restoreClip && clips is not null && i == clips[clipIndex - 1].End)
            {
                SetClip(itemClip, ref activeClip); restoreClip = false;
            }
            var cmd = commands[i];
            var current = cmd.LocalTransform is { } local ? transform * local : transform;
            if (current != previous) { WriteAffine(current, affine); previous = current; }
            SetTint(paint, cmd.Color * modulation);
            if (cmd.Patch is { } patch)
            {
                if (!PaintNinePatch(item, patch, cmd.Color * modulation, current))
                    foreach (var slice in cmd.PatchSlices!.Value)
                    {
                        rect[0] = slice.Target.Position.X; rect[1] = slice.Target.Position.Y;
                        rect[2] = slice.Target.Size.X; rect[3] = slice.Target.Size.Y;
                        SubmitTexture(ref program, item, patch.Texture, slice.Source, false, rect, paint, affine);
                    }
                continue;
            }
            if (cmd.Geometry is { } geometry)
            {
                var material = item.ResolveMaterial();
                if (material is ShaderMaterial { Shader: not null })
                {
                    if (!cmd.ThinStroke) throw new NotSupportedException("external shader on solid mesh");
                    // Custom quad shaders retain the existing one-unit strip path.
                    for (int j = 1; j < geometry.Length; j++)
                    {
                        var origin = geometry[j - 1].Point; var delta = geometry[j].Point - origin;
                        float length = delta.Length();
                        if (length <= 0) continue;
                        var direction = delta / length;
                        WriteAffine(current * new Transform2D(direction, new(-direction.Y, direction.X), origin), affine);
                        Draw(0, -.5f, length, 1);
                    }
                    WriteAffine(current, affine);
                }
                else
                {
                    FlushCanvasQuads();
                    var handle = _assets.Pipeline("solid", Blend(material), _canvasFormat, lineStrip: cmd.ThinStroke);
                    Gpu.s2_draw_solid(_gpu, handle, solids, solidOffset, geometry.Length, affine, paint);
                }
                solidOffset += geometry.Length;
                continue;
            }
            var (p, s) = cmd.Rect;
            if (cmd.RoundedStyle is { } style)
            {
                if (CanDrawRounded(item, style))
                {
                    // The same box is often painted at many positions, including on tile ranges.
                    // Never cross a clip/state boundary or reorder different draws.
                    int clipStart = clips is not null && clipIndex < clips.Count ? clips[clipIndex].Start : commands.Count;
                    int clipEnd = restoreClip && clips is not null ? clips[clipIndex - 1].End : commands.Count;
                    int end = Math.Min(Math.Min(clipStart, clipEnd), i + 64);
                    int count = 0;
                    for (int j = i; j < end; j++)
                    {
                        var next = commands[j];
                        if (!ReferenceEquals(next.RoundedStyle, style) || next.Rect.Size != s || next.LocalTransform != cmd.LocalTransform) break;
                        var origin = current * (next.Rect.Position + style.ExpandedOffset);
                        roundedOrigins[2 * count] = origin.X; roundedOrigins[2 * count + 1] = origin.Y;
                        count++;
                    }
                    if (count > 0) { DrawRounded(item, style, s, current, roundedOrigins, count, affine); i += count - 1; continue; }
                }
                var at = p + style.ExpandedOffset;
                foreach (var piece in style.GetPieces(s))
                {
                    if (!piece.Border && !style.DrawCenter) continue;
                    var tint = (piece.Border ? style.BorderColor : style.BgColor) * modulation;
                    if (tint.A <= 0) continue;
                    SetTint(paint, tint with { A = tint.A * piece.Coverage });
                    Draw(at.X + piece.Rect.Position.X, at.Y + piece.Rect.Position.Y, piece.Rect.Size.X, piece.Rect.Size.Y);
                }
                continue;
            }
            if (cmd.Text is { } text)
            {
#if NETDOT2D_TEXT
                var host=_text??throw new InvalidDataException("Canvas text requires a packed font");
                var (handle,box)=host.GetRun(text,item.OversampleWithScale?current:_surface.Transform);
                if(handle!=0)Draw(box.Position.X,box.Position.Y,box.Size.X,box.Size.Y,handle);
                continue;
#else
                throw new InvalidDataException("Canvas text requires the text build");
#endif
            }
            if (cmd.Texture is { } texture)
            {
                rect[0] = p.X; rect[1] = p.Y; rect[2] = s.X; rect[3] = s.Y;
                if (cmd.TextureMask is { } mask)
                    DrawMaskedQuad(item, texture, mask, rect, cmd.Color * modulation, affine);
                else SubmitTexture(ref program, item, texture, cmd.Source, cmd.FilterClip, rect, paint, affine, cmd.Tile, cmd.RepeatOverride);
            }
            else if (cmd.Filled) Draw(p.X, p.Y, s.X, s.Y);
            else
            {
                float w = MathF.Min(cmd.Width, MathF.Min(s.X, s.Y) / 2);
                Draw(p.X, p.Y, s.X, w); Draw(p.X, p.Y + s.Y - w, s.X, w);
                Draw(p.X, p.Y + w, w, s.Y - 2 * w); Draw(p.X + s.X - w, p.Y + w, w, s.Y - 2 * w);
            }
        }
        if (restoreClip) SetClip(itemClip, ref activeClip);
        void Draw(float x, float y, float w, float h, nint texture = 0)
        {
            if (w <= 0 || h <= 0) return;
            rect[0] = x; rect[1] = y; rect[2] = w; rect[3] = h;
            if (program == 0) program = CanvasPipeline(item, paint);
            DrawAffine(program, item, texture == 0 ? _white : texture, rect, paint, affine);
        }
    }
}
