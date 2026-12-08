using Godot;
using NetDot2D.Pack;
using NetDot2D.Runtime;
using System.Text.Json;

int split=Array.IndexOf(args,"--");
OS.ConfigureArgs([],split>=0?args[(split+1)..]:[]);
if(split>=0)args=args[..split];
if(args.Length is <1 or >4){Console.Error.WriteLine("Usage: netdot2d PACK_DIR [OUTPUT_PPM [--ui|--text|--scenes|--size=WxH|MIX_F32] [MIX_F32]] [-- GAME_ARGS]");return 2;}
try
{
    string dir=Path.GetFullPath(args[0]);
    var pack=JsonSerializer.Deserialize(File.ReadAllBytes(Path.Combine(dir,"scene.json")),PackJson.Default.ScenePack)
        ??throw new InvalidDataException("empty pack");
    if(pack.Version!=7 || pack.Nodes.Length==0 || pack.Width is <1 or >4096 || pack.Height is <1 or >4096)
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
    run.Run(capture,args.Length==4?Path.GetFullPath(args[3]):mode is not (null or "--ui" or "--text" or "--scenes")?Path.GetFullPath(mode):null,mode=="--ui",mode=="--text",mode=="--scenes");
    return run.ExitCode;
}
catch(Exception e) when (e is IOException or ArgumentException or InvalidDataException or JsonException or KeyNotFoundException)
{
    Console.Error.WriteLine(e.Message);
    if(e.Data[ResourceCleanup.FailuresKey] is List<Exception> failures)
        foreach(var failure in failures)Console.Error.WriteLine($"Cleanup also failed: {failure.Message}");
    return 1;
}
