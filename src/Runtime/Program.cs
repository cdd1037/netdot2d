using Godot;
using NetDot2D.Pack;
using NetDot2D.Runtime;

int split=Array.IndexOf(args,"--");
OS.ConfigureArgs([],split>=0?args[(split+1)..]:[]);
if(split>=0)args=args[..split];
#if NETDOT2D_BOUND_GAME
if(args.Length==0)
{
    string siblingPack=Path.Combine(AppContext.BaseDirectory,"pack");
    if(File.Exists(Path.Combine(siblingPack,PackBinary.SceneFileName)))args=[siblingPack];
}
#endif
if(args.Length is <1 or >4){Console.Error.WriteLine("Usage: netdot2d PACK_DIR [OUTPUT_PPM [--ui|--text|--scenes|--size=WxH|MIX_F32] [MIX_F32]] [-- GAME_ARGS]");return 2;}
try
{
    string dir=Path.GetFullPath(args[0]);
    using var packedScene=File.OpenRead(Path.Combine(dir,PackBinary.SceneFileName));
    var pack=PackBinary.ReadScene(packedScene);
    if(pack.Version!=ScenePack.CurrentVersion || pack.Nodes.Length==0 || pack.Width is <1 or >4096 || pack.Height is <1 or >4096)
        throw new InvalidDataException("unsupported pack or viewport");
    string? capture=args.Length>=2?Path.GetFullPath(args[1]):null;
    using var frames=new FrameContext();
    using var run=new PlayerHost(pack,dir,capture is null,frames);
    string? mode=args.Length>=3?args[2]:null;
    if(mode?.StartsWith("--size=",StringComparison.Ordinal)==true)
    {
        if(args.Length!=3)throw new ArgumentException("--size expects a capture path and sizes");
        var sizes=mode[7..].Split(',');
        for(int i=0;i<sizes.Length;i++)
        {
            var parts=sizes[i].Split('x');
            if(parts.Length!=2||!int.TryParse(parts[0],out int width)||!int.TryParse(parts[1],out int height)||
                width is <1 or >4096||height is <1 or >4096)
                throw new ArgumentException("--size expects WIDTHxHEIGHT within 1–4096");
            run.Resize(width,height);
            run.Capture(sizes.Length==1?capture!:$"{capture}.{i+1}.ppm");
        }
        return run.ExitCode;
    }
    if(capture is null)run.Run();
    else
    {
        var probe=mode switch
        {
            "--ui"=>CaptureProbe.Ui,
            "--text"=>CaptureProbe.Text,
            "--scenes"=>CaptureProbe.Scenes,
            _=>CaptureProbe.Default
        };
        string? audio=args.Length==4?args[3]:probe==CaptureProbe.Default?mode:null;
        run.RunCapture(capture,audio is null?null:Path.GetFullPath(audio),probe);
    }
    return run.ExitCode;
}
catch(Exception e) when (e is IOException or ArgumentException or InvalidDataException or KeyNotFoundException)
{
    Console.Error.WriteLine(e.Message);
    if(e.Data[ResourceCleanup.FailuresKey] is List<Exception> failures)
        foreach(var failure in failures)Console.Error.WriteLine($"Cleanup also failed: {failure.Message}");
    return 1;
}
