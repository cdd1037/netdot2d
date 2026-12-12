using Godot;

internal static partial class UnitChecks
{
    private static void AtlasImageReadback()
    {
        using var source=Image.CreateFromData(3,2,false,Image.Format.La8,[1,11,2,12,3,13,4,14,5,15,6,16]);
        using var texture=ImageTexture.CreateFromImage(source);
        using var empty=new AtlasTexture();
        Check(empty.GetImage() is null,"missing atlas has no image");

        using var atlas=new AtlasTexture{Atlas=texture,Region=new(-1,0,3.8f,2),Margin=new(1,1,2,2)};
        using var crop=atlas.GetImage();
        Check(crop is not null,"atlas image readback returns an image");
        Check(crop!.GetWidth()==3&&crop.GetHeight()==2&&crop.GetFormat()==Image.Format.La8&&
            crop.GetData().AsSpan().SequenceEqual(new byte[]{0,0,1,11,2,12,0,0,4,14,5,15}),
            "atlas image uses floored region size, zero fill outside bounds, and no draw margin");

        using var nested=new AtlasTexture{Atlas=atlas,Region=new(1,1,0,1)};
        using var row=nested.GetImage();
        Check(row is not null&&row.GetData().AsSpan().SequenceEqual(new byte[]{4,14,5,15,0,0,0,0,0,0}),
            "nested atlas crops the parent image; zero width uses the parent atlas logical width");
        using var outside=new AtlasTexture{Atlas=texture,Region=new(10,10,1,1)};
        using var zero=outside.GetImage();
        Check(zero is not null&&zero.GetData().AsSpan().SequenceEqual(new byte[]{0,0}),"disjoint atlas region produces a zero-filled image");
        crop.SetPixel(1,0,Colors.White);
        using var fresh=atlas.GetImage();
        Check(fresh!.GetData()[2]==1,"atlas readback is an independent snapshot");
        Console.WriteLine("PASS atlas image readback, margins, and nested cropping");
    }

    private static void ConfigurationAndPixels()
    {
        Check(Colors.Gray==Color.Color8(190,190,190)&&Colors.WebGray==Color.Color8(128,128,128),
            "Godot Gray and WebGray are distinct named colors");
        var folder=Directory.CreateTempSubdirectory("netdot-config-");
        try
        {
            ProjectSettings.ConfigurePaths(folder.FullName,"fixture");
            using var config=new ConfigFile();
            Check(config.Load(Path.Combine(folder.FullName,"missing.cfg"))==Error.FileNotFound,"missing config path");
            Check(config.Parse("""
                ; Godot text configuration
                [display]
                skin=3
                scale=1.0
                sound=true
                directory="目录; \"quote\" \\folder"
                "equals=key"=Vector2i(-61, 42)
                position=Vector2(3.5, -0.25)
                """)==Error.Ok,"load Godot configuration");
            Check(config.GetValue("display","skin").AsInt32()==3&&
                config.GetValue("display","scale").VariantType==Variant.Type.Float&&
                config.GetValue("display","sound").AsBool()&&
                config.GetValue("display","directory").AsString()=="目录; \"quote\" \\folder"&&
                config.GetValue("display","equals=key").AsVector2I()==new Vector2I(-61,42)&&
                config.GetValue("display","position").AsVector2()==new Vector2(3.5f,-.25f),"typed config values");
            Check(config.Parse("[display]\nskin=4\nunsupported=Array([])")==Error.ParseError&&
                config.GetValue("display","skin").AsInt32()==3,"failed parse is atomic");
            Check(config.Parse("""
                [display]
                skin=4
                broken="\uD800"
                """)==Error.ParseError&&config.GetValue("display","skin").AsInt32()==3,
                "an invalid escaped surrogate returns a parse error without changing existing settings");
            config.SetValue("display","sound",default);
            config.SetValue("window","size",new Vector2I(640,460));
            Check(config.GetValue("display","sound",true).AsBool()&&!config.HasSectionKey("display","sound"),"remove key and fallback");
            var target=Path.Combine(folder.FullName,"settings.cfg");
            Check(config.Save("res://cannot-write.cfg")==Error.FileNoPermission&&config.Save(target)==Error.Ok,"safe config save");
            var saved=File.ReadAllBytes(target);
            config.SetValue("window","invalid",new Vector2(float.NaN,float.PositiveInfinity));
            Check(config.Save(target)==Error.InvalidParameter&&saved.AsSpan().SequenceEqual(File.ReadAllBytes(target)),
                "an unreadable vector is rejected before replacing a valid saved configuration");
            config.SetValue("window","invalid",default);
            using var fresh=new ConfigFile();
            fresh.SetValue("window","remember",true);
            Check(fresh.Load("res://settings.cfg")==Error.Ok&&fresh.GetValue("window","size").AsVector2I()==new Vector2I(640,460)&&
                fresh.GetValue("window","remember").AsBool()&&fresh.GetValue("display","equals=key").AsVector2I()==new Vector2I(-61,42),"config merge and round trip");
            var path=Path.Combine(folder.FullName,"tone.wav");
            using(var writer=new BinaryWriter(File.Create(path)))
            {
                writer.Write("RIFF"u8);writer.Write(40);writer.Write("WAVEfmt "u8);
                writer.Write(16);writer.Write((ushort)1);writer.Write((ushort)1);
                writer.Write(8000);writer.Write(16000);writer.Write((ushort)2);writer.Write((ushort)16);
                writer.Write("data"u8);writer.Write(4);writer.Write(0);
            }
            using var wav=AudioStreamWav.LoadFromFile(path);
            using var loop=wav.Duplicate();
            loop.LoopMode=AudioStreamWav.LoopModeEnum.Forward;loop.LoopEnd=1;
            Check(wav.MixRate==8000&&wav.GetLength()==.00025&&wav.LoopMode==AudioStreamWav.LoopModeEnum.Disabled&&
                wav.LoopEnd==2&&loop.Loop&&loop.LoopEnd==1,"WAV loop settings stay local to the duplicate");
            var path8=Path.Combine(folder.FullName,"pcm8.wav");
            using(var writer=new BinaryWriter(File.Create(path8)))
            {
                // An odd data length is valid for PCM8 mono. The final byte is RIFF padding.
                writer.Write("RIFF"u8);writer.Write(42);writer.Write("WAVEfmt "u8);
                writer.Write(16);writer.Write((ushort)1);writer.Write((ushort)1);
                writer.Write(8000);writer.Write(8000);writer.Write((ushort)1);writer.Write((ushort)8);
                writer.Write("data"u8);writer.Write(5);writer.Write(new byte[]{0,64,128,192,255,0});
            }
            var opts=new Godot.Collections.Dictionary
            {
                ["edit/loop_mode"]=2,["edit/loop_begin"]=1,["edit/loop_end"]=4
            };
            using var pcm8=AudioStreamWav.LoadFromFile(path8,opts);
            Check(pcm8.GetRuntimePayload()!.SequenceEqual(new byte[]{0,128,0,192,0,0,0,64,0,127})&&
                pcm8.GetLength()==5d/8000&&pcm8.Loop&&pcm8.LoopBegin==1&&pcm8.LoopEnd==4,
                "PCM8 widens without including pad bytes or moving loop points");
            Console.WriteLine("PASS WAV PCM8 widening and frame-based loop points");
            Console.WriteLine("PASS Godot scalar config, signed window coordinates, quoted keys, merge and atomic errors");
        }
        finally
        {
            folder.Delete(recursive:true);
        }

        using var image=Image.CreateEmpty(2,2,false,Image.Format.Rgba8);
        image.SetPixel(0,0,Color.Color8(3,80,252,49));
        image.SetPixelv(new(1,1),new Color(1,0,0,1));
        Check(image.GetPixelv(new(0,0))==Color.Color8(3,80,252,49),"RGBA round trip");
        using var copy=image.Duplicate();
        copy.FlipY();
        Check(copy.GetPixel(0,1)==image.GetPixel(0,0)&&copy.GetPixel(1,0)==image.GetPixel(1,1),"copy and vertical flip");
        using var texture=ImageTexture.CreateFromImage(copy);
        using var read=texture.GetImage()!;
        read.SetPixel(0,1,Colors.White);
        using var readAgain=texture.GetImage()!;
        Check(readAgain.GetPixel(0,1)==image.GetPixel(0,0),"texture image is an isolated copy");
        using var luma=Image.CreateEmpty(1,1,false,Image.Format.La8);
        luma.SetPixel(0,0,Color.Color8(5,64,23,128));
        Check(luma.GetPixel(0,0)==Color.Color8(64,64,64,128),"LA8 uses HSV value and alpha");
        using var grayTexture=ImageTexture.CreateFromImage(luma);
        using var grayImage=grayTexture.GetImage()!;
        Check(grayImage.GetFormat()==Image.Format.La8&&grayImage.GetPixel(0,0)==luma.GetPixel(0,0),"texture snapshot preserves LA8 encoding");
        Console.WriteLine("PASS pixel reads, writes, copy, flip and CPU texture snapshots");
    }
}
