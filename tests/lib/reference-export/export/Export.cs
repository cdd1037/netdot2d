using Godot;
using NetDot2D.Pack;

public partial class Export : Node
{
    private readonly SortedDictionary<string,SortedDictionary<string,string>> _scripts = new(StringComparer.Ordinal);
    private readonly List<NodeRecord> _nodes=[];
    private readonly SortedSet<(string Script,string Method)> _pressedBindings=[];
    private readonly SortedSet<string> _referencedScenes=new(StringComparer.Ordinal);
    private readonly Dictionary<Node,int> _indices=new();
    private readonly SortedDictionary<string,AnimationLibraryRecord> _animationLibraries=new(StringComparer.Ordinal);
    private readonly SortedDictionary<string,string> _shaders=new(StringComparer.Ordinal);
    private string _out = "";
    public override void _Ready()
    {
        try
        {
            var args=OS.GetCmdlineUserArgs();
            if(args.Length<2 || !args[0].StartsWith("res://",StringComparison.Ordinal))
                throw new ArgumentException("Usage: -- res://scenes/Main.tscn OUTPUT_DIRECTORY [res://Extra.tscn ...] [--texture res://Image.svg ...] [--shader res://Effect.gdshader ...] [--animation-library res://Library.tres ...]");
            _out=Path.GetFullPath(args[1]);
            if(Directory.Exists(_out) && Directory.EnumerateFileSystemEntries(_out).Any())
                throw new IOException("Output directory must be empty");
            Directory.CreateDirectory(_out);
            var projectFont=ReadProjectFont();
            var projectTheme=ReadProjectTheme();
            var nodes=ExportScene(args[0]);
            var extra=new SortedDictionary<string,NodeRecord[]>(StringComparer.Ordinal);
            var textures=new SortedDictionary<string,string>(StringComparer.Ordinal);
            for(int i=2;i<args.Length;i++)
            {
                string path=args[i];
                if(path=="--texture")
                {
                    if(++i==args.Length)throw new InvalidDataException("--texture requires a res:// PNG, SVG, JPEG or WebP path");
                    path=args[i];
                    if(textures.ContainsKey(path))throw new InvalidDataException($"duplicate texture path {path}");
                    textures.Add(path,ExportNamedTexture(path));
                }
                else if(path=="--shader")
                {
                    if(++i==args.Length)throw new InvalidDataException("--shader requires a res:// .gdshader path");
                    path=args[i];
                    if(!PackResourcePath.IsShader(path)||ResourceLoader.Load<Shader>(path) is not {} shader)
                        throw new InvalidDataException($"--shader: expected an external Godot shader: {path}");
                    WriteShader(shader,path,"--shader");
                }
                else if(path=="--animation-library")
                {
                    if(++i==args.Length||!IsAnimationLibraryPath(args[i])||ResourceLoader.Load<AnimationLibrary>(args[i]) is not {} library)
                        throw new InvalidDataException("--animation-library: expected a project AnimationLibrary .tres or .res");
                    AddNamedLibrary(args[i],library);
                }
                else if(!extra.TryAdd(path,ExportScene(path)))
                    throw new InvalidDataException($"duplicate scene path {path}");
            }
            while(_referencedScenes.FirstOrDefault(p=>p!=args[0]&&!extra.ContainsKey(p)) is {} referred)
                extra.Add(referred,ExportScene(referred));
            var scenes=extra.ToDictionary(c=>c.Key,c=>c.Value,StringComparer.Ordinal);
            var pack=new ScenePack(
                Version:ScenePack.CurrentVersion,
                Width:(int)ProjectSettings.GetSetting("display/window/size/viewport_width").AsInt64(),
                Height:(int)ProjectSettings.GetSetting("display/window/size/viewport_height").AsInt64(),
                Nodes:nodes,
                Actions:ReadActions(),
                PhysicsHz:(int)ProjectSettings.GetSetting("physics/common/physics_ticks_per_second").AsInt64(),
                Scenes:scenes,
                Canvas:ReadCanvas(),
                UserData:ReadUserData(),
                EntryScene:args[0],
                ProjectFont:projectFont,
                Textures:textures.Count>0?textures.ToDictionary():null,
                Shaders:_shaders.Count>0?_shaders.ToDictionary():null,
                ProjectTheme:projectTheme,
                ApplicationVersion:ProjectSettings.GetSetting("application/config/version").AsString(),
                AnimationLibraries:_animationLibraries.Count==0?null:_animationLibraries.ToDictionary(),
                AudioBuses:ReadAudioBuses(),
                TooltipDelay:ProjectSettings.GetSetting("gui/timers/tooltip_delay_sec").AsDouble(),
                EmbedSubwindows:ProjectSettings.GetSetting("display/window/subwindows/embed_subwindows",true).AsBool(),
                FullscreenShortcutEnabled:ProjectSettings.GetSetting("display/window/size/enable_toggle_fullscreen_shortcut",true).AsBool(),
                ApplicationName:ProjectSettings.GetSetting("application/config/name").AsString(),
                WindowWidth:ProjectSettings.GetSetting("display/window/size/window_width_override").AsInt32(),
                WindowHeight:ProjectSettings.GetSetting("display/window/size/window_height_override").AsInt32(),
                WindowResizable:ProjectSettings.GetSetting("display/window/size/resizable",true).AsBool());
            using(var file=File.Create(Path.Combine(_out,"scene.ndb"))) PackBinary.WriteScene(file,pack);
            WriteBindings();
            GD.Print($"PACK nodes={nodes.Length} extra_scenes={scenes.Count} scripts={_scripts.Count} named_textures={textures.Count} named_shaders={_shaders.Count}");
            GetTree().Quit();
        }
        catch(Exception e){ GD.PushError(e.Message); GetTree().Quit(1); }
    }
}
