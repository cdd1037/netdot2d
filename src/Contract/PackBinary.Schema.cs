namespace NetDot2D.Pack;

// Field order and optional mask positions are part of the versioned wire format.
// An optional Boolean has no payload; its bit alone means it differs from the default.
// Keep this explicit schema in sync with Pack.cs; incompatible layout changes need a new version.
public static partial class PackBinary
{
    private static ScenePack ReadScenePack(Reader r)
    {
        uint mask = r.Mask(23);
        return new(
            ScenePack.CurrentVersion,
            r.Int(),
            r.Int(),
            r.Array(ReadNodeRecord),
            (mask & (1u << 0)) != 0 ? r.Array(ReadActionRecord) : null,
            (mask & (1u << 1)) != 0 ? r.Int() : 60,
            (mask & (1u << 2)) != 0 ? r.Map(static x => x.Array(static y => ReadNodeRecord(y))) : null,
            (mask & (1u << 3)) != 0 ? ReadCanvasRecord(r) : null,
            (mask & (1u << 4)) != 0 ? r.String() : null,
            (mask & (1u << 5)) != 0 ? r.String() : null,
            (mask & (1u << 6)) != 0 ? ReadProjectFontRecord(r) : null,
            (mask & (1u << 7)) != 0 ? r.Map(static x => x.String()) : null,
            (mask & (1u << 8)) != 0 ? r.Map(static x => x.String()) : null,
            (mask & (1u << 9)) != 0 ? ReadThemeRecord(r) : null,
            (mask & (1u << 10)) != 0 ? r.String() : null,
            (mask & (1u << 11)) != 0 ? r.Map(ReadAnimationLibraryRecord) : null,
            (mask & (1u << 12)) != 0 ? r.Array(ReadAudioBusRecord) : null,
            (mask & (1u << 13)) != 0 ? r.Double() : .5,
            (mask & (1u << 14)) == 0,
            (mask & (1u << 15)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 16)) != 0 ? r.Map(static x => x.String()) : null,
            (mask & (1u << 17)) == 0,
            (mask & (1u << 18)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 19)) != 0 ? r.String() : null,
            (mask & (1u << 20)) != 0 ? r.Int() : 0,
            (mask & (1u << 21)) != 0 ? r.Int() : 0,
            (mask & (1u << 22)) == 0);
    }

    private static void WriteScenePack(Writer w, ScenePack v)
    {
        uint mask = 0;
        if (v.Actions is not null) mask |= 1u << 0;
        if (v.PhysicsHz != 60) mask |= 1u << 1;
        if (v.Scenes is not null) mask |= 1u << 2;
        if (v.Canvas is not null) mask |= 1u << 3;
        if (v.UserData is not null) mask |= 1u << 4;
        if (v.EntryScene is not null) mask |= 1u << 5;
        if (v.ProjectFont is not null) mask |= 1u << 6;
        if (v.Textures is not null) mask |= 1u << 7;
        if (v.Shaders is not null) mask |= 1u << 8;
        if (v.ProjectTheme is not null) mask |= 1u << 9;
        if (v.ApplicationVersion is not null) mask |= 1u << 10;
        if (v.AnimationLibraries is not null) mask |= 1u << 11;
        if (v.AudioBuses is not null) mask |= 1u << 12;
        if (BitConverter.DoubleToInt64Bits(v.TooltipDelay) != BitConverter.DoubleToInt64Bits(.5)) mask |= 1u << 13;
        if (v.EmbedSubwindows != true) mask |= 1u << 14;
        if (v.ClearColor is not null) mask |= 1u << 15;
        if (v.Videos is not null) mask |= 1u << 16;
        if (!v.FullscreenShortcutEnabled) mask |= 1u << 17;
        if (v.BootColor is not null) mask |= 1u << 18;
        if (v.ApplicationName is not null) mask |= 1u << 19;
        if (v.WindowWidth != 0) mask |= 1u << 20;
        if (v.WindowHeight != 0) mask |= 1u << 21;
        if (!v.WindowResizable) mask |= 1u << 22;
        w.UInt(mask);
        w.Int(v.Width);
        w.Int(v.Height);
        w.Array(v.Nodes, WriteNodeRecord);
        if ((mask & (1u << 0)) != 0) w.Array(v.Actions!, WriteActionRecord);
        if ((mask & (1u << 1)) != 0) w.Int(v.PhysicsHz);
        if ((mask & (1u << 2)) != 0) w.Map(v.Scenes!, static (x, item) => x.Array(item, static (y, node) => WriteNodeRecord(y, node)));
        if ((mask & (1u << 3)) != 0) WriteCanvasRecord(w, v.Canvas!);
        if ((mask & (1u << 4)) != 0) w.String(v.UserData!);
        if ((mask & (1u << 5)) != 0) w.String(v.EntryScene!);
        if ((mask & (1u << 6)) != 0) WriteProjectFontRecord(w, v.ProjectFont!);
        if ((mask & (1u << 7)) != 0) w.Map(v.Textures!, static (x, item) => x.String(item));
        if ((mask & (1u << 8)) != 0) w.Map(v.Shaders!, static (x, item) => x.String(item));
        if ((mask & (1u << 9)) != 0) WriteThemeRecord(w, v.ProjectTheme!);
        if ((mask & (1u << 10)) != 0) w.String(v.ApplicationVersion!);
        if ((mask & (1u << 11)) != 0) w.Map(v.AnimationLibraries!, WriteAnimationLibraryRecord);
        if ((mask & (1u << 12)) != 0) w.Array(v.AudioBuses!, WriteAudioBusRecord);
        if ((mask & (1u << 13)) != 0) w.Double(v.TooltipDelay);
        if ((mask & (1u << 15)) != 0) w.Array(v.ClearColor!, static (x, item) => x.Float(item));
        if ((mask & (1u << 16)) != 0) w.Map(v.Videos!, static (x,item)=>x.String(item));
        if ((mask & (1u << 18)) != 0) w.Array(v.BootColor!, static (x, item) => x.Float(item));
        if ((mask & (1u << 19)) != 0) w.String(v.ApplicationName!);
        if ((mask & (1u << 20)) != 0) w.Int(v.WindowWidth);
        if ((mask & (1u << 21)) != 0) w.Int(v.WindowHeight);
    }

    private static ProjectFontRecord ReadProjectFontRecord(Reader r)
    {
        return new(
            r.String(),
            r.String(),
            r.String(),
            r.Bool(),
            r.Array(static x => x.Float()),
            r.Array(static x => x.Float()));
    }

    private static void WriteProjectFontRecord(Writer w, ProjectFontRecord v)
    {
        w.String(v.ResourcePath);
        w.String(v.BasePath);
        w.String(v.Asset);
        w.Bool(v.Variation);
        w.Array(v.Ascent, static (x, item) => x.Float(item));
        w.Array(v.Descent, static (x, item) => x.Float(item));
    }

    private static CanvasRecord ReadCanvasRecord(Reader r)
    {
        uint mask = r.Mask(6);
        bool keep = r.Bool();
        return new((mask & 7) switch
        {
            0 => keep ? CanvasAspect.Keep : CanvasAspect.Ignore,
            1 => CanvasAspect.Expand,
            2 => CanvasAspect.KeepWidth,
            4 => CanvasAspect.KeepHeight,
            _ => throw new InvalidDataException("conflicting canvas aspect flags"),
        }, (mask & 8) != 0, (mask & 16) != 0 ? ReadCanvasFactor(r.Float()) : 1, (mask & 32) != 0);
    }

    private static float ReadCanvasFactor(float value) => float.IsFinite(value) && value > 0 ? value :
        throw new InvalidDataException("invalid canvas scale factor");

    private static void WriteCanvasRecord(Writer w, CanvasRecord v)
    {
        w.UInt((v.Aspect switch
        {
            CanvasAspect.Ignore or CanvasAspect.Keep => 0u,
            CanvasAspect.Expand => 1u,
            CanvasAspect.KeepWidth => 2u,
            CanvasAspect.KeepHeight => 4u,
            _ => throw new InvalidDataException("invalid canvas aspect"),
        }) | (v.Integer ? 8u : 0) | (v.Factor != 1 ? 16u : 0) | (v.Disabled ? 32u : 0));
        w.Bool(v.Aspect == CanvasAspect.Keep);
        if (v.Factor != 1) w.Float(ReadCanvasFactor(v.Factor));
    }

    private static NodeRecord ReadNodeRecord(Reader r)
    {
        ulong mask = r.WideMask(38);
        return new(
            r.Int(),
            r.String(),
            r.String(),
            r.NullableString(),
            r.Float(),
            r.Float(),
            r.Float(),
            r.Float(),
            r.Int(),
            r.NullableString(),
            r.Bool(),
            r.Map(ReadExportField),
            (mask & (1u << 0)) != 0 ? ReadMaterialRecord(r) : null,
            (mask & (1u << 1)) != 0 ? ReadAudioRecord(r) : null,
            (mask & (1u << 2)) != 0 ? ReadUiRecord(r) : null,
            (mask & (1u << 3)) != 0 ? ReadLabelRecord(r) : null,
            (mask & (1u << 4)) != 0 ? ReadTransformRecord(r) : null,
            (mask & (1u << 5)) != 0 ? ReadCameraRecord(r) : null,
            (mask & (1u << 6)) != 0 ? ReadTileMapRecord(r) : null,
            (mask & (1u << 7)) != 0 ? ReadTimerRecord(r) : null,
            (mask & (1u << 8)) != 0 ? ReadSpriteAnimationRecord(r) : null,
            (mask & (1u << 9)) != 0 ? ReadAnimationPlayerRecord(r) : null,
            (mask & (1u << 10)) != 0 ? r.Int() : 0,
            (mask & (1u << 11)) != 0 ? r.Int() : -1,
            (mask & (1u << 12)) != 0,
            (mask & (1u << 13)) != 0 ? r.Int() : 0,
            (mask & (1u << 14)) != 0 ? r.Int() : 0,
            (mask & (1u << 15)) != 0,
            (mask & (1u << 16)) == 0,
            (mask & (1u << 17)) != 0 ? r.Int() : 1,
            (mask & (1u << 18)) != 0 ? r.Int() : 1,
            (mask & (1u << 19)) != 0 ? r.Int() : 0,
            (mask & (1u << 20)) != 0 ? ReadFileDialogRecord(r) : null,
            (mask & (1u << 21)) != 0 ? r.Int() : 0,
            (mask & (1u << 22)) != 0 ? r.Array(ReadPressedConnection) : null,
            (mask & (1u << 23)) != 0 ? ReadAnimationTreeRecord(r) : null,
            (mask & (1u << 24)) != 0 ? r.Float() : 0,
            (mask & (1u << 25)) != 0 ? r.Float() : 0,
            (mask & (1u << 26)) == 0,
            (mask & (1u << 27)) != 0 ? ReadWindowRecord(r) : null,
            (mask & (1u << 28)) != 0 ? ReadSubViewportRecord(r) : null,
            (mask & (1u << 29)) != 0 ? ReadSubViewportContainerRecord(r) : null,
            (mask & (1u << 30)) != 0 ? r.Int() : null,
            (mask & (1u << 31)) != 0 ? ReadBackBufferRecord(r) : null,
            (mask & (1ul << 32)) != 0 ? r.Array(static x=>x.String()) : null,
            YSort:(mask & (1ul << 33)) != 0,
            Shape:(mask & (1ul << 34)) != 0 ? new ShapeRecord(r.Array(static x=>x.Float()),
                r.Array(static x=>x.Float()),r.Float(),r.Bool(),r.Bool(),r.Float(),r.Float()) : null,
            Path:(mask & (1ul << 35)) != 0 ? ReadPathRecord(r) : null,
            Connections:(mask & (1ul << 36)) != 0 ? r.Array(ReadSceneConnection) : null,
            Parallax:(mask & (1ul << 37)) != 0 ? new ParallaxRecord(r.Float(),r.Float(),r.Float(),r.Float(),r.Float(),r.Float(),r.Int()) : null);
    }

    private static void WriteNodeRecord(Writer w, NodeRecord v)
    {
        ulong mask = 0;
        if (v.Material is not null) mask |= 1u << 0;
        if (v.Audio is not null) mask |= 1u << 1;
        if (v.Ui is not null) mask |= 1u << 2;
        if (v.Label is not null) mask |= 1u << 3;
        if (v.Transform is not null) mask |= 1u << 4;
        if (v.Camera is not null) mask |= 1u << 5;
        if (v.Tiles is not null) mask |= 1u << 6;
        if (v.Timer is not null) mask |= 1u << 7;
        if (v.Animation is not null) mask |= 1u << 8;
        if (v.AnimationPlayer is not null) mask |= 1u << 9;
        if (v.ProcessMode != 0) mask |= 1u << 10;
        if (v.Owner != -1) mask |= 1u << 11;
        if (v.Unique != false) mask |= 1u << 12;
        if (v.Z != 0) mask |= 1u << 13;
        if (v.TextureFilter != 0) mask |= 1u << 14;
        if (v.BehindParent != false) mask |= 1u << 15;
        if (v.ZRelative != true) mask |= 1u << 16;
        if (v.Hframes != 1) mask |= 1u << 17;
        if (v.Vframes != 1) mask |= 1u << 18;
        if (v.Frame != 0) mask |= 1u << 19;
        if (v.FileDialog is not null) mask |= 1u << 20;
        if (v.TextureRepeat != 0) mask |= 1u << 21;
        if (v.Pressed is not null) mask |= 1u << 22;
        if (v.AnimationTree is not null) mask |= 1u << 23;
        if (BitConverter.SingleToInt32Bits(v.SpriteOffsetX) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 24;
        if (BitConverter.SingleToInt32Bits(v.SpriteOffsetY) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 25;
        if (v.Node2DVisible != true) mask |= 1u << 26;
        if (v.Window is not null) mask |= 1u << 27;
        if (v.OffscreenViewport is not null) mask |= 1u << 28;
        if (v.ViewportDisplay is not null) mask |= 1u << 29;
        if (v.ViewportTexture is not null) mask |= 1u << 30;
        if (v.BackBuffer is not null) mask |= 1u << 31;
        if (v.Groups is {Length:>0}) mask |= 1ul << 32;
        if (v.YSort) mask |= 1ul << 33;
        if (v.Shape is not null) mask |= 1ul << 34;
        if (v.Path is not null) mask |= 1ul << 35;
        if (v.Connections is { Length: > 0 }) mask |= 1ul << 36;
        if (v.Parallax is not null) mask |= 1ul << 37;
        w.UInt(mask);
        w.Int(v.Parent);
        w.String(v.Name);
        w.String(v.Kind);
        w.NullableString(v.Script);
        w.Float(v.X);
        w.Float(v.Y);
        w.Float(v.Width);
        w.Float(v.Height);
        w.Int(v.Layer);
        w.NullableString(v.Texture);
        w.Bool(v.Centered);
        w.Map(v.Fields, WriteExportField);
        if ((mask & (1u << 0)) != 0) WriteMaterialRecord(w, v.Material!);
        if ((mask & (1u << 1)) != 0) WriteAudioRecord(w, v.Audio!);
        if ((mask & (1u << 2)) != 0) WriteUiRecord(w, v.Ui!);
        if ((mask & (1u << 3)) != 0) WriteLabelRecord(w, v.Label!);
        if ((mask & (1u << 4)) != 0) WriteTransformRecord(w, v.Transform!);
        if ((mask & (1u << 5)) != 0) WriteCameraRecord(w, v.Camera!);
        if ((mask & (1u << 6)) != 0) WriteTileMapRecord(w, v.Tiles!);
        if ((mask & (1u << 7)) != 0) WriteTimerRecord(w, v.Timer!);
        if ((mask & (1u << 8)) != 0) WriteSpriteAnimationRecord(w, v.Animation!);
        if ((mask & (1u << 9)) != 0) WriteAnimationPlayerRecord(w, v.AnimationPlayer!);
        if ((mask & (1u << 10)) != 0) w.Int(v.ProcessMode);
        if ((mask & (1u << 11)) != 0) w.Int(v.Owner);
        if ((mask & (1u << 13)) != 0) w.Int(v.Z);
        if ((mask & (1u << 14)) != 0) w.Int(v.TextureFilter);
        if ((mask & (1u << 17)) != 0) w.Int(v.Hframes);
        if ((mask & (1u << 18)) != 0) w.Int(v.Vframes);
        if ((mask & (1u << 19)) != 0) w.Int(v.Frame);
        if ((mask & (1u << 20)) != 0) WriteFileDialogRecord(w, v.FileDialog!);
        if ((mask & (1u << 21)) != 0) w.Int(v.TextureRepeat);
        if ((mask & (1u << 22)) != 0) w.Array(v.Pressed!, WritePressedConnection);
        if ((mask & (1u << 23)) != 0) WriteAnimationTreeRecord(w, v.AnimationTree!);
        if ((mask & (1u << 24)) != 0) w.Float(v.SpriteOffsetX);
        if ((mask & (1u << 25)) != 0) w.Float(v.SpriteOffsetY);
        if ((mask & (1u << 27)) != 0) WriteWindowRecord(w, v.Window!);
        if ((mask & (1u << 28)) != 0) WriteSubViewportRecord(w, v.OffscreenViewport!);
        if ((mask & (1u << 29)) != 0) WriteSubViewportContainerRecord(w, v.ViewportDisplay!);
        if ((mask & (1u << 30)) != 0) w.Int(v.ViewportTexture.GetValueOrDefault());
        if ((mask & (1u << 31)) != 0) WriteBackBufferRecord(w, v.BackBuffer!);
        if ((mask & (1ul << 32)) != 0) w.Array(v.Groups!, static (x, item)=>x.String(item));
        if(v.Shape is {} shape)
        {
            w.Array(shape.Points,static (x,item)=>x.Float(item));
            w.Array(shape.Color,static (x,item)=>x.Float(item));
            w.Float(shape.Width);w.Bool(shape.Closed);w.Bool(shape.Antialiased);w.Float(shape.OffsetX);w.Float(shape.OffsetY);
        }
        if (v.Path is {} path) WritePathRecord(w,path);
        if ((mask & (1ul << 36)) != 0) w.Array(v.Connections!, static (x,connection)=>
        {
            x.Int(connection.Target);
            x.UInt((uint)connection.Signal);
            x.String(connection.Method);
        });
        if (v.Parallax is {} layer)
        {
            w.Float(layer.ScaleX);w.Float(layer.ScaleY);w.Float(layer.OffsetX);w.Float(layer.OffsetY);
            w.Float(layer.RepeatX);w.Float(layer.RepeatY);w.Int(layer.RepeatTimes);
        }
    }

    private static PathRecord ReadPathRecord(Reader r)
    {
        if(r.Bool())
            return new(Curve:new(r.NullableString(),r.Float(),r.Array(static x=>
                new CurvePointRecord(x.Float(),x.Float(),x.Float(),x.Float(),x.Float(),x.Float()))));
        return new(null,r.Float(),r.Float(),r.Float(),r.Bool(),r.Bool(),r.Bool(),r.Bool()?r.Float():null);
    }

    private static void WritePathRecord(Writer w,PathRecord v)
    {
        w.Bool(v.Curve is not null);
        if(v.Curve is {} curve)
        {
            w.NullableString(curve.Id);
            w.Float(curve.BakeInterval);
            w.Array(curve.Points,static (x,p)=>
            {
                x.Float(p.X);x.Float(p.Y);x.Float(p.InX);x.Float(p.InY);x.Float(p.OutX);x.Float(p.OutY);
            });
            return;
        }
        w.Float(v.Progress);w.Float(v.HOffset);w.Float(v.VOffset);
        w.Bool(v.Rotates);w.Bool(v.Cubic);w.Bool(v.Loop);
        w.Bool(v.ProgressRatio.HasValue);if(v.ProgressRatio is {} ratio)w.Float(ratio);
    }

    private static BackBufferRecord ReadBackBufferRecord(Reader r)
    {
        return new(
            r.Int(),
            r.Float(),
            r.Float(),
            r.Float(),
            r.Float());
    }

    private static void WriteBackBufferRecord(Writer w, BackBufferRecord v)
    {
        w.Int(v.Mode);
        w.Float(v.X);
        w.Float(v.Y);
        w.Float(v.Width);
        w.Float(v.Height);
    }

    private static SubViewportRecord ReadSubViewportRecord(Reader r)
    {
        uint mask = r.Mask(1);
        return new(
            r.Int(),
            r.Int(),
            r.Bool(),
            r.Int(),
            (mask & (1u << 0)) != 0);
    }

    private static void WriteSubViewportRecord(Writer w, SubViewportRecord v)
    {
        uint mask = 0;
        if (v.DisableInput != false) mask |= 1u << 0;
        w.UInt(mask);
        w.Int(v.Width);
        w.Int(v.Height);
        w.Bool(v.Transparent);
        w.Int(v.UpdateMode);
    }

    private static SubViewportContainerRecord ReadSubViewportContainerRecord(Reader r)
    {
        return new(
            r.Bool(),
            r.Int());
    }

    private static void WriteSubViewportContainerRecord(Writer w, SubViewportContainerRecord v)
    {
        w.Bool(v.Stretch);
        w.Int(v.Shrink);
    }

    private static WindowRecord ReadWindowRecord(Reader r)
    {
        uint mask = r.Mask(4);
        return new(
            r.String(),
            r.Int(),
            r.Int(),
            r.Int(),
            r.Int(),
            r.Bool(),
            r.Bool(),
            (mask & (1u << 0)) != 0 ? ReadThemeRecord(r) : null,
            (mask & (1u << 1)) != 0 ? r.String() : null,
            (mask & (1u << 2)) != 0 ? r.String() : null,
            (mask & (1u << 3)) != 0 ? r.String() : null);
    }

    private static void WriteWindowRecord(Writer w, WindowRecord v)
    {
        uint mask = 0;
        if (v.Theme is not null) mask |= 1u << 0;
        if (v.ThemeType is not null) mask |= 1u << 1;
        if (v.TitleFont is not null) mask |= 1u << 2;
        if (v.TitleFontPath is not null) mask |= 1u << 3;
        w.UInt(mask);
        w.String(v.Title);
        w.Int(v.X);
        w.Int(v.Y);
        w.Int(v.Width);
        w.Int(v.Height);
        w.Bool(v.Visible);
        w.Bool(v.Borderless);
        if ((mask & (1u << 0)) != 0) WriteThemeRecord(w, v.Theme!);
        if ((mask & (1u << 1)) != 0) w.String(v.ThemeType!);
        if ((mask & (1u << 2)) != 0) w.String(v.TitleFont!);
        if ((mask & (1u << 3)) != 0) w.String(v.TitleFontPath!);
    }

    private static AnimationPlayerRecord ReadAnimationPlayerRecord(Reader r)
    {
        uint mask = r.Mask(1);
        return new(
            r.String(),
            r.String(),
            r.Float(),
            r.Int(),
            r.Array(ReadTrackClipRecord),
            (mask & (1u << 0)) != 0 ? r.Array(ReadAnimationLibraryBinding) : null);
    }

    private static void WriteAnimationPlayerRecord(Writer w, AnimationPlayerRecord v)
    {
        uint mask = 0;
        if (v.Libraries is not null) mask |= 1u << 0;
        w.UInt(mask);
        w.String(v.Root);
        w.String(v.Autoplay);
        w.Float(v.Speed);
        w.Int(v.Process);
        w.Array(v.Clips, WriteTrackClipRecord);
        if ((mask & (1u << 0)) != 0) w.Array(v.Libraries!, WriteAnimationLibraryBinding);
    }

    private static TrackClipRecord ReadTrackClipRecord(Reader r)
    {
        return new(
            r.String(),
            r.Double(),
            r.Int(),
            r.Array(ReadValueTrackRecord));
    }

    private static void WriteTrackClipRecord(Writer w, TrackClipRecord v)
    {
        w.String(v.Name);
        w.Double(v.Length);
        w.Int(v.Loop);
        w.Array(v.Tracks, WriteValueTrackRecord);
    }

    private static ValueTrackRecord ReadValueTrackRecord(Reader r)
    {
        uint mask = r.Mask(2);
        return new(
            r.String(),
            r.String(),
            r.Bool(),
            r.Bool(),
            r.Array(ReadTrackKeyRecord),
            (mask & (1u << 0)) != 0 ? r.Int() : 0,
            (mask & (1u << 1)) != 0);
    }

    private static void WriteValueTrackRecord(Writer w, ValueTrackRecord v)
    {
        uint mask = 0;
        if (v.Kind != 0) mask |= 1u << 0;
        if (v.Wrap != false) mask |= 1u << 1;
        w.UInt(mask);
        w.String(v.Target);
        w.String(v.Property);
        w.Bool(v.Nearest);
        w.Bool(v.Vector);
        w.Array(v.Keys, WriteTrackKeyRecord);
        if ((mask & (1u << 0)) != 0) w.Int(v.Kind);
    }

    private static TrackKeyRecord ReadTrackKeyRecord(Reader r)
    {
        uint mask = r.Mask(4);
        return new(
            r.Double(),
            r.Float(),
            r.Float(),
            (mask & (1u << 0)) != 0 ? r.Float() : 0,
            (mask & (1u << 1)) != 0 ? r.Float() : 0,
            (mask & (1u << 2)) != 0 ? r.Float() : 1,
            (mask & (1u << 3)) != 0 ? r.String() : null);
    }

    private static void WriteTrackKeyRecord(Writer w, TrackKeyRecord v)
    {
        uint mask = 0;
        if (BitConverter.SingleToInt32Bits(v.Z) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 0;
        if (BitConverter.SingleToInt32Bits(v.W) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 1;
        if (BitConverter.SingleToInt32Bits(v.Ease) != BitConverter.SingleToInt32Bits(1f)) mask |= 1u << 2;
        if (v.Texture is not null) mask |= 1u << 3;
        w.UInt(mask);
        w.Double(v.Time);
        w.Float(v.X);
        w.Float(v.Y);
        if ((mask & (1u << 0)) != 0) w.Float(v.Z);
        if ((mask & (1u << 1)) != 0) w.Float(v.W);
        if ((mask & (1u << 2)) != 0) w.Float(v.Ease);
        if ((mask & (1u << 3)) != 0) w.String(v.Texture!);
    }

    private static SpriteAnimationRecord ReadSpriteAnimationRecord(Reader r)
    {
        return new(
            r.String(),
            r.String(),
            r.Int(),
            r.Float(),
            r.Float(),
            r.Bool(),
            r.Float(),
            r.Float(),
            r.Bool(),
            r.Bool(),
            r.Bool(),
            r.Array(ReadAnimationClipRecord),r.NullableString());
    }

    private static void WriteSpriteAnimationRecord(Writer w, SpriteAnimationRecord v)
    {
        w.String(v.Animation);
        w.String(v.Autoplay);
        w.Int(v.Frame);
        w.Float(v.Progress);
        w.Float(v.Speed);
        w.Bool(v.Centered);
        w.Float(v.OffsetX);
        w.Float(v.OffsetY);
        w.Bool(v.FlipX);
        w.Bool(v.FlipY);
        w.Bool(v.Visible);
        w.Array(v.Clips, WriteAnimationClipRecord);
        w.NullableString(v.FrameSetId);
    }

    private static AnimationClipRecord ReadAnimationClipRecord(Reader r)
    {
        return new(
            r.String(),
            r.Double(),
            r.Int(),
            r.Array(ReadAnimationFrameRecord));
    }

    private static void WriteAnimationClipRecord(Writer w, AnimationClipRecord v)
    {
        w.String(v.Name);
        w.Double(v.Fps);
        w.Int(v.Loop);
        w.Array(v.Frames, WriteAnimationFrameRecord);
    }

    private static AnimationFrameRecord ReadAnimationFrameRecord(Reader r)
    {
        return new(
            r.NullableString(),r.Float(),
            r.Bool()?[r.Float(),r.Float(),r.Float(),r.Float()]:null,
            r.Bool()?[r.Float(),r.Float(),r.Float(),r.Float()]:null,r.Bool());
    }

    private static void WriteAnimationFrameRecord(Writer w, AnimationFrameRecord v)
    {
        w.NullableString(v.Texture);
        w.Float(v.Duration);
        w.Bool(v.Region is not null);
        if(v.Region is {} region) foreach(var item in region) w.Float(item);
        w.Bool(v.Margin is not null);
        if(v.Margin is {} margin) foreach(var item in margin) w.Float(item);
        w.Bool(v.FilterClip);
    }

    private static TimerRecord ReadTimerRecord(Reader r)
    {
        return new(
            r.Double(),
            r.Int(),
            r.Bool(),
            r.Bool(),
            r.Bool());
    }

    private static void WriteTimerRecord(Writer w, TimerRecord v)
    {
        w.Double(v.Wait);
        w.Int(v.Process);
        w.Bool(v.OneShot);
        w.Bool(v.Autostart);
        w.Bool(v.IgnoreTimeScale);
    }

    private static TileMapRecord ReadTileMapRecord(Reader r)
    {
        return new(
            r.Int(),
            r.Int(),
            r.Bool(),
            r.Bool(),
            r.Array(ReadTileRecord),
            r.Array(static x => x.Int()));
    }

    private static void WriteTileMapRecord(Writer w, TileMapRecord v)
    {
        w.Int(v.Width);
        w.Int(v.Height);
        w.Bool(v.Enabled);
        w.Bool(v.Visible);
        w.Array(v.Definitions, WriteTileRecord);
        w.Array(v.Cells, static (x, item) => x.Int(item));
    }

    private static TileRecord ReadTileRecord(Reader r)
    {
        uint mask = r.Mask(2);
        return new(
            r.String(),
            r.Int(),
            r.Int(),
            r.Int(),
            r.Int(),
            r.Int(),
            r.Int(),
            r.Bool(),
            r.Bool(),
            (mask & (1u << 0)) != 0 ? r.Array(ReadTileFrameRecord) : null,
            (mask & (1u << 1)) != 0);
    }

    private static void WriteTileRecord(Writer w, TileRecord v)
    {
        uint mask = 0;
        if (v.Frames is not null) mask |= 1u << 0;
        if (v.Transpose) mask |= 1u << 1;
        w.UInt(mask);
        w.String(v.Texture);
        w.Int(v.Source);
        w.Int(v.AtlasX);
        w.Int(v.AtlasY);
        w.Int(v.Alternate);
        w.Int(v.U);
        w.Int(v.V);
        w.Bool(v.FlipX);
        w.Bool(v.FlipY);
        if ((mask & (1u << 0)) != 0) w.Array(v.Frames!, WriteTileFrameRecord);
    }

    private static TileFrameRecord ReadTileFrameRecord(Reader r)
    {
        return new(
            r.Int(),
            r.Int(),
            r.Double());
    }

    private static void WriteTileFrameRecord(Writer w, TileFrameRecord v)
    {
        w.Int(v.U);
        w.Int(v.V);
        w.Double(v.End);
    }

    private static TransformRecord ReadTransformRecord(Reader r)
    {
        return new(
            r.Float(),
            r.Float(),
            r.Float(),
            r.Float());
    }

    private static void WriteTransformRecord(Writer w, TransformRecord v)
    {
        w.Float(v.Rotation);
        w.Float(v.ScaleX);
        w.Float(v.ScaleY);
        w.Float(v.Skew);
    }

    private static CameraRecord ReadCameraRecord(Reader r)
    {
        uint mask = r.Mask(19);
        return new(
            r.Bool(),
            r.Float(),
            r.Float(),
            r.Float(),
            r.Float(),
            r.Int(),
            r.Bool(),
            (mask & (1u << 0)) == 0,
            (mask & (1u << 1)) != 0 ? r.Int() : -10_000_000,
            (mask & (1u << 2)) != 0 ? r.Int() : -10_000_000,
            (mask & (1u << 3)) != 0 ? r.Int() : 10_000_000,
            (mask & (1u << 4)) != 0 ? r.Int() : 10_000_000,
            (mask & (1u << 5)) != 0,
            (mask & (1u << 6)) != 0,
            (mask & (1u << 7)) != 0 ? r.Float() : 5,
            (mask & (1u << 8)) != 0 ? r.Int() : 1,
            (mask & (1u << 9)) != 0, (mask & (1u << 10)) != 0 ? r.Float() : 5,
            (mask & (1u << 11)) != 0, (mask & (1u << 12)) != 0,
            (mask & (1u << 13)) != 0 ? r.Float() : 0, (mask & (1u << 14)) != 0 ? r.Float() : 0,
            (mask & (1u << 15)) != 0 ? r.Float() : .2f, (mask & (1u << 16)) != 0 ? r.Float() : .2f,
            (mask & (1u << 17)) != 0 ? r.Float() : .2f, (mask & (1u << 18)) != 0 ? r.Float() : .2f);
    }

    private static void WriteCameraRecord(Writer w, CameraRecord v)
    {
        uint mask = 0;
        if (v.LimitEnabled != true) mask |= 1u << 0;
        if (v.LimitLeft != -10_000_000) mask |= 1u << 1;
        if (v.LimitTop != -10_000_000) mask |= 1u << 2;
        if (v.LimitRight != 10_000_000) mask |= 1u << 3;
        if (v.LimitBottom != 10_000_000) mask |= 1u << 4;
        if (v.LimitSmoothed != false) mask |= 1u << 5;
        if (v.PositionSmoothingEnabled != false) mask |= 1u << 6;
        if (BitConverter.SingleToInt32Bits(v.PositionSmoothingSpeed) != BitConverter.SingleToInt32Bits(5f)) mask |= 1u << 7;
        if (v.ProcessCallback != 1) mask |= 1u << 8;
        if (v.RotationSmoothingEnabled) mask |= 1u << 9;
        if (v.RotationSmoothingSpeed != 5) mask |= 1u << 10;
        if (v.DragHorizontalEnabled) mask |= 1u << 11;
        if (v.DragVerticalEnabled) mask |= 1u << 12;
        if (v.DragHorizontalOffset != 0) mask |= 1u << 13;
        if (v.DragVerticalOffset != 0) mask |= 1u << 14;
        if (v.DragLeftMargin != .2f) mask |= 1u << 15;
        if (v.DragTopMargin != .2f) mask |= 1u << 16;
        if (v.DragRightMargin != .2f) mask |= 1u << 17;
        if (v.DragBottomMargin != .2f) mask |= 1u << 18;
        w.UInt(mask);
        w.Bool(v.Enabled);
        w.Float(v.ZoomX);
        w.Float(v.ZoomY);
        w.Float(v.OffsetX);
        w.Float(v.OffsetY);
        w.Int(v.Anchor);
        w.Bool(v.IgnoreRotation);
        if ((mask & (1u << 1)) != 0) w.Int(v.LimitLeft);
        if ((mask & (1u << 2)) != 0) w.Int(v.LimitTop);
        if ((mask & (1u << 3)) != 0) w.Int(v.LimitRight);
        if ((mask & (1u << 4)) != 0) w.Int(v.LimitBottom);
        if ((mask & (1u << 7)) != 0) w.Float(v.PositionSmoothingSpeed);
        if ((mask & (1u << 8)) != 0) w.Int(v.ProcessCallback);
        if ((mask & (1u << 10)) != 0) w.Float(v.RotationSmoothingSpeed);
        if ((mask & (1u << 13)) != 0) w.Float(v.DragHorizontalOffset);
        if ((mask & (1u << 14)) != 0) w.Float(v.DragVerticalOffset);
        if ((mask & (1u << 15)) != 0) w.Float(v.DragLeftMargin);
        if ((mask & (1u << 16)) != 0) w.Float(v.DragTopMargin);
        if ((mask & (1u << 17)) != 0) w.Float(v.DragRightMargin);
        if ((mask & (1u << 18)) != 0) w.Float(v.DragBottomMargin);
    }

    private static ExportField ReadExportField(Reader r)
    {
        uint mask = r.Mask(1);
        return new(
            r.String(),
            r.Int(),
            r.NullableString(),
            (mask & (1u << 0)) != 0 ? r.String() : null);
    }

    private static void WriteExportField(Writer w, ExportField v)
    {
        uint mask = 0;
        if (v.Text is not null) mask |= 1u << 0;
        w.UInt(mask);
        w.String(v.Kind);
        w.Int(v.Number);
        w.NullableString(v.Asset);
        if ((mask & (1u << 0)) != 0) w.String(v.Text!);
    }

    private static MaterialRecord ReadMaterialRecord(Reader r)
    {
        uint mask = r.Mask(5);
        return new(
            r.String(),
            r.Map(static x => x.Float()),
            (mask & (1u << 0)) != 0 ? r.String() : null,
            (mask & (1u << 1)) != 0 ? r.Map(static x => x.Array(static y => y.Float())) : null,
            (mask & (1u << 2)) != 0 ? r.Map(static x => x.String()) : null,
            (mask & (1u << 3)) != 0 ? r.Map(static x => x.Int()) : null,
            (mask & (1u << 4)) != 0 ? r.Map(static x => x.Bool()) : null);
    }

    private static void WriteMaterialRecord(Writer w, MaterialRecord v)
    {
        uint mask = 0;
        if (v.SourcePath is not null) mask |= 1u << 0;
        if (v.VectorParams is not null) mask |= 1u << 1;
        if (v.SamplerParams is not null) mask |= 1u << 2;
        if (v.IntParams is not null) mask |= 1u << 3;
        if (v.BoolParams is not null) mask |= 1u << 4;
        w.UInt(mask);
        w.String(v.Shader);
        w.Map(v.Params, static (x, item) => x.Float(item));
        if ((mask & (1u << 0)) != 0) w.String(v.SourcePath!);
        if ((mask & (1u << 1)) != 0) w.Map(v.VectorParams!, static (x, item) => x.Array(item, static (y, number) => y.Float(number)));
        if ((mask & (1u << 2)) != 0) w.Map(v.SamplerParams!, static (x, item) => x.String(item));
        if ((mask & (1u << 3)) != 0) w.Map(v.IntParams!, static (x, item) => x.Int(item));
        if ((mask & (1u << 4)) != 0) w.Map(v.BoolParams!, static (x, item) => x.Bool(item));
    }

    private static ShaderDescriptor ReadShaderDescriptor(Reader r)
    {
        uint mask = r.Mask(8);
        return new(
            r.Int(),
            r.Array(static x => x.String()),
            r.Array(static x => x.Float()),
            (mask & (1u << 0)) != 0 ? r.Array(static x => x.String()) : null,
            (mask & (1u << 1)) != 0 ? r.Array(static x => x.String()) : null,
            (mask & (1u << 2)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 3)) != 0 ? r.Array(static x => x.String()) : null,
            (mask & (1u << 4)) != 0 ? r.Array(static x => x.Bool()) : null,
            (mask & (1u << 5)) != 0,
            (mask & (1u << 6)) != 0 ? r.Int() : -1,
            (mask & (1u << 7)) != 0);
    }

    private static void WriteShaderDescriptor(Writer w, ShaderDescriptor v)
    {
        uint mask = 0;
        if (v.VectorNames is not null) mask |= 1u << 0;
        if (v.VectorKinds is not null) mask |= 1u << 1;
        if (v.VectorDefaults is not null) mask |= 1u << 2;
        if (v.SamplerNames is not null) mask |= 1u << 3;
        if (v.SamplerLinear is not null) mask |= 1u << 4;
        if (v.CanvasBuiltins != false) mask |= 1u << 5;
        if (v.ScreenSampler != -1) mask |= 1u << 6;
        if (v.ScreenMipmaps != false) mask |= 1u << 7;
        w.UInt(mask);
        w.Int(v.Blend);
        w.Array(v.Names, static (x, item) => x.String(item));
        w.Array(v.Defaults, static (x, item) => x.Float(item));
        if ((mask & (1u << 0)) != 0) w.Array(v.VectorNames!, static (x, item) => x.String(item));
        if ((mask & (1u << 1)) != 0) w.Array(v.VectorKinds!, static (x, item) => x.String(item));
        if ((mask & (1u << 2)) != 0) w.Array(v.VectorDefaults!, static (x, item) => x.Float(item));
        if ((mask & (1u << 3)) != 0) w.Array(v.SamplerNames!, static (x, item) => x.String(item));
        if ((mask & (1u << 4)) != 0) w.Array(v.SamplerLinear!, static (x, item) => x.Bool(item));
        if ((mask & (1u << 6)) != 0) w.Int(v.ScreenSampler);
    }

    private static AudioRecord ReadAudioRecord(Reader r)
    {
        uint mask = r.Mask(2);
        return new(
            r.NullableString(),
            r.NullableString(),
            r.Int(),
            r.Int(),
            r.Bool(),
            r.Int(),
            r.Int(),
            r.Double(),
            r.Float(),
            (mask & (1u << 0)) != 0 ? r.String() : "Master",
            (mask & (1u << 1)) != 0 ? r.Int() : 0);
    }

    private static void WriteAudioRecord(Writer w, AudioRecord v)
    {
        uint mask = 0;
        if (v.Bus != "Master") mask |= 1u << 0;
        if (v.Polyphony != 0) mask |= 1u << 1;
        w.UInt(mask);
        w.NullableString(v.Asset);
        w.NullableString(v.Codec);
        w.Int(v.Rate);
        w.Int(v.Channels);
        w.Bool(v.Loop);
        w.Int(v.LoopBegin);
        w.Int(v.LoopEnd);
        w.Double(v.LoopOffset);
        w.Float(v.VolumeDb);
        if ((mask & (1u << 0)) != 0) w.String(v.Bus);
        if ((mask & (1u << 1)) != 0) w.Int(v.Polyphony);
    }

    private static AudioBusRecord ReadAudioBusRecord(Reader r)
    {
        return new(
            r.String(),
            r.Float(),
            r.Bool());
    }

    private static void WriteAudioBusRecord(Writer w, AudioBusRecord v)
    {
        w.String(v.Name);
        w.Float(v.VolumeDb);
        w.Bool(v.Muted);
    }

    private const uint UiHasVideo=1u << 17;
    private const uint UiHasVideoSpeed=1u << 18;

    private static UiRecord ReadUiRecord(Reader r)
    {
        uint mask = r.Mask(21);
        if ((mask & UiHasVideoSpeed) != 0 && (mask & UiHasVideo) == 0)
            throw new InvalidDataException("video speed without a video record");
        return new(
            r.Array(static x => x.Float()),
            r.Array(static x => x.Float()),
            r.Float(),
            r.Float(),
            r.Int(),
            r.Int(),
            r.Float(),
            r.Int(),
            r.Int(),
            (mask & (1u << 0)) == 0,
            (mask & (1u << 1)) != 0 ? r.Int() : 0,
            (mask & (1u << 2)) != 0 ? ReadCommonUiRecord(r) : null,
            (mask & (1u << 3)) != 0,
            (mask & (1u << 4)) == 0,
            (mask & (1u << 5)) != 0 ? r.Int() : 1,
            (mask & (1u << 6)) != 0 ? r.Int() : 1,
            (mask & (1u << 7)) != 0 ? r.Int() : 0,
            (mask & (1u << 8)) != 0 ? r.Float() : 0,
            (mask & (1u << 9)) != 0 ? r.Float() : 1,
            (mask & (1u << 10)) != 0 ? r.Float() : 1,
            (mask & (1u << 11)) != 0 ? r.Float() : 0,
            (mask & (1u << 12)) != 0 ? r.Float() : 0,
            (mask & (1u << 13)) != 0 ? r.String() : null,
            (mask & (1u << 14)) != 0 ? r.String() : null,
            (mask & (1u << 15)) != 0 ? r.Int() : 0,
            (mask & (1u << 16)) != 0 ? r.Int() : 0,
            (mask & UiHasVideo) != 0 ? ReadVideoRecord(r,(mask & UiHasVideoSpeed) != 0) : null,
            (mask & (1u << 19)) != 0,
            (mask & (1u << 20)) != 0 ? r.Array(static x=>x.String()) : null);
    }

    private static void WriteUiRecord(Writer w, UiRecord v)
    {
        uint mask = 0;
        if (v.Visible != true) mask |= 1u << 0;
        if (v.Mouse != 0) mask |= 1u << 1;
        if (v.Common is not null) mask |= 1u << 2;
        if (v.Clip != false) mask |= 1u << 3;
        if (v.PassScroll != true) mask |= 1u << 4;
        if (v.GrowX != 1) mask |= 1u << 5;
        if (v.GrowY != 1) mask |= 1u << 6;
        if (v.BoxAlignment != 0) mask |= 1u << 7;
        if (BitConverter.SingleToInt32Bits(v.Rotation) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 8;
        if (BitConverter.SingleToInt32Bits(v.ScaleX) != BitConverter.SingleToInt32Bits(1f)) mask |= 1u << 9;
        if (BitConverter.SingleToInt32Bits(v.ScaleY) != BitConverter.SingleToInt32Bits(1f)) mask |= 1u << 10;
        if (BitConverter.SingleToInt32Bits(v.PivotX) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 11;
        if (BitConverter.SingleToInt32Bits(v.PivotY) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 12;
        if (v.ThemeType is not null) mask |= 1u << 13;
        if (v.Tooltip is not null) mask |= 1u << 14;
        if (v.Cursor != 0) mask |= 1u << 15;
        if (v.ClipChildren != 0) mask |= 1u << 16;
        if (v.BoxReverseSort) mask |= 1u << 19;
        if (v.FocusNeighbors is not null) mask |= 1u << 20;
        if (v.Video is {} settings)
        {
            mask |= UiHasVideo;
            if (settings.SpeedScale != 1) mask |= UiHasVideoSpeed;
        }
        w.UInt(mask);
        w.Array(v.Anchors, static (x, item) => x.Float(item));
        w.Array(v.Offsets, static (x, item) => x.Float(item));
        w.Float(v.MinWidth);
        w.Float(v.MinHeight);
        w.Int(v.Horizontal);
        w.Int(v.Vertical);
        w.Float(v.Stretch);
        w.Int(v.FocusMode);
        w.Int(v.Separation);
        if ((mask & (1u << 1)) != 0) w.Int(v.Mouse);
        if ((mask & (1u << 2)) != 0) WriteCommonUiRecord(w, v.Common!);
        if ((mask & (1u << 5)) != 0) w.Int(v.GrowX);
        if ((mask & (1u << 6)) != 0) w.Int(v.GrowY);
        if ((mask & (1u << 7)) != 0) w.Int(v.BoxAlignment);
        if ((mask & (1u << 8)) != 0) w.Float(v.Rotation);
        if ((mask & (1u << 9)) != 0) w.Float(v.ScaleX);
        if ((mask & (1u << 10)) != 0) w.Float(v.ScaleY);
        if ((mask & (1u << 11)) != 0) w.Float(v.PivotX);
        if ((mask & (1u << 12)) != 0) w.Float(v.PivotY);
        if ((mask & (1u << 13)) != 0) w.String(v.ThemeType!);
        if ((mask & (1u << 14)) != 0) w.String(v.Tooltip!);
        if ((mask & (1u << 15)) != 0) w.Int(v.Cursor);
        if ((mask & (1u << 16)) != 0) w.Int(v.ClipChildren);
        if (v.Video is {} video) WriteVideoRecord(w,video,(mask & UiHasVideoSpeed) != 0);
        if (v.FocusNeighbors is {} neighbors) w.Array(neighbors,static (x,path)=>x.String(path));
    }

    private static VideoRecord ReadVideoRecord(Reader r,bool withSpeed)=>
        new(r.NullableString(),r.Bool(),r.Bool(),r.Bool(),r.Bool(),r.Float(),r.String(),r.Int(),withSpeed?r.Float():1);

    private static void WriteVideoRecord(Writer w,VideoRecord video,bool withSpeed)
    {
        w.NullableString(video.Stream);w.Bool(video.Autoplay);w.Bool(video.Loop);w.Bool(video.Paused);
        w.Bool(video.Expand);w.Float(video.VolumeDb);w.String(video.Bus);w.Int(video.BufferingMsec);
        if (withSpeed) w.Float(video.SpeedScale);
    }

    private static CommonUiRecord ReadCommonUiRecord(Reader r)
    {
        uint mask = r.Mask(18);
        return new(
            (mask & (1u << 0)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 1)) != 0 ? ReadImageUiRecord(r) : null,
            (mask & (1u << 2)) != 0 ? ReadContainerUiRecord(r) : null,
            (mask & (1u << 3)) != 0 ? ReadButtonUiRecord(r) : null,
            (mask & (1u << 4)) != 0 ? ReadRangeUiRecord(r) : null,
            (mask & (1u << 5)) != 0 ? ReadLabelRecord(r) : null,
            (mask & (1u << 6)) != 0 ? ReadScrollUiRecord(r) : null,
            (mask & (1u << 7)) != 0 ? ReadPanelUiRecord(r) : null,
            (mask & (1u << 8)) != 0 ? ReadTextureButtonRecord(r) : null,
            (mask & (1u << 9)) != 0 ? ReadRichTextRecord(r) : null,
            (mask & (1u << 10)) != 0 ? ReadThemeRecord(r) : null,
            (mask & (1u << 11)) != 0 ? r.Array(ReadThemeItem) : null,
            (mask & (1u << 12)) != 0 ? ReadLineEditRecord(r) : null,
            (mask & (1u << 13)) != 0 ? ReadTabRecord(r) : null,
            (mask & (1u << 14)) != 0 ? ReadOptionRecord(r) : null,
            (mask & (1u << 15)) != 0 ? ReadSpinRecord(r) : null,
            (mask & (1u << 16)) != 0 ? r.Int() : null,
            (mask & (1u << 17)) != 0 ? ReadTreeRecord(r) : null);
    }

    private static void WriteCommonUiRecord(Writer w, CommonUiRecord v)
    {
        uint mask = 0;
        if (v.Color is not null) mask |= 1u << 0;
        if (v.Image is not null) mask |= 1u << 1;
        if (v.Container is not null) mask |= 1u << 2;
        if (v.Button is not null) mask |= 1u << 3;
        if (v.Range is not null) mask |= 1u << 4;
        if (v.Caption is not null) mask |= 1u << 5;
        if (v.Scroll is not null) mask |= 1u << 6;
        if (v.Panel is not null) mask |= 1u << 7;
        if (v.TextureButton is not null) mask |= 1u << 8;
        if (v.RichText is not null) mask |= 1u << 9;
        if (v.Theme is not null) mask |= 1u << 10;
        if (v.Overrides is not null) mask |= 1u << 11;
        if (v.LineEdit is not null) mask |= 1u << 12;
        if (v.Tab is not null) mask |= 1u << 13;
        if (v.Option is not null) mask |= 1u << 14;
        if (v.Spin is not null) mask |= 1u << 15;
        if (v.FlowAlignment is not null) mask |= 1u << 16;
        if (v.Tree is not null) mask |= 1u << 17;
        w.UInt(mask);
        if ((mask & (1u << 0)) != 0) w.Array(v.Color!, static (x, item) => x.Float(item));
        if ((mask & (1u << 1)) != 0) WriteImageUiRecord(w, v.Image!);
        if ((mask & (1u << 2)) != 0) WriteContainerUiRecord(w, v.Container!);
        if ((mask & (1u << 3)) != 0) WriteButtonUiRecord(w, v.Button!);
        if ((mask & (1u << 4)) != 0) WriteRangeUiRecord(w, v.Range!);
        if ((mask & (1u << 5)) != 0) WriteLabelRecord(w, v.Caption!);
        if ((mask & (1u << 6)) != 0) WriteScrollUiRecord(w, v.Scroll!);
        if ((mask & (1u << 7)) != 0) WritePanelUiRecord(w, v.Panel!);
        if ((mask & (1u << 8)) != 0) WriteTextureButtonRecord(w, v.TextureButton!);
        if ((mask & (1u << 9)) != 0) WriteRichTextRecord(w, v.RichText!);
        if ((mask & (1u << 10)) != 0) WriteThemeRecord(w, v.Theme!);
        if ((mask & (1u << 11)) != 0) w.Array(v.Overrides!, WriteThemeItem);
        if ((mask & (1u << 12)) != 0) WriteLineEditRecord(w, v.LineEdit!);
        if ((mask & (1u << 13)) != 0) WriteTabRecord(w, v.Tab!);
        if ((mask & (1u << 14)) != 0) WriteOptionRecord(w, v.Option!);
        if ((mask & (1u << 15)) != 0) WriteSpinRecord(w, v.Spin!);
        if ((mask & (1u << 16)) != 0) w.Int(v.FlowAlignment.GetValueOrDefault());
        if ((mask & (1u << 17)) != 0) WriteTreeRecord(w, v.Tree!);
    }

    private static PanelUiRecord ReadPanelUiRecord(Reader r)
    {
        return new(
            r.Array(static x => x.Float()),
            r.Array(static x => x.Float()));
    }

    private static void WritePanelUiRecord(Writer w, PanelUiRecord v)
    {
        w.Array(v.Color, static (x, item) => x.Float(item));
        w.Array(v.Margins, static (x, item) => x.Float(item));
    }

    private static ScrollUiRecord ReadScrollUiRecord(Reader r)
    {
        int x=r.Int(),y=r.Int(),horizontal=r.Int(),vertical=r.Int();
        bool follow=r.Bool();
        // The horizontal-default Boolean occupied 0/1 in this slot.
        uint flags=r.UInt();
        if((flags&~3u)!=0)throw new InvalidDataException("invalid scroll flags");
        return new(x,y,horizontal,vertical,follow,(flags&1)!=0,
            r.Float(),
            r.Float(),
            r.Int(),
            r.Int(),
            r.Double(),
            r.Double(),(flags&2)!=0);
    }

    private static void WriteScrollUiRecord(Writer w, ScrollUiRecord v)
    {
        w.Int(v.X);
        w.Int(v.Y);
        w.Int(v.Horizontal);
        w.Int(v.Vertical);
        w.Bool(v.Follow);
        w.UInt((v.HorizontalDefault?1u:0u)|(v.DrawFocusBorder?2u:0u));
        w.Float(v.HThickness);
        w.Float(v.VThickness);
        w.Int(v.HSeparation);
        w.Int(v.VSeparation);
        w.Double(v.HStep);
        w.Double(v.VStep);
    }

    private static ImageUiRecord ReadImageUiRecord(Reader r)
    {
        return new(
            r.NullableString(),
            r.Int(),
            r.Int(),
            r.Bool(),
            r.Bool());
    }

    private static void WriteImageUiRecord(Writer w, ImageUiRecord v)
    {
        w.NullableString(v.Asset);
        w.Int(v.Expand);
        w.Int(v.Stretch);
        w.Bool(v.FlipH);
        w.Bool(v.FlipV);
    }

    private static ContainerUiRecord ReadContainerUiRecord(Reader r)
    {
        uint mask = r.Mask(5);
        return new(
            (mask & (1u << 0)) != 0 ? r.Array(static x => x.Int()) : null,
            (mask & (1u << 1)) != 0,
            (mask & (1u << 2)) != 0 ? r.Int() : 1,
            (mask & (1u << 3)) != 0 ? r.Int() : 4,
            (mask & (1u << 4)) != 0 ? r.Int() : 4);
    }

    private static void WriteContainerUiRecord(Writer w, ContainerUiRecord v)
    {
        uint mask = 0;
        if (v.Margins is not null) mask |= 1u << 0;
        if (v.TopLeft != false) mask |= 1u << 1;
        if (v.Columns != 1) mask |= 1u << 2;
        if (v.HSeparation != 4) mask |= 1u << 3;
        if (v.VSeparation != 4) mask |= 1u << 4;
        w.UInt(mask);
        if ((mask & (1u << 0)) != 0) w.Array(v.Margins!, static (x, item) => x.Int(item));
        if ((mask & (1u << 2)) != 0) w.Int(v.Columns);
        if ((mask & (1u << 3)) != 0) w.Int(v.HSeparation);
        if ((mask & (1u << 4)) != 0) w.Int(v.VSeparation);
    }

    private static ButtonUiRecord ReadButtonUiRecord(Reader r)
    {
        return new(
            r.String(),
            r.Int(),
            r.Bool(),
            r.Bool(),
            r.Bool(),
            r.Bool(),
            r.Int());
    }

    private static void WriteButtonUiRecord(Writer w, ButtonUiRecord v)
    {
        w.String(v.Text);
        w.Int(v.Alignment);
        w.Bool(v.Flat);
        w.Bool(v.Disabled);
        w.Bool(v.Toggle);
        w.Bool(v.Pressed);
        w.Int(v.Action);
    }

    private static RangeUiRecord ReadRangeUiRecord(Reader r)
    {
        uint mask = r.Mask(10);
        return new(
            r.Double(),
            r.Double(),
            r.Double(),
            r.Double(),
            r.Double(),
            r.Bool(),
            r.Bool(),
            r.Bool(),
            (mask & (1u << 0)) == 0,
            (mask & (1u << 1)) == 0,
            (mask & (1u << 2)) != 0 ? r.Int() : 0,
            (mask & (1u << 3)) != 0,
            (mask & (1u << 4)) != 0,
            (mask & (1u << 5)) != 0 ? r.Int() : 12,
            (mask & (1u << 6)) == 0,
            (mask & (1u << 7)) != 0 ? r.Int() : 0,
            (mask & (1u << 8)) != 0,
            (mask & (1u << 9)) != 0 ? r.Int() : 0);
    }

    private static void WriteRangeUiRecord(Writer w, RangeUiRecord v)
    {
        uint mask = 0;
        if (v.Editable != true) mask |= 1u << 0;
        if (v.Scrollable != true) mask |= 1u << 1;
        if (v.Ticks != 0) mask |= 1u << 2;
        if (v.TicksOnBorders != false) mask |= 1u << 3;
        if (v.CenterGrabber != false) mask |= 1u << 4;
        if (v.Grabber != 12) mask |= 1u << 5;
        if (v.Percentage != true) mask |= 1u << 6;
        if (v.Fill != 0) mask |= 1u << 7;
        if (v.Indeterminate != false) mask |= 1u << 8;
        if (v.TicksPosition != 0) mask |= 1u << 9;
        w.UInt(mask);
        w.Double(v.Min);
        w.Double(v.Max);
        w.Double(v.Step);
        w.Double(v.Page);
        w.Double(v.Value);
        w.Bool(v.Rounded);
        w.Bool(v.AllowGreater);
        w.Bool(v.AllowLesser);
        if ((mask & (1u << 2)) != 0) w.Int(v.Ticks);
        if ((mask & (1u << 5)) != 0) w.Int(v.Grabber);
        if ((mask & (1u << 7)) != 0) w.Int(v.Fill);
        if ((mask & (1u << 9)) != 0) w.Int(v.TicksPosition);
    }

    private static LabelRecord ReadLabelRecord(Reader r)
    {
        uint mask = r.Mask(7);
        return new(
            r.String(),
            r.String(),
            r.Int(),
            r.Int(),
            r.Int(),
            r.Int(),
            r.Int(),
            r.Array(static x => x.Float()),
            (mask & (1u << 0)) != 0 ? r.String() : null,
            (mask & (1u << 1)) != 0,
            (mask & (1u << 2)) != 0,
            (mask & (1u << 3)) != 0 ? r.Int() : 0,
            (mask & (1u << 4)) != 0 ? r.Int() : -1,
            (mask & (1u << 5)) != 0 ? ReadLabelSettingsRecord(r) : null,
            (mask & (1u << 6)) != 0 ? ReadTextFit(r) : null);
    }

    private static void WriteLabelRecord(Writer w, LabelRecord v)
    {
        uint mask = 0;
        if (v.ResourcePath is not null) mask |= 1u << 0;
        if (v.ProjectDefault != false) mask |= 1u << 1;
        if (v.ClipText != false) mask |= 1u << 2;
        if (v.Overrun != 0) mask |= 1u << 3;
        if (v.MaxLines != -1) mask |= 1u << 4;
        if (v.Settings is not null) mask |= 1u << 5;
        if (v.FontFit is not null) mask |= 1u << 6;
        w.UInt(mask);
        w.String(v.Text);
        w.String(v.Font);
        w.Int(v.Size);
        w.Int(v.Spacing);
        w.Int(v.Wrap);
        w.Int(v.Horizontal);
        w.Int(v.Vertical);
        w.Array(v.Color, static (x, item) => x.Float(item));
        if ((mask & (1u << 0)) != 0) w.String(v.ResourcePath!);
        if ((mask & (1u << 3)) != 0) w.Int(v.Overrun);
        if ((mask & (1u << 4)) != 0) w.Int(v.MaxLines);
        if ((mask & (1u << 5)) != 0) WriteLabelSettingsRecord(w, v.Settings!);
        if ((mask & (1u << 6)) != 0) WriteTextFit(w, v.FontFit!);
    }

    private static ActionRecord ReadActionRecord(Reader r)
    {
        return new(
            r.String(),
            r.Float(),
            r.Array(ReadInputBinding));
    }

    private static void WriteActionRecord(Writer w, ActionRecord v)
    {
        w.String(v.Name);
        w.Float(v.Deadzone);
        w.Array(v.Bindings, WriteInputBinding);
    }

    private static InputBinding ReadInputBinding(Reader r)
    {
        int kind=r.Int(),code=r.Int(),modifiers=r.Int();
        if(kind is <0 or >2||modifiers is <0 or >15)throw new InvalidDataException("invalid input binding");
        return new(kind,code,modifiers);
    }

    private static void WriteInputBinding(Writer w, InputBinding v)
    {
        w.Int(v.Kind);
        w.Int(v.Code);
        w.Int(v.Modifiers);
    }

    private static FileDialogRecord ReadFileDialogRecord(Reader r)
    {
        return new(
            r.String(),
            r.Int(),
            r.Int(),
            r.Bool(),
            r.Array(static x => x.String()));
    }

    private static void WriteFileDialogRecord(Writer w, FileDialogRecord v)
    {
        w.String(v.Title);
        w.Int(v.Mode);
        w.Int(v.Access);
        w.Bool(v.Native);
        w.Array(v.Filters, static (x, item) => x.String(item));
    }

    private static TextureButtonRecord ReadTextureButtonRecord(Reader r)
    {
        return new(
            r.NullableString(),
            r.NullableString(),
            r.NullableString(),
            r.NullableString(),
            r.NullableString(),
            r.Int(),
            r.Bool(),
            r.Bool(),
            r.Bool());
    }

    private static void WriteTextureButtonRecord(Writer w, TextureButtonRecord v)
    {
        w.NullableString(v.Normal);
        w.NullableString(v.Pressed);
        w.NullableString(v.Hover);
        w.NullableString(v.Disabled);
        w.NullableString(v.Focused);
        w.Int(v.Stretch);
        w.Bool(v.IgnoreSize);
        w.Bool(v.FlipH);
        w.Bool(v.FlipV);
    }

    private static RichTextRecord ReadRichTextRecord(Reader r)
    {
        uint mask = r.Mask(2);
        return new(
            r.String(),
            r.Bool(),
            r.Bool(),
            r.Bool(),
            r.Bool(),
            r.Int(),
            r.Bool(),
            r.Int(),
            r.Int(),
            (mask & (1u << 0)) != 0 ? r.Int() : 0,
            (mask & (1u << 1)) != 0 ? ReadTextFit(r) : null);
    }

    private static void WriteRichTextRecord(Writer w, RichTextRecord v)
    {
        uint mask = 0;
        if (v.Alignment != 0) mask |= 1u << 0;
        if (v.FontFit is not null) mask |= 1u << 1;
        w.UInt(mask);
        w.String(v.Text);
        w.Bool(v.Bbcode);
        w.Bool(v.Fit);
        w.Bool(v.Scroll);
        w.Bool(v.Follow);
        w.Int(v.Wrap);
        w.Bool(v.Selectable);
        w.Int(v.Characters);
        w.Int(v.VisibleBehavior);
        if ((mask & (1u << 0)) != 0) w.Int(v.Alignment);
        if ((mask & (1u << 1)) != 0) WriteTextFit(w, v.FontFit!);
    }

    private static TextFitRecord ReadTextFit(Reader r)=>new(r.Bool(),r.Int(),r.Int());

    private static void WriteTextFit(Writer w,TextFitRecord v)
    {
        w.Bool(v.Enabled);
        w.Int(v.Minimum);
        w.Int(v.Maximum);
    }

    private static LabelSettingsRecord ReadLabelSettingsRecord(Reader r)
    {
        return new(
            r.NullableString(),
            r.NullableString(),
            r.Int(),
            r.Float(),
            r.Array(static x => x.Float()),
            r.Int(),
            r.Array(static x => x.Float()),
            r.Int(),
            r.Float(),
            r.Float(),
            r.Array(static x => x.Float()));
    }

    private static void WriteLabelSettingsRecord(Writer w, LabelSettingsRecord v)
    {
        w.NullableString(v.Font);
        w.NullableString(v.Path);
        w.Int(v.Size);
        w.Float(v.Spacing);
        w.Array(v.Color, static (x, item) => x.Float(item));
        w.Int(v.Outline);
        w.Array(v.OutlineColor, static (x, item) => x.Float(item));
        w.Int(v.Shadow);
        w.Float(v.ShadowX);
        w.Float(v.ShadowY);
        w.Array(v.ShadowColor, static (x, item) => x.Float(item));
    }

    private static ThemeRecord ReadThemeRecord(Reader r)
    {
        uint mask = r.Mask(1);
        return new(
            r.NullableString(),
            r.NullableString(),
            r.Int(),
            r.Array(ReadThemeItem),
            (mask & (1u << 0)) != 0 ? r.Array(ReadThemeVariationRecord) : null);
    }

    private static void WriteThemeRecord(Writer w, ThemeRecord v)
    {
        uint mask = 0;
        if (v.Variations is not null) mask |= 1u << 0;
        w.UInt(mask);
        w.NullableString(v.DefaultFont);
        w.NullableString(v.FontPath);
        w.Int(v.DefaultSize);
        w.Array(v.Items, WriteThemeItem);
        if ((mask & (1u << 0)) != 0) w.Array(v.Variations!, WriteThemeVariationRecord);
    }

    private static ThemeVariationRecord ReadThemeVariationRecord(Reader r)
    {
        return new(
            r.String(),
            r.String());
    }

    private static void WriteThemeVariationRecord(Writer w, ThemeVariationRecord v)
    {
        w.String(v.Name);
        w.String(v.Base);
    }

    private static ThemeItem ReadThemeItem(Reader r)
    {
        uint mask = r.Mask(5);
        return new(
            r.String(),
            r.String(),
            r.String(),
            (mask & (1u << 0)) != 0 ? r.Int() : 0,
            (mask & (1u << 1)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 2)) != 0 ? r.String() : null,
            (mask & (1u << 3)) != 0 ? r.String() : null,
            (mask & (1u << 4)) != 0 ? ReadStyleRecord(r) : null);
    }

    private static void WriteThemeItem(Writer w, ThemeItem v)
    {
        uint mask = 0;
        if (v.Number != 0) mask |= 1u << 0;
        if (v.Color is not null) mask |= 1u << 1;
        if (v.Asset is not null) mask |= 1u << 2;
        if (v.Path is not null) mask |= 1u << 3;
        if (v.Style is not null) mask |= 1u << 4;
        w.UInt(mask);
        w.String(v.Type);
        w.String(v.Name);
        w.String(v.Kind);
        if ((mask & (1u << 0)) != 0) w.Int(v.Number);
        if ((mask & (1u << 1)) != 0) w.Array(v.Color!, static (x, item) => x.Float(item));
        if ((mask & (1u << 2)) != 0) w.String(v.Asset!);
        if ((mask & (1u << 3)) != 0) w.String(v.Path!);
        if ((mask & (1u << 4)) != 0) WriteStyleRecord(w, v.Style!);
    }

    private static StyleRecord ReadStyleRecord(Reader r)
    {
        uint mask = r.Mask(17);
        return new(
            r.String(),
            r.Array(static x => x.Float()),
            (mask & (1u << 0)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 1)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 2)) != 0 ? r.Array(static x => x.Int()) : null,
            (mask & (1u << 3)) != 0 ? r.Array(static x => x.Int()) : null,
            (mask & (1u << 4)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 5)) == 0,
            (mask & (1u << 6)) != 0 ? r.String() : null,
            (mask & (1u << 7)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 8)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 9)) != 0 ? r.Int() : 0,
            (mask & (1u << 10)) != 0 ? r.Int() : 0,
            (mask & (1u << 11)) != 0 ? r.Int() : 0,
            (mask & (1u << 12)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 13)) != 0 ? r.Array(static x => x.Float()) : null,
            (mask & (1u << 14)) == 0,
            (mask & (1u << 15)) != 0 ? r.Float() : 1,
            (mask & (1u << 16)) != 0 ? r.Int() : 8);
    }

    private static void WriteStyleRecord(Writer w, StyleRecord v)
    {
        uint mask = 0;
        if (v.Color is not null) mask |= 1u << 0;
        if (v.Border is not null) mask |= 1u << 1;
        if (v.Widths is not null) mask |= 1u << 2;
        if (v.Corners is not null) mask |= 1u << 3;
        if (v.Expand is not null) mask |= 1u << 4;
        if (v.Center != true) mask |= 1u << 5;
        if (v.Texture is not null) mask |= 1u << 6;
        if (v.Region is not null) mask |= 1u << 7;
        if (v.TextureMargins is not null) mask |= 1u << 8;
        if (v.H != 0) mask |= 1u << 9;
        if (v.V != 0) mask |= 1u << 10;
        if (v.ShadowSize != 0) mask |= 1u << 11;
        if (v.ShadowColor is not null) mask |= 1u << 12;
        if (v.ShadowOffset is not null) mask |= 1u << 13;
        if (v.AntiAliasing != true) mask |= 1u << 14;
        if (v.AntiAliasingSize != 1) mask |= 1u << 15;
        if (v.CornerDetail != 8) mask |= 1u << 16;
        w.UInt(mask);
        w.String(v.Kind);
        w.Array(v.Margins, static (x, item) => x.Float(item));
        if ((mask & (1u << 0)) != 0) w.Array(v.Color!, static (x, item) => x.Float(item));
        if ((mask & (1u << 1)) != 0) w.Array(v.Border!, static (x, item) => x.Float(item));
        if ((mask & (1u << 2)) != 0) w.Array(v.Widths!, static (x, item) => x.Int(item));
        if ((mask & (1u << 3)) != 0) w.Array(v.Corners!, static (x, item) => x.Int(item));
        if ((mask & (1u << 4)) != 0) w.Array(v.Expand!, static (x, item) => x.Float(item));
        if ((mask & (1u << 6)) != 0) w.String(v.Texture!);
        if ((mask & (1u << 7)) != 0) w.Array(v.Region!, static (x, item) => x.Float(item));
        if ((mask & (1u << 8)) != 0) w.Array(v.TextureMargins!, static (x, item) => x.Float(item));
        if ((mask & (1u << 9)) != 0) w.Int(v.H);
        if ((mask & (1u << 10)) != 0) w.Int(v.V);
        if ((mask & (1u << 11)) != 0) w.Int(v.ShadowSize);
        if ((mask & (1u << 12)) != 0) w.Array(v.ShadowColor!, static (x, item) => x.Float(item));
        if ((mask & (1u << 13)) != 0) w.Array(v.ShadowOffset!, static (x, item) => x.Float(item));
        if ((mask & (1u << 15)) != 0) w.Float(v.AntiAliasingSize);
        if ((mask & (1u << 16)) != 0) w.Int(v.CornerDetail);
    }

    private static SceneConnection ReadSceneConnection(Reader r)
    {
        int target = r.Int();
        uint signal = r.UInt();
        if (signal > (uint)SceneSignal.Timeout) throw new InvalidDataException("unknown authored scene signal");
        return new(target,(SceneSignal)signal,r.String());
    }

    private static PressedConnection ReadPressedConnection(Reader r)
    {
        return new(
            r.Int(),
            r.String());
    }

    private static void WritePressedConnection(Writer w, PressedConnection v)
    {
        w.Int(v.Target);
        w.String(v.Method);
    }

    private static LineEditRecord ReadLineEditRecord(Reader r)
    {
        return new(
            r.String(),
            r.String(),
            r.Bool(),
            r.Bool(),
            r.Int(),
            r.Bool(),
            r.Bool(),
            r.Int(),
            r.Bool());
    }

    private static void WriteLineEditRecord(Writer w, LineEditRecord v)
    {
        w.String(v.Text);
        w.String(v.Placeholder);
        w.Bool(v.Editable);
        w.Bool(v.SelectAll);
        w.Int(v.MaxLength);
        w.Bool(v.ContextMenu);
        w.Bool(v.Clear);
        w.Int(v.Alignment);
        w.Bool(v.KeepEditing);
    }

    private static SpinRecord ReadSpinRecord(Reader r)
    {
        return new(
            r.String(),
            r.String(),
            r.Bool(),
            r.Bool(),
            r.Bool(),
            r.Double(),
            r.Int(),
            r.Int());
    }

    private static void WriteSpinRecord(Writer w, SpinRecord v)
    {
        w.String(v.Format);
        w.String(v.PluralFormat);
        w.Bool(v.Editable);
        w.Bool(v.SelectAll);
        w.Bool(v.Update);
        w.Double(v.Arrow);
        w.Int(v.Alignment);
        w.Int(v.FormatAutoTranslateMode);
    }

    private static TreeRecord ReadTreeRecord(Reader r)
    {
        return new(
            r.Int(),
            r.Bool(),
            r.Bool(),
            r.Int());
    }

    private static void WriteTreeRecord(Writer w, TreeRecord v)
    {
        w.Int(v.Columns);
        w.Bool(v.HideRoot);
        w.Bool(v.ColumnTitles);
        w.Int(v.SelectMode);
    }

    private static TabRecord ReadTabRecord(Reader r)
    {
        uint mask = r.Mask(2);
        return new(
            r.Int(),
            r.Bool(),
            r.Bool(),
            r.Array(static x => x.String()),
            r.Array(static x => x.Bool()),
            (mask & (1u << 0)) != 0 ? r.Array(static x => x.Bool()) : null,
            (mask & (1u << 1)) != 0 ? r.Int() : 0);
    }

    private static void WriteTabRecord(Writer w, TabRecord v)
    {
        uint mask = 0;
        if (v.Hidden is not null) mask |= 1u << 0;
        if (v.Position != 0) mask |= 1u << 1;
        w.UInt(mask);
        w.Int(v.Current);
        w.Bool(v.Visible);
        w.Bool(v.HiddenForMinimum);
        w.Array(v.Titles, static (x, item) => x.String(item));
        w.Array(v.Disabled, static (x, item) => x.Bool(item));
        if ((mask & (1u << 0)) != 0) w.Array(v.Hidden!, static (x, item) => x.Bool(item));
        if ((mask & (1u << 1)) != 0) w.Int(v.Position);
    }

    private static OptionRecord ReadOptionRecord(Reader r)
    {
        return new(
            r.Int(),
            r.Bool(),
            r.Bool(),
            r.Array(ReadOptionItem));
    }

    private static void WriteOptionRecord(Writer w, OptionRecord v)
    {
        w.Int(v.Selected);
        w.Bool(v.AllowReselect);
        w.Bool(v.Fit);
        w.Array(v.Items, WriteOptionItem);
    }

    private static OptionItem ReadOptionItem(Reader r)
    {
        uint mask = r.Mask(1);
        return new(
            r.String(),
            r.Int(),
            r.Bool(),
            r.Bool(),
            (mask & (1u << 0)) != 0 ? r.String() : null);
    }

    private static void WriteOptionItem(Writer w, OptionItem v)
    {
        uint mask = 0;
        if (v.Icon is not null) mask |= 1u << 0;
        w.UInt(mask);
        w.String(v.Text);
        w.Int(v.Id);
        w.Bool(v.Disabled);
        w.Bool(v.Separator);
        if ((mask & (1u << 0)) != 0) w.String(v.Icon!);
    }

    private static AnimationLibraryRecord ReadAnimationLibraryRecord(Reader r)
    {
        return new(
            r.Array(ReadTrackClipRecord));
    }

    private static void WriteAnimationLibraryRecord(Writer w, AnimationLibraryRecord v)
    {
        w.Array(v.Clips, WriteTrackClipRecord);
    }

    private static AnimationLibraryBinding ReadAnimationLibraryBinding(Reader r)
    {
        return new(
            r.String(),
            r.NullableString(),
            r.Bool() ? ReadAnimationLibraryRecord(r) : null);
    }

    private static void WriteAnimationLibraryBinding(Writer w, AnimationLibraryBinding v)
    {
        w.String(v.Name);
        w.NullableString(v.Path);
        w.Bool(v.Inline is not null);
        if (v.Inline is not null) WriteAnimationLibraryRecord(w, v.Inline);
    }

    private static AnimationTreeRecord ReadAnimationTreeRecord(Reader r)
    {
        uint mask = r.Mask(4);
        return new(
            r.String(),
            r.String(),
            r.Bool(),
            r.Int(),
            r.Array(ReadAnimationStateRecord),
            r.Array(ReadAnimationTransitionRecord),
            (mask & (1u << 0)) != 0 ? r.Float() : 0,
            (mask & (1u << 1)) != 0 ? r.Float() : 0,
            (mask & (1u << 2)) != 0 ? r.Float() : 0,
            (mask & (1u << 3)) != 0 ? r.Float() : 0);
    }

    private static void WriteAnimationTreeRecord(Writer w, AnimationTreeRecord v)
    {
        uint mask = 0;
        if (BitConverter.SingleToInt32Bits(v.StartX) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 0;
        if (BitConverter.SingleToInt32Bits(v.StartY) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 1;
        if (BitConverter.SingleToInt32Bits(v.EndX) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 2;
        if (BitConverter.SingleToInt32Bits(v.EndY) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 3;
        w.UInt(mask);
        w.String(v.Root);
        w.String(v.Player);
        w.Bool(v.Active);
        w.Int(v.Process);
        w.Array(v.States, WriteAnimationStateRecord);
        w.Array(v.Transitions, WriteAnimationTransitionRecord);
        if ((mask & (1u << 0)) != 0) w.Float(v.StartX);
        if ((mask & (1u << 1)) != 0) w.Float(v.StartY);
        if ((mask & (1u << 2)) != 0) w.Float(v.EndX);
        if ((mask & (1u << 3)) != 0) w.Float(v.EndY);
    }

    private static AnimationStateRecord ReadAnimationStateRecord(Reader r)
    {
        uint mask = r.Mask(2);
        return new(
            r.String(),
            r.String(),
            (mask & (1u << 0)) != 0 ? r.Float() : 0,
            (mask & (1u << 1)) != 0 ? r.Float() : 0);
    }

    private static void WriteAnimationStateRecord(Writer w, AnimationStateRecord v)
    {
        uint mask = 0;
        if (BitConverter.SingleToInt32Bits(v.X) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 0;
        if (BitConverter.SingleToInt32Bits(v.Y) != BitConverter.SingleToInt32Bits(0f)) mask |= 1u << 1;
        w.UInt(mask);
        w.String(v.Name);
        w.String(v.Clip);
        if ((mask & (1u << 0)) != 0) w.Float(v.X);
        if ((mask & (1u << 1)) != 0) w.Float(v.Y);
    }

    private static AnimationTransitionRecord ReadAnimationTransitionRecord(Reader r)
    {
        return new(
            r.String(),
            r.String(),
            r.Int(),
            r.Int(),
            r.Bool(),
            r.Int());
    }

    private static void WriteAnimationTransitionRecord(Writer w, AnimationTransitionRecord v)
    {
        w.String(v.From);
        w.String(v.To);
        w.Int(v.Switch);
        w.Int(v.Advance);
        w.Bool(v.Reset);
        w.Int(v.Priority);
    }

}
