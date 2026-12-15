using System.IO.Enumeration;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter(string project, string output, PackInputs? inputs = null)
{
    private readonly SortedDictionary<string,NodeRecord[]> _scenes = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _references = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string,string> _shaders = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string,string> _videos = new(StringComparer.Ordinal);
    private ProjectFontRecord? _font;
    private const string DefaultBusLayout="res://default_bus_layout.tres";
    private string _busLayoutPath=DefaultBusLayout;
    private AudioBusRecord[]? _videoBuses;

    private AudioBusRecord[] VideoBuses()
    {
        if (_videoBuses is not null) return _videoBuses;
        string path;
        try { path=FilePath(_busLayoutPath); }
        catch(FileNotFoundException) when (_busLayoutPath==DefaultBusLayout)
        { return _videoBuses=[new("Master",0,false)]; }
        var doc=GodotText.Read(path,_busLayoutPath);
        var body=doc.SingleOrDefault(section=>section.Kind=="resource")
            ??throw new InvalidDataException("invalid video audio bus layout");
        var properties=body.Properties;
        var result=new List<AudioBusRecord>();
        for(int i=0;i<64;i++)
        {
            string key=$"bus/{i}/";
            if(!properties.TryGetValue(key+"name",out var name))break;
            if((properties.GetValueOrDefault(key+"solo")?.Bool()??false)||
               properties.Keys.Any(x=>x.StartsWith(key+"effect/",StringComparison.Ordinal))||
               (i!=0&&(properties.GetValueOrDefault(key+"send")?.Text()??"Master")!="Master"))
                throw new InvalidDataException("video audio buses support direct Master routing without effects or solo");
            result.Add(new(name.Text(),properties.GetValueOrDefault(key+"volume_db")?.Float()??0,
                properties.GetValueOrDefault(key+"mute")?.Bool()??false));
        }
        if(result.Count==0||result[0].Name!="Master"||result.Select(x=>x.Name).Distinct(StringComparer.Ordinal).Count()!=result.Count)
            throw new InvalidDataException("invalid video audio bus names");
        return _videoBuses=result.ToArray();
    }

    public void Export(string? entry, params string[] extras)
    {
        var settings = GodotText.Read(Path.Combine(project, "project.godot"), "project.godot");
        Value? Setting(string section, string property) =>
            settings.FirstOrDefault(s => s.Kind == section)?.Properties.GetValueOrDefault(property);
        entry ??= ResolveMainScene(Setting("application", "run/main_scene"));
        _busLayoutPath = Setting("audio","default_bus_layout")?.Text() ?? _busLayoutPath;
        int width = Setting("display", "window/size/viewport_width")?.Int() ?? 1152;
        int height = Setting("display", "window/size/viewport_height")?.Int() ?? 648;
        if (width is < 1 or > 4096 || height is < 1 or > 4096)
            throw new InvalidDataException("project.godot: viewport dimensions must be 1–4096");
        ThemeRecord? projectTheme = null;
        if (Setting("gui","theme/custom") is { } theme && theme.Text().Length != 0)
        {
            var (resource, document, type) = ReadTextResource(theme.Text(), theme);
            if (type != "Theme") throw theme.Error($"expected a Theme, got {type}");
            projectTheme = ReadTheme(resource, document);
        }
        if (Setting("gui","theme/custom_font") is { } font && font.Text() != "")
        {
            var path = font.Text();
            var basis = ResolveFontPath(path, font);
            _font = new(path, basis, StoreFont(basis), path != basis, [], []);
        }
        const string prefix = "window/stretch/";
        string mode = Setting("display", prefix + "mode")?.Text() ?? "disabled";
        string aspect = Setting("display", prefix + "aspect")?.Text() ?? "keep";
        string scaleMode = Setting("display", prefix + "scale_mode")?.Text() ?? "fractional";
        float factor = (float)(Setting("display", prefix + "scale")?.Number() ?? 1);
        bool integer = scaleMode == "integer", disabled = mode == "disabled";
        if (!float.IsFinite(factor) || factor <= 0 || scaleMode is not ("integer" or "fractional") ||
            mode is not ("disabled" or "canvas_items") || aspect is not ("keep" or "ignore" or "expand" or "keep_width" or "keep_height"))
            throw new InvalidDataException("project.godot: unsupported stretch settings");
        var applicationName = Setting("application", "config/name")?.Text();
        // Folder-safe names are not window titles.
        var config = applicationName ?? "Unnamed Project";
        string safeName = string.Concat(config.Select(c => c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' || char.IsControl(c) ? '_' : c));
        var special = Setting("application", "config/use_custom_user_dir")?.Bool() ?? false;
        string user = special ? Setting("application", "config/custom_user_dir_name")?.Text() ?? safeName : $"godot/app_userdata/{safeName}";
        if (string.IsNullOrWhiteSpace(user) || !PackResourcePath.IsRelative(user))
            throw new InvalidDataException("project.godot: unsupported user data path");
        var nodes = PackScene(entry);
        if (Setting("netdot2d", "include") is { } include)
        {
            var paths = include.Data switch
            {
                Call { Name: "PackedStringArray" } array => array.Args,
                Value[] array => array,
                _ => throw include.Error("netdot2d/include must be an array of res:// paths")
            };
            foreach (var path in paths) IncludeResource(path.Text(), path.At);
        }
        foreach (var path in extras) IncludeResource(path, "export");
        while (_references.Min is { } extra)
        {
            _references.Remove(extra);
            if (extra != entry && !_scenes.ContainsKey(extra)) _scenes.Add(extra, PackScene(extra));
        }

        var pack = new ScenePack(ScenePack.CurrentVersion, width, height, nodes, ReadActions(settings),
            PhysicsHz: Setting("physics", "common/physics_ticks_per_second")?.Int() ?? 60,
            Scenes: _scenes.ToDictionary(), Canvas: disabled && !integer && factor == 1 ? null : new(aspect switch
            {
                "keep" => CanvasAspect.Keep,
                "keep_width" => CanvasAspect.KeepWidth,
                "keep_height" => CanvasAspect.KeepHeight,
                "expand" => CanvasAspect.Expand,
                _ => CanvasAspect.Ignore,
            }, integer, factor, disabled),
            UserData: user, EntryScene: entry, ProjectFont: _font, ProjectTheme: projectTheme,
            Textures: _imageAssets.Count == 0 ? null : _imageAssets.ToDictionary(pair => pair.Key, pair => pair.Value.Asset),
            Shaders: _shaders.Count == 0 ? null : _shaders.ToDictionary(),
            ApplicationVersion: Setting("application", "config/version")?.Text() ?? "",
            TooltipDelay: Setting("gui", "timers/tooltip_delay_sec")?.Number() ?? .5,
            EmbedSubwindows: Setting("display", "window/subwindows/embed_subwindows")?.Bool() ?? true,
            AnimationLibraries: _animationLibraries.Count==0?null:_animationLibraries,
            AudioBuses: _videoBuses,
            Videos: _videos.Count==0?null:_videos.ToDictionary(),
            BootColor: Setting("application", "boot_splash/bg_color") is { } boot ? Color(boot) : null,
            ClearColor: Setting("rendering", "environment/defaults/default_clear_color") is { } clear ? Color(clear) : null,
            FullscreenShortcutEnabled:Setting("display","window/size/enable_toggle_fullscreen_shortcut")?.Bool()??true,
            ApplicationName: applicationName,
            WindowWidth: Setting("display", "window/size/window_width_override")?.Int() ?? 0,
            WindowHeight: Setting("display", "window/size/window_height_override")?.Int() ?? 0,
            WindowResizable: Setting("display", "window/size/resizable")?.Bool() ?? true);
        int scriptCount = GameBindings.Write(output, pack);
        using (var stream = File.Create(Path.Combine(output, PackBinary.SceneFileName)))
            PackBinary.WriteScene(stream, pack);
        Console.WriteLine($"SOURCE PACK nodes={nodes.Length} extra_scenes={_scenes.Count} scripts={scriptCount}");
    }

    private void IncludeResource(string path, string origin, bool optional = false)
    {
        if (!PackResourcePath.Canonical(path))
            throw new InvalidDataException($"{origin}: expected a canonical res:// resource path: {path}");
        // A script can probe for an optional resource. Remember its absence so adding
        // the file later invalidates the pack even if the script hasn't changed.
        if (optional)
        {
            try { FilePath(path); }
            catch (IOException e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                inputs?.Track(Path.GetFullPath(path[6..], project));
                return;
            }
        }
        if (path.EndsWith(".tscn", StringComparison.OrdinalIgnoreCase)) _references.Add(path);
        else if (PackResourcePath.IsTexture(path)) Texture(path);
        else if (PackResourcePath.IsShader(path)) Shader(path);
        else if (PackResourcePath.IsVideo(path)) Video(path);
        else throw new InvalidDataException($"{origin}: unsupported resource for export: {path}");
    }

    private string ResolveMainScene(Value? setting)
    {
        const string hint = "Set the Godot project's Main Scene or pass -p:NetDot2DEntryScene=res://Main.tscn to dotnet build.";
        string? entry = setting?.Text();
        if (string.IsNullOrWhiteSpace(entry))
            throw new UsageException($"project.godot: no run/main_scene. {hint}");
        if (!entry.StartsWith("uid://", StringComparison.Ordinal)) return entry;

        string? match = null;
        var candidates = MainSceneCandidates(project);
        if (inputs is not null) inputs.UidCandidates = candidates;
        foreach (var file in candidates)
        {
            string resource = "res://" + Path.GetRelativePath(project, file).Replace(Path.DirectorySeparatorChar, '/');
            inputs?.Track(file);
            var header = GodotText.ReadSceneHeader(file, resource);
            if (header?.Header.GetValueOrDefault("uid")?.Data is not string uid || uid != entry)
                continue;
            if (match is not null)
                throw new UsageException($"project.godot: {entry} matches {match} and {resource}. {hint}");
            match = resource;
        }
        return match ?? throw new UsageException($"project.godot: no .tscn found for {entry}. {hint}");
    }

    internal static string[] MainSceneCandidates(string project)
    {
        // Windows does not mark a leading dot as hidden. Prune before descending
        // so editor/import caches cannot shadow a UID or become build inputs.
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        };
        var scenes = new FileSystemEnumerable<string>(project, static (ref FileSystemEntry entry) => entry.ToFullPath(), options)
        {
            ShouldRecursePredicate = static (ref FileSystemEntry entry) =>
                entry.FileName[0] != '.' && !File.Exists(Path.Join(entry.Directory, entry.FileName, ".gdignore")),
            ShouldIncludePredicate = static (ref FileSystemEntry entry) =>
                !entry.IsDirectory && entry.FileName[0] != '.' && entry.FileName.EndsWith(".tscn", StringComparison.Ordinal)
        };
        return scenes.Order(StringComparer.Ordinal).ToArray();
    }

    private bool HasImport(string file)
    {
        inputs?.Track(file + ".import");
        return File.Exists(file + ".import");
    }

    private string FilePath(string path, bool binding = false)
    {
        if (!PackResourcePath.Canonical(path))
            throw new InvalidDataException($"Expected a canonical res:// resource path: {path}");
        // Do not resolve resources through project symlinks outside the source tree.
        var current = project;
        foreach (var part in path[6..].Split('/'))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"Resource symlinks are not supported: {path}");
        }
        if (!binding) inputs?.Track(current);
        return current;
    }

    private static ActionRecord[] ReadActions(Section[] settings)
    {
        var result = new List<ActionRecord>();
        foreach (var (name, raw) in settings.FirstOrDefault(s => s.Kind == "input")?.Properties ?? [])
        {
            if (raw.Data is not Dictionary<string,Value> action || !action.TryGetValue("events", out var events) ||
                events.Data is not Value[] items) throw raw.Error($"invalid input action {name}");
            float deadzone = action.GetValueOrDefault("deadzone")?.Float() ?? .5f;
            if (deadzone is < 0 or > 1) throw raw.Error($"invalid input deadzone for {name}");
            var bindings = new List<InputBinding>();
            foreach (var item in items)
            {
                if (item.Data is not Call { Name:"Object", Args.Length:>0 } input ||
                    input.Args.Skip(1).Any(a => a.Data is not Pair)) throw item.Error($"unsupported input event for {name}");
                var pairs = input.Args.Skip(1).Select(a => (Pair)a.Data!).ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
                bool Mod(string key)=>pairs.GetValueOrDefault(key)?.Bool()==true;
                int modifiers=(Mod("shift_pressed")?1:0)|(Mod("ctrl_pressed")?2:0)|
                    (Mod("alt_pressed")?4:0)|(Mod("meta_pressed")?8:0);
                if(Mod("command_or_control_autoremap"))
                    throw item.Error($"platform-dependent input modifiers are not supported for {name}");
                int Get(string key) => pairs.GetValueOrDefault(key)?.Int() ?? 0;
                var kind = input.Args[0].Text();
                int physical = Get("physical_keycode"), code = physical != 0 ? physical : Get("keycode");
                if (kind == "InputEventKey" && SupportedKey(code))
                    bindings.Add(new(physical != 0 ? 1 : 0, code,modifiers));
                else if (kind == "InputEventMouseButton" && Get("button_index") is >= 1 and <= 3)
                    bindings.Add(new(2, Get("button_index"),modifiers));
                else throw item.Error($"unsupported event for {name}: {kind}");
            }
            result.Add(new(name, deadzone, bindings.Distinct().ToArray()));
        }
        return result.OrderBy(a => a.Name, StringComparer.Ordinal).ToArray();
    }

    private static bool SupportedKey(int code) => code is >= 32 and <= 126 ||
        (Godot.Key)code is Godot.Key.Up or Godot.Key.Down or Godot.Key.Left or Godot.Key.Right or
        Godot.Key.Tab or Godot.Key.Enter or Godot.Key.Backspace or Godot.Key.Escape or Godot.Key.Ctrl ||
        code >= (int)Godot.Key.F1 && code <= (int)Godot.Key.F24;
}
