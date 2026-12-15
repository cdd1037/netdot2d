namespace NetDot2D.Pack;

// Constructor order, types and defaults define the binary layout.
// Bump the corresponding header version for incompatible changes.
public sealed record ScenePack(
    int Version,
    int Width,
    int Height,
    NodeRecord[] Nodes,
    ActionRecord[]? Actions = null,
    int PhysicsHz = 60,
    Dictionary<string, NodeRecord[]>? Scenes = null,
    CanvasRecord? Canvas = null,
    string? UserData = null,
    string? EntryScene = null,
    ProjectFontRecord? ProjectFont = null,
    Dictionary<string, string>? Textures = null,
    Dictionary<string, string>? Shaders = null,
    ThemeRecord? ProjectTheme = null,
    string? ApplicationVersion = null,
    Dictionary<string, AnimationLibraryRecord>? AnimationLibraries = null,
    AudioBusRecord[]? AudioBuses = null,
    double TooltipDelay = .5,
    bool EmbedSubwindows = true,
    float[]? ClearColor = null,
    Dictionary<string, string>? Videos = null,
    bool FullscreenShortcutEnabled = true,
    float[]? BootColor = null,
    string? ApplicationName = null,
    int WindowWidth = 0,
    int WindowHeight = 0,
    bool WindowResizable = true)
{
    public const int CurrentVersion = 10;

    public IEnumerable<NodeRecord> EnumerateNodes() =>
        Scenes is null ? Nodes : Nodes.Concat(Scenes.Values.SelectMany(static scene => scene));
}

public sealed record NodeRecord(
    int Parent,
    string Name,
    string Kind,
    string? Script,
    float X,
    float Y,
    float Width,
    float Height,
    int Layer,
    string? Texture,
    bool Centered,
    Dictionary<string, ExportField> Fields,
    MaterialRecord? Material = null,
    AudioRecord? Audio = null,
    UiRecord? Ui = null,
    LabelRecord? Label = null,
    TransformRecord? Transform = null,
    CameraRecord? Camera = null,
    TileMapRecord? Tiles = null,
    TimerRecord? Timer = null,
    SpriteAnimationRecord? Animation = null,
    AnimationPlayerRecord? AnimationPlayer = null,
    int ProcessMode = 0,
    int Owner = -1,
    bool Unique = false,
    int Z = 0,
    int TextureFilter = 0,
    bool BehindParent = false,
    bool ZRelative = true,
    int Hframes = 1,
    int Vframes = 1,
    int Frame = 0,
    FileDialogRecord? FileDialog = null,
    int TextureRepeat = 0,
    AnimationTreeRecord? AnimationTree = null,
    float SpriteOffsetX = 0,
    float SpriteOffsetY = 0,
    bool Node2DVisible = true,
    WindowRecord? Window = null,
    SubViewportRecord? OffscreenViewport = null,
    SubViewportContainerRecord? ViewportDisplay = null,
    int? ViewportTexture = null,
    BackBufferRecord? BackBuffer = null,
    string[]? Groups = null,
    bool YSort = false,
    ShapeRecord? Shape = null,
    PathRecord? Path = null,
    SceneConnection[]? Connections = null,
    ParallaxRecord? Parallax = null);

public enum ExportFieldKind { Number = 1, String, NodePath, Texture, Scene }

public sealed record ExportField(ExportFieldKind Kind, int Number = 0, string? Asset = null, string? Text = null);

public sealed record TimerRecord(
    double Wait,
    int Process,
    bool OneShot,
    bool Autostart,
    bool IgnoreTimeScale);

public sealed record ActionRecord(string Name, float Deadzone, InputBinding[] Bindings);

public sealed record InputBinding(int Kind, int Code, int Modifiers = 0)
{
    internal void Validate()
    {
        if (Kind is < 0 or > 2 || Modifiers is < 0 or > 15)
            throw new InvalidDataException("Invalid input binding.");
    }
}

public enum SceneSignal { Pressed, Toggled, ValueChanged, Timeout }

public sealed record SceneConnection(int Target, SceneSignal Signal, string Method);

public sealed record WindowRecord(
    string Title,
    int X,
    int Y,
    int Width,
    int Height,
    bool Visible,
    bool Borderless,
    ThemeRecord? Theme = null,
    string? ThemeType = null,
    string? TitleFont = null,
    string? TitleFontPath = null);

public sealed record SubViewportRecord(
    int Width,
    int Height,
    bool Transparent,
    int UpdateMode,
    bool DisableInput = false);

public sealed record SubViewportContainerRecord(bool Stretch, int Shrink);
