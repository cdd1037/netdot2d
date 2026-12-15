using NetDot2D;

namespace Godot;

public sealed partial class SceneTree : GodotObject, IDisposable
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _deferred = new();
    private readonly Queue<Node> _free = [];
    private Node? _pending;
    private bool _paused;
    private readonly HashSet<AudioStreamPlayer> _audioPlayers = [];
    public bool Paused
    {
        get => _paused;
        set
        {
            if (_paused == value) return;
            _paused = value;
            RefreshAudioProcessing();
        }
    }
    internal void TrackAudioPlayer(AudioStreamPlayer player) => _audioPlayers.Add(player);
    internal void UntrackAudioPlayer(AudioStreamPlayer player) => _audioPlayers.Remove(player);
    internal void RefreshAudioProcessing()
    {
        foreach (var player in _audioPlayers) player.RefreshAudioProcessing();
    }
    internal string ClipboardText { get; set; } = "";
    private Vector2 _viewportSize;
    public Vector2 ViewportSize
    {
        get => _viewportSize;
        set { if (_viewportSize != value) { _viewportSize = value; Root.EmitSizeChanged(); } }
    }
    public Transform2D CanvasTransform => Root.CanvasTransform;
    public static SceneTree? Active { get; private set; }
    public Window Root { get; }
    internal FrameUpdateRegistry FrameUpdates { get; } = new();
    internal SceneInputRegistry InputUpdates { get; } = new();
    internal Action<Viewport, InputEvent, bool>? ViewportInputPushed { get; set; }
    internal enum GuiInterruption { BranchUnavailable, InputDisabled, ButtonDisabled }
    internal Action<Node, GuiInterruption>? GuiBranchUnavailable { get; set; }
    internal void NotifyGuiBranchUnavailable(Node branch, GuiInterruption cause = GuiInterruption.BranchUnavailable) =>
        GuiBranchUnavailable?.Invoke(branch, cause);
    internal Action<InputEvent>? GlobalInputPushed { get; set; }
    internal Func<Viewport, Image?>? ViewportReadback { get; set; }
    public bool AutoAcceptQuit { get; set; } = true;
    public Node? CurrentScene { get; private set; }
    public long Revision { get; private set; }
    public bool IsDisposed { get; private set; }
    public static class SignalName
    {
        public const string ProcessFrame = "process_frame", PhysicsFrame = "physics_frame";
    }
    public event Action? SceneChanged, ProcessFrame, PhysicsFrame;
    public event Action<Node>? NodeAdded, NodeRemoved;
    internal void NotifyNodeAdded(Node node) => NodeAdded?.Invoke(node);
    internal void NotifyNodeRemoved(Node node)
    {
        if (CurrentScene == node) CurrentScene = null;
        NodeRemoved?.Invoke(node);
    }
    internal Action<Control>? PrepareControl { get; set; }
    public Func<IAudioHost>? AudioHostFactory { get; set; }
    internal IAudioHost? InitializedAudioHost { get; set; }
    internal Func<string>? AudioDriverName { get; set; }
    public bool QuitRequested { get; private set; }
    public int ExitCode { get; private set; }
    public SceneTree(Func<string, PackedScene?> loader, Func<string, Texture2D?>? loadTexture = null, Func<string, Shader?>? loadShader = null)
    {
        _loader = loader; _loadTexture = loadTexture; _loadShader = loadShader; Active = this;
        Root = new() { Name = "root", Tree = this, ReadyInTree = true, ReadyNotified = true };
    }
    public void Quit(int exitCode = 0) { QuitRequested = true; ExitCode = exitCode; }
    public Func<FileDialogRequest, Action<FileDialogResult>, bool>? ShowNativeFileDialog { get; set; }
    internal void Changed() => Revision++;
    internal void NotifyWindowFocus(Window window, bool focused) =>
        NotifyNodes(window, focused ? Node.NotificationWMWindowFocusIn : Node.NotificationWMWindowFocusOut, skipChildWindows: true);
    public void NotifyApplicationFocus(bool focused)
    {
        var menu = ActivePopup;
        var panel = ActivePopupPanel;
        NotifyNodes(Root, focused ? Node.NotificationApplicationFocusIn : Node.NotificationApplicationFocusOut);
        if (focused) return;
        if (menu == ActivePopup) menu?.ClosePopup(false);
        if (panel == ActivePopupPanel) panel?.Hide();
    }
    private void NotifyNodes(Node start, int what, bool skipChildWindows = false)
    {
        Visit(start);
        void Visit(Node node)
        {
            if (node.Tree != this) return;
            var children = node.Children;
            node._Notification(what);
            foreach (var child in children)
                if (child.Parent == node && (!skipChildWindows || child is not Window)) Visit(child);
        }
    }
    internal void Defer(Action a) => _deferred.Enqueue(a);
    internal void Queue(Node n) => _free.Enqueue(n);
    public void Start(Node scene)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        ArgumentNullException.ThrowIfNull(scene);
        if (CurrentScene is not null || _pending is not null)
            throw new InvalidOperationException("Scene tree already started");
        if (scene.Parent is not null || scene.IsInsideTree() || scene.IsFreed)
            throw new InvalidOperationException("The scene root must be a detached, live node.");

        // _EnterTree and _Ready must see the new scene.
        CurrentScene = scene;
        try { Root.AddChild(scene); }
        catch
        {
            if (CurrentScene == scene && scene.Parent != Root) CurrentScene = null;
            throw;
        }
    }
    public Error ChangeSceneToFile(string path)
    {
        var scene = ResourceLoader.Load<PackedScene>(this, path);
        return scene is null ? Error.CantOpen : ChangeSceneToPacked(scene);
    }
    public Error ChangeSceneToPacked(PackedScene? scene)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (scene is null) return Error.CantOpen;
        var incoming = scene.Instantiate();
        _pending?.Release();
        _pending = incoming;
        if (CurrentScene is { } old)
        {
            CurrentScene = null;
            try { Root.RemoveChild(old); }
            finally { _free.Enqueue(old); }
        }
        return Error.Ok;
    }
    public void Flush()
    {
        int budget = 1024;
        while (_deferred.TryDequeue(out var a))
        {
            if (--budget < 0) throw new InvalidOperationException("deferred call budget exceeded");
            a();
        }
        while (_free.TryDequeue(out var node))
        {
            if (CurrentScene == node) CurrentScene = null;
            node.Release();
        }
        if (_pending is { } incoming)
        {
            _pending = null; CurrentScene = incoming; Root.AddChild(incoming);
            if (CurrentScene == incoming) SceneChanged?.Invoke();
        }
    }
    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        var cleanup = new ResourceCleanup();
        Root.Release(ref cleanup);
        _pending?.Release(ref cleanup);
        _pending = null;
        while (_free.TryDequeue(out var node)) node.Release(ref cleanup);

        FrameUpdates.Clear();
        InputUpdates.Clear();
        ProcessFrame = PhysicsFrame = SceneChanged = null;
        NodeAdded = NodeRemoved = null;
        ViewportInputPushed = null;
        GuiBranchUnavailable = null;
        GlobalInputPushed = null;
        ViewportReadback = null;
        PrepareControl = null;
        NativeWindowEntered = NativeWindowExited = null;
        ResizingEmbeddedWindow = null;
        foreach (var wait in _frameWaiters) wait.TrySetCanceled();
        _frameWaiters.Clear();
        foreach (var wait in _postDrawWaiters) wait.TrySetCanceled();
        _postDrawWaiters.Clear();
        _deferred.Clear();
        _namedResources.Clear();
        ClearScheduled();
        CurrentScene = null;
        if (Active == this) Active = null;
        cleanup.ThrowIfFailed();
    }
}
