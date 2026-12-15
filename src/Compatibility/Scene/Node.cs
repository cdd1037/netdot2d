using NetDot2D;

namespace Godot;

public partial class Node : GodotObject
{
    public const int NotificationApplicationFocusIn = 2016, NotificationApplicationFocusOut = 2017;
    public const int NotificationApplicationResumed = 2014, NotificationApplicationPaused = 2015;
    public const int NotificationWMWindowFocusIn = 1004, NotificationWMWindowFocusOut = 1005;
    public virtual void _Notification(int what) { }
    private string _name = "";
    public string Name
    {
        get => _name;
        set
        {
            if (_name == value) return;
            if (string.IsNullOrEmpty(value)) { GD.PushError("Node name cannot be empty."); return; }
            var name = SanitizeName(value);
            if (Parent is { } parent)
            {
                name = parent.ReadableChildName(this, name);
                if (name == _name) return;
                parent._childrenByName?.Remove(_name);
                _name = name;
                parent.IndexChildName(this);
            }
            else _name = name;
            Tree?.Changed();
        }
    }
    public Node? Owner { get; set; }
    public bool UniqueNameInOwner { get; set; }
    internal SceneTree? Tree;
    public enum ProcessModeEnum { Inherit, Pausable, WhenPaused, Always, Disabled }
    private ProcessModeEnum _processMode;
    private Node? _processOwner;
    private Window? _windowScope;

    public ProcessModeEnum ProcessMode
    {
        get => _processMode;
        set
        {
            if (_processMode == value) return;
            bool hadOwner = _processMode != ProcessModeEnum.Inherit;
            _processMode = value;
            if (Tree is not { } tree) return;
            if (hadOwner != (value != ProcessModeEnum.Inherit))
                UpdateProcessOwner(tree, value == ProcessModeEnum.Inherit ? Parent?._processOwner : this);
            tree.RefreshAudioProcessing();
        }
    }

    // Only the identity of the inherited owner is cached. Its mode, tree
    // pause state are read at the time of each query.
    private void UpdateProcessOwner(SceneTree tree, Node? owner)
    {
        _processOwner = owner;
        foreach (var child in _children)
            if (child.Tree == tree && child._processMode == ProcessModeEnum.Inherit)
                child.UpdateProcessOwner(tree, owner);
    }

    internal void EnterAncestorScopes(SceneTree tree)
    {
        _processOwner = _processMode == ProcessModeEnum.Inherit ? Parent?._processOwner : this;
        _windowScope = this is Window window && this != tree.Root ? window : Parent?._windowScope;
    }
    internal void LeaveAncestorScopes() { _processOwner = null; _windowScope = null; }

    // Window visibility gates drawing and input, not scene processing.
    public bool CanProcess()
    {
        if (Tree is not { } tree) return false;
        return (_processOwner?._processMode ?? ProcessModeEnum.Inherit) switch
        {
            ProcessModeEnum.Always => true,
            ProcessModeEnum.Disabled => false,
            ProcessModeEnum.WhenPaused => tree.Paused,
            _ => !tree.Paused
        };
    }
    internal bool Freed, Queued;
    internal event Action? Released;
    public SceneTree? GetTree() => Tree;
    public Task ToSignal(GodotObject? source, string signal) => source switch
    {
        SceneTree scene => scene.WaitFrame(signal),
        RenderingServer when signal == RenderingServer.SignalName.FramePostDraw && Tree is { } tree => tree.WaitPostDraw(),
        SceneTreeTimer timer when signal == SceneTreeTimer.SignalName.Timeout => timer.WaitTimeout(),
        Tween tween when signal == Tween.SignalName.Finished => tween.WaitFinished(),
        AnimationMixer mixer when signal == AnimationMixer.SignalName.AnimationFinished => WaitAnimationFinished(mixer),
        _ => throw new NotSupportedException($"signal {signal} is not in the frame profile")
    };
    private static Task WaitAnimationFinished(AnimationMixer mixer)
    {
        var wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (mixer.IsFreed) return wait.Task;
        mixer.AnimationFinished += OnFinished;
        mixer.TreeExiting += Detach;
        return wait.Task;
        void OnFinished(string _) { Detach(); wait.TrySetResult(); }
        void Detach() { mixer.AnimationFinished -= OnFinished; mixer.TreeExiting -= Detach; }
    }
    internal Window? NativeWindowOwner() => FindWindowOwner(nativeOnly: true);

    private Window? FindWindowOwner(bool nativeOnly)
    {
        if (Tree is not null)
        {
            for (var window = _windowScope; window is not null; window = window.Parent?._windowScope)
                if (window.UsesNativeSurface || (!nativeOnly && window.ManagedEmbedded)) return window;
        }
        else
        {
            for (Node? n = this; n is not null; n = n.Parent)
                if (n is Window window && (window.UsesNativeSurface || (!nativeOnly && window.ManagedEmbedded))) return window;
        }
        return null;
    }

    internal Viewport? SurfaceViewport;
    public Viewport? GetViewport() => SurfaceViewport ?? Tree?.Root;
    // GUI focus tables are refreshed when a new subtree is attached, just before _EnterTree.
    internal Viewport? ProspectiveViewport()
    {
        for (Node? node = this; node is not null; node = node.Parent)
        {
            if (node.GetViewport() is { } entered) return entered;
            if (node is SubViewport view) return view;
            if (node is Window { UsesNativeSurface: true } window) return window;
        }
        return null;
    }
    public Window? GetWindow() => FindWindowOwner(nativeOnly: false) ?? Tree?.Root;
    public Tween CreateTween() => (Tree ?? throw new InvalidOperationException("CreateTween requires a node in the tree")).CreateTween().BindNode(this);
    public bool IsInsideTree() => Tree is not null;
    public bool IsDialogBranchVisible()
    {
        if (Tree is not null) return _windowScope is null || IsWindowChainVisible(_windowScope);
        for (Node? n = this; n is not null; n = n.Parent)
            if (n is Window window && IsWindowBlockingVisibility(window)) return false;
        return true;
    }

    // Traverse only window ancestors. Include currently unmanaged windows so a
    // surface kind or visibility change never invalidates the cached ancestry.
    private static bool IsWindowChainVisible(Window window)
    {
        for (Window? w = window; w is not null; w = w.Parent?._windowScope)
            if (IsWindowBlockingVisibility(w)) return false;
        return true;
    }
    internal bool IsWindowGuiInputEnabled()
    {
        for (var window = _windowScope; window is not null; window = window.Parent?._windowScope)
            if (window.GuiDisableInput) return false;
        return true;
    }
    private static bool IsWindowBlockingVisibility(Window w) =>
        (w is AcceptDialog or PopupPanel || w.ManagedEmbedded || w.UsesNativeSurface) && !w.Visible;
    public bool IsQueuedForDeletion() => Queued;
    public bool IsFreed => Freed;
    public event Action? TreeExiting;
    public event Action? TreeExited;
    private void NotifyBranchExited(ref ResourceCleanup cleanup)
    {
        if (Owner is { } owner && !owner.IsAncestorOf(this)) Owner = null;
        _removingChild = true;
        try
        {
            var children = Children;
            for (int i = children.Count - 1; i >= 0; i--)
                if (children[i].Parent == this) children[i].NotifyBranchExited(ref cleanup);
        }
        finally { _removingChild = false; }
        cleanup.Attempt(this, static n => n.TreeExited?.Invoke());
    }
    internal void NotifyTreeExiting() => TreeExiting?.Invoke();
    public void Free() => Release();
    public enum AutoTranslateModeEnum { Inherit, Always, Disabled }
    private bool _removingChild, _releasing;
    internal bool ExitingTree { get; set; }
    internal bool ReadyNotified, ReadyInTree;
    public bool IsNodeReady() => ReadyInTree && ReadyNotified;
    public void RequestReady() => ReadyNotified = false;
    public event Action? Ready;
    internal void NotifyReady() => Ready?.Invoke();
    public void QueueFree()
    {
        if (Queued || Freed) return;
        var target = Tree ?? SceneTree.Active ?? throw new InvalidOperationException("no active scene tree");
        Queued = true; target.Queue(this);
    }
    internal void Release()
    {
        var cleanup = new ResourceCleanup();
        Release(ref cleanup);
        cleanup.ThrowIfFailed();
    }

    internal void Release(ref ResourceCleanup cleanup)
    {
        if (Freed || _releasing) return;
        if (ExitingTree || _removingChild)
        {
            GD.PushError("Free cannot release a branch while it is exiting. Defer the release instead.");
            return;
        }

        _releasing = true;
        try
        {
            if (Parent is { } parent)
            {
                if (!parent.TryRemoveChild(this, ref cleanup)) return;
            }
            else if (Tree is not null)
            {
                SceneLifecycle.Exit(this, ref cleanup);
                NotifyBranchExited(ref cleanup);
            }

            foreach (var child in Children)
            {
                child.Parent = null;
                child.Release(ref cleanup);
            }
            Owner = null;
            _children.Clear();
            _childrenByName = null;
            _snapshot = _publicChildren = null;
            Freed = true;
            Queued = false;
            cleanup.Attempt(this, static n => n.Released?.Invoke());
            Released = null;
            cleanup.Attempt(this, static n => n.OnNodeFreed());
        }
        finally { _releasing = false; }
    }

    // Engine lifecycle hooks must run even when script overrides omit base calls.
    internal virtual void OnEnteringTree() { }
    internal virtual void OnLeavingTree() { }
    internal virtual void OnNodeFreed() { }
    public virtual void _EnterTree() { }
    public virtual void _Ready() { }
    public virtual void _ExitTree() { }
    public double GetProcessDeltaTime() => Engine.ProcessDelta;
    public virtual void _Process(double delta) { }
    public virtual void _PhysicsProcess(double delta) { }
    public virtual void _Input(InputEvent @event) { }
    public virtual void _ShortcutInput(InputEvent @event) { }
    public virtual void _UnhandledKeyInput(InputEvent @event) { }
    public virtual void _UnhandledInput(InputEvent @event) { }
    private int _processPriority;
    public int ProcessPriority
    {
        get => _processPriority;
        set
        {
            if (value == _processPriority) return;
            _processPriority = value;
            if (FrameRegistration is { } r && (r.IdleScript != 0 || r.IdleInternal != 0)) Tree?.FrameUpdates.Idle.OrderChanged();
        }
    }
    internal bool WantsProcess { get; private set; } = true;
    internal bool WantsPhysics { get; private set; } = true;
    public void SetProcess(bool enabled) { if (WantsProcess != enabled) { WantsProcess = enabled; RefreshFrameUpdates(); } }
    public void SetPhysicsProcess(bool enabled) { if (WantsPhysics != enabled) { WantsPhysics = enabled; RefreshFrameUpdates(); } }
    public bool IsProcessing() => WantsProcess;
    public bool IsPhysicsProcessing() => WantsPhysics;
}
