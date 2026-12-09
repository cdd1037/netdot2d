using Godot;
using NetDot2D.Pack;
using NetDot2D.Runtime;

if(args is ["--help" or "-h"] or ["capture","--help" or "-h"])
{
    Console.WriteLine(args.Length==1?LaunchOptions.Help:LaunchOptions.CaptureHelp);
    return 0;
}
string? bundledPack=null;
#if NETDOT2D_BOUND_GAME
var siblingPack=Path.Combine(AppContext.BaseDirectory,"pack");
if(File.Exists(Path.Combine(siblingPack,PackBinary.SceneFileName)))bundledPack=siblingPack;
#endif
LaunchOptions launch;
try { launch=LaunchOptions.Parse(args,bundledPack); }
catch(ArgumentException e){Console.Error.WriteLine(e.Message);return 2;}

OS.ConfigureArgs([],launch.GameArgs);
try
{
    string dir=Path.GetFullPath(launch.Pack);
    using var packedScene=File.OpenRead(Path.Combine(dir,PackBinary.SceneFileName));
    var pack=PackBinary.ReadScene(packedScene);
    if(pack.Version!=ScenePack.CurrentVersion || pack.Nodes.Length==0 || pack.Width is <1 or >4096 || pack.Height is <1 or >4096)
        throw new InvalidDataException("unsupported pack or viewport");
    using var frames=new FrameContext();
    using var run=new PlayerHost(pack,dir,launch.Capture is null,frames);
    if(launch.Capture is not {} capture)run.Run();
    else
    {
        string output=Path.GetFullPath(capture.Output);
        if(capture.Sizes.Length==0)
            run.RunCapture(output,capture.Audio is null?null:Path.GetFullPath(capture.Audio),capture.Probe);
        else
            for(int i=0;i<capture.Sizes.Length;i++)
            {
                var size=capture.Sizes[i];
                run.Resize(size.X,size.Y);
                run.Capture(capture.Sizes.Length==1?output:$"{output}.{i+1}.ppm");
            }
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
