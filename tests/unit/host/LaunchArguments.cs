using Godot;
using NetDot2D.Runtime;

internal static partial class UnitChecks
{
    private static void LaunchArguments()
    {
        var app=Directory.CreateTempSubdirectory();
        try
        {
            var directory=Directory.CreateDirectory(Path.Combine(app.FullName,"pack")).FullName;
            try { _=LaunchOptions.Parse([],app.FullName); throw new InvalidOperationException("Empty pack/ should not be used"); }
            catch(ArgumentException) { }
            File.WriteAllText(Path.Combine(directory,"scene.ndb"),"directory");
            Check(LaunchOptions.Parse([],app.FullName).Pack==directory,"fall back to the unpacked sibling directory");

            var archive=Path.Combine(app.FullName,"pack.ndpack");
            File.WriteAllText(archive,"intentionally invalid: discovery must not silently fall back");
            var live=LaunchOptions.Parse(["--","--game-flag","save slot"],app.FullName);
            Check(live.Pack==archive&&live.Capture is null&&live.GameArgs.SequenceEqual(new[]{"--game-flag","save slot"}),
                "prefer the bundled archive and preserve game arguments");
            live=LaunchOptions.Parse(["custom pack"],app.FullName);
            Check(live.Pack=="custom pack"&&live.Capture is null,"explicit pack overrides bundled one");
            var frame=LaunchOptions.Parse(["capture","frame.ppm","--size","800x600","--","test level"],app.FullName);
            Check(frame.Pack==archive && frame.Capture is { Output:"frame.ppm", Sizes:[{X:800,Y:600}] } &&
                frame.GameArgs is ["test level"],"capture uses the adjacent archive and forwards arguments");
            frame=LaunchOptions.Parse(["capture","frame.ppm"],app.FullName,hasEmbeddedPack:true);
            Check(frame.Pack==LaunchOptions.EmbeddedPack,"capture uses embedded resources before the adjacent archive");
            frame=LaunchOptions.Parse(["capture","override","frame.ppm"],app.FullName,hasEmbeddedPack:true);
            Check(frame.Pack=="override","explicit capture pack overrides embedded resources");
        }
        finally { app.Delete(recursive:true); }

        var capture=LaunchOptions.Parse(["capture","pack","out.ppm","--audio","mix.f32","--probe","scenes","--","--audio"],null);
        Check(capture.Capture is {Output:"out.ppm",Audio:"mix.f32",ProbeScenes:true}&&capture.GameArgs is ["--audio"],
            "capture options stay separate from game arguments");
        capture=LaunchOptions.Parse(["capture","pack","out","--size","320x200,640x400"],null);
        Check(capture.Capture!.Sizes.SequenceEqual(new Vector2I[]{new(320,200),new(640,400)}),"capture sizes parse once");

        Reject();
        Reject("capture");
        Reject("capture","frame.ppm");
        Reject("capture","--size","640x360");
        Reject("pack","old.ppm");
        Reject("capture","pack","out","--size","0x200");
        Reject("capture","pack","out","--size","320x200","--audio","mix.f32");
        Reject("capture","pack","out","--probe","ui");
        Reject("capture","pack","out","--probe","text");
        Reject("capture","pack","out","--probe","scenes","--probe","scenes");
        Reject("capture","pack","out","--probe","scenes","--size","320x200");
        Reject("capture","pack","out","--audio","--probe","scenes");
        Console.WriteLine("PASS runtime launch and capture syntax, pack resolution, game args and malformed options");

        static void Reject(params string[] args)
        {
            try { LaunchOptions.Parse(args,null); }
            catch(ArgumentException) { return; }
            throw new InvalidOperationException("Unexpected launch arguments: "+string.Join(' ',args));
        }
    }
}
