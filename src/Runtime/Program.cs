using Godot;
using System.Reflection;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

public static class Player
{
    private static int Main(string[] args) => Run(args);

    /// <summary>Runs a game from an exported resource pack using the given generated C# bindings.</summary>
    public static int Run(string[] args,Func<ScriptBinding,Node>? bindScript=null)
        =>RunWithNodeProfile(args,SceneBinder.FullNodeProfile,bindScript);

    /// <summary>Runs using a game-provided packed-node profile, with no fallback to the full registry.</summary>
    public static int RunWithNodeProfile(string[] args,PackedNodeProfile nodes,Func<ScriptBinding,Node>? bindScript=null)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if(args is ["--help" or "-h"] or ["capture","--help" or "-h"])
        {
            Console.WriteLine(args.Length==1?LaunchOptions.Help:LaunchOptions.CaptureHelp);
            return 0;
        }
        var entryAssembly = Assembly.GetEntryAssembly();
        bool hasEmbeddedPack;
        using(var resource = entryAssembly?.GetManifestResourceStream(PackArchive.ResourceName))
            hasEmbeddedPack = resource is not null;
        LaunchOptions launch;
        try { launch=LaunchOptions.Parse(args,AppContext.BaseDirectory,hasEmbeddedPack); }
        catch(ArgumentException e){Console.Error.WriteLine(e.Message);return 2;}

        OS.ConfigureArgs([],launch.GameArgs);
        if (OperatingSystem.IsMacOS() && string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("SDL_VULKAN_LIBRARY")))
        {
            var bundledVulkan = Path.Combine(AppContext.BaseDirectory, "libMoltenVK.dylib");
            if (File.Exists(bundledVulkan)) System.Environment.SetEnvironmentVariable("SDL_VULKAN_LIBRARY", bundledVulkan);
        }
        try
        {
            var files = launch.Pack == LaunchOptions.EmbeddedPack
                ? new PackFiles(() => entryAssembly!.GetManifestResourceStream(PackArchive.ResourceName)
                    ?? throw new FileNotFoundException("Embedded NetDot2D resource archive"))
                : new PackFiles(launch.Pack);
            ScenePack pack;
            using(var packedScene=files.Open(PackBinary.SceneFileName))pack=PackBinary.ReadScene(packedScene);
            if(pack.Version!=ScenePack.CurrentVersion || pack.Nodes.Length==0 || pack.Width is <1 or >4096 || pack.Height is <1 or >4096)
                throw new InvalidDataException("unsupported pack or viewport");
#if NETDOT2D_PREBUILT_NATIVE
            BridgeContract.RequireFull();
#endif
            using var frames=new FrameContext();
            var run = new PlayerHost(pack, files, launch.Capture is null, frames, nodes, bindScript);
            Exception? primary = null;
            try { return Execute(run, launch); }
            catch (Exception failure) { primary = failure; throw; }
            finally { ResourceCleanup.Dispose(run, primary); }
        }
        catch(Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or KeyNotFoundException or NotSupportedException)
        {
            Console.Error.WriteLine(e.Message);
            if(e.Data[ResourceCleanup.FailuresKey] is List<Exception> failures)
                foreach(var failure in failures)Console.Error.WriteLine($"Cleanup also failed: {failure.Message}");
            return 1;
        }
    }

    private static int Execute(PlayerHost run, LaunchOptions launch)
    {
        if(launch.Capture is not {} capture)run.Run();
        else
        {
            string output=Path.GetFullPath(capture.Output);
            if(capture.Sizes.Length==0)
                run.RunCapture(output,capture.Audio is null?null:Path.GetFullPath(capture.Audio),capture.ProbeScenes);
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
}
