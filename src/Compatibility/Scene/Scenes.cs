namespace Godot;

public enum Error { Ok,Failed,Unavailable,FileNotFound=7,FileBadPath=9,FileNoPermission=10,FileCantOpen=12,FileCantWrite=13,FileCantRead=14,FileUnrecognized=15,FileCorrupt=16,FileEof=18,CantOpen=19,InvalidParameter=31,ParseError=43 }
public sealed class PackedScene(Func<Node> instantiate):Resource
{
    public Node Instantiate()=>instantiate();
    public T Instantiate<T>() where T:Node=>(T)Instantiate();
}
public static class ResourceLoader
{
    public static T? Load<T>(string path) where T:class=>Load<T>(SceneTree.Active,path);
    internal static T? Load<T>(SceneTree? tree,string path) where T:class=>TryName(path,out var name)?tree?.GetResource(name) as T:null;
    public static bool Exists(string path)=>TryName(path,out var name)&&SceneTree.Active?.HasResource(name)==true;
    public static bool HasCached(string path)=>GetCachedRef(path) is not null;
    public static Resource? GetCachedRef(string path)=>TryName(path,out var name)?SceneTree.Active?.CachedResource(name):null;
    internal static string CanonicalName(string path)
    {
        if(!TryName(path,out var name))throw new ArgumentException("expected canonical virtual or absolute local resource path",nameof(path));
        return name;
    }
    private static bool TryName(string path,out string name)
    {
        name=path;
        if(string.IsNullOrEmpty(path)||path.Contains('\0'))return false;
        if(path.StartsWith("res://",StringComparison.Ordinal)||path.StartsWith("user://",StringComparison.Ordinal))
        {
            var relative=path[(path[0]=='r'?6:7)..];
            return !relative.Contains('\\')&&!relative.Contains(':')&&!relative.Split('/').Any(p=>p is "" or "." or "..");
        }
        if(!Path.IsPathFullyQualified(path))return false;
        try{name=Path.GetFullPath(path);return true;}
        catch(ArgumentException){return false;}
    }
}
public readonly record struct Callable(Action Handler)
{
    public static Callable From(Action a)=>new(a);
    internal Func<Variant>? Function {get;init;}
    public static Callable From(Func<Variant> value)=>new(()=>{_ = value();}){Function=value};
    internal Action<Variant>? OneArgument {get;init;}
    public static Callable From<T>(Action<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return new(()=>throw new ArgumentException("this Callable requires one argument"))
        {
            OneArgument=value=>action(ConvertOneArgument<T>(value))
        };
    }
    internal Action<Variant,Variant>? TwoArguments {get;init;}
    public static Callable From<T1,T2>(Action<T1,T2> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return new(()=>throw new ArgumentException("this Callable requires two arguments"))
        {
            TwoArguments=(first,second)=>action(ConvertOneArgument<T1>(first),ConvertOneArgument<T2>(second))
        };
    }
    public Variant Call(Variant first,Variant second)
    {
        (TwoArguments??throw new ArgumentException("this Callable does not take two arguments"))(first,second);
        return default;
    }
    private static T ConvertOneArgument<T>(Variant value)
    {
        if(typeof(T)==typeof(Variant))return (T)(object)value;
        if(value.VariantType is Variant.Type.Int or Variant.Type.Float)
        {
            if(typeof(T)==typeof(float))return (T)(object)(float)value.AsDouble();
            if(typeof(T)==typeof(double))return (T)(object)value.AsDouble();
            if(typeof(T)==typeof(long))return (T)(object)value.AsInt64();
            if(typeof(T)==typeof(int))return (T)(object)checked((int)value.AsInt64());
        }
        if(value.TryGetExact<T>(out var typed))return typed;
        if(value.VariantType==Variant.Type.Nil&&default(T) is null)return default!;
        throw new ArgumentException($"Callable argument cannot be converted to {typeof(T).Name}");
    }
    public Variant Call(Variant argument)
    {
        (OneArgument??throw new ArgumentException("this Callable does not take one argument"))(argument);
        return default;
    }
    public Variant Call()
    {
        if(Function is {} get)return get();
        Handler?.Invoke();return default;
    }
    private static SceneTree DeferredTree()=>SceneTree.Active??throw new InvalidOperationException("no active tree");
    public void CallDeferred()
    {
        var callable=this;
        DeferredTree().Defer(()=>callable.Call());
    }
    public void CallDeferred(Variant argument)
    {
        var callable=this;
        DeferredTree().Defer(()=>callable.Call(argument));
    }
    public void CallDeferred(Variant first,Variant second)
    {
        var callable=this;
        DeferredTree().Defer(()=>callable.Call(first,second));
    }
}
public sealed partial class SceneTree : GodotObject,IDisposable
{
    private readonly Func<string,PackedScene?> _loader;
    private readonly Func<string,Texture2D?>? _loadTexture;
    private readonly Func<string,Shader?>? _loadShader;
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _deferred=new();
    private readonly Queue<Node> _free=[];
    private Node? _pending;
    private readonly List<Tween> _tweens=[];
    private readonly List<SceneTreeTimer> _timers=[];
    private bool _paused;
    private readonly HashSet<AudioStreamPlayer> _audioPlayers=[];
    public bool Paused
    {
        get=>_paused;
        set
        {
            if(_paused==value)return;
            _paused=value;
            RefreshAudioProcessing();
        }
    }
    internal void TrackAudioPlayer(AudioStreamPlayer player)=>_audioPlayers.Add(player);
    internal void UntrackAudioPlayer(AudioStreamPlayer player)=>_audioPlayers.Remove(player);
    internal void RefreshAudioProcessing()
    {
        foreach(var player in _audioPlayers)player.RefreshAudioProcessing();
    }
    internal string ClipboardText {get;set;}="";
    public Tween CreateTween(){var tween=new Tween();_tweens.Add(tween);return tween;}
    public SceneTreeTimer CreateTimer(double timeSec,bool processAlways=true,bool processInPhysics=false,bool ignoreTimeScale=false)
    {
        if(!double.IsFinite(timeSec)||timeSec<0)throw new ArgumentOutOfRangeException(nameof(timeSec));
        var timer=new SceneTreeTimer(timeSec,processInPhysics,processAlways,ignoreTimeScale);_timers.Add(timer);return timer;
    }
    internal void AdvanceScheduled(double delta,double rawDelta,bool physics)
    {
        int timerCount=_timers.Count;
        for(int i=0;i<timerCount;i++)
            if(_timers[i].Physics==physics&&(!Paused||_timers[i].ProcessAlways)&&!_timers[i].Advance(_timers[i].IgnoreTimeScale?rawDelta:delta))
            {_timers.RemoveAt(i--);timerCount--;}
        int tweenCount=_tweens.Count;
        for(int i=0;i<tweenCount;i++)
            if((_tweens[i].ProcessMode==Tween.TweenProcessMode.Physics)==physics&&!_tweens[i].Advance(delta,this))
            {_tweens.RemoveAt(i--);tweenCount--;}
    }
    private Vector2 _viewportSize;
    public Vector2 ViewportSize
    {
        get=>_viewportSize;
        set{if(_viewportSize!=value){_viewportSize=value;Root.EmitSizeChanged();}}
    }
    public Transform2D CanvasTransform=>Root.CanvasTransform;
    public static SceneTree? Active {get;private set;}
    public Window Root {get;}
    internal FrameUpdateRegistry FrameUpdates {get;}=new();
    internal SceneInputRegistry InputUpdates {get;}=new();
    internal Action<Viewport,InputEvent,bool>? ViewportInputPushed {get;set;}
    internal enum GuiInterruption { BranchUnavailable, InputDisabled, ButtonDisabled }
    internal Action<Node,GuiInterruption>? GuiBranchUnavailable {get;set;}
    internal void NotifyGuiBranchUnavailable(Node branch,GuiInterruption cause=GuiInterruption.BranchUnavailable)=>
        GuiBranchUnavailable?.Invoke(branch,cause);
    internal Action<InputEvent>? GlobalInputPushed {get;set;}
    internal Func<Viewport,Image?>? ViewportReadback {get;set;}
    internal Window? ResizingEmbeddedWindow {get;set;}
    internal Action<Window>? NativeWindowEntered {get;set;}
    internal Action<Window>? NativeWindowExited {get;set;}
    public PopupMenu? ActivePopup {get;internal set;}
    public PopupPanel? ActivePopupPanel {get;internal set;}
    private readonly List<Window> _embeddedWindows=[];
    private readonly Dictionary<Window,Window> _nativeModals=[];
    internal void SetNativeModal(Window owner,Window? child)
    {
        if(child is null)_nativeModals.Remove(owner);
        else _nativeModals[owner]=child;
    }
    internal Window? FocusedEmbeddedWindow {get;private set;}
    private Window? _notifiedEmbeddedFocus;
    private bool _notifyingEmbeddedFocus;
    internal void FocusEmbedded(Window? window)
    {
        if(FocusedEmbeddedWindow==window)return;
        FocusedEmbeddedWindow=window;
        Control.InvalidateSharedLayout();Changed();
        if(_notifyingEmbeddedFocus)return;
        _notifyingEmbeddedFocus=true;
        try
        {
            // Signal handlers can hide or raise windows; always continue from the latest target.
            while(_notifiedEmbeddedFocus!=FocusedEmbeddedWindow)
            {
                var previous=_notifiedEmbeddedFocus;
                _notifiedEmbeddedFocus=null;
                previous?.NotifyFocus(false);
                var target=FocusedEmbeddedWindow;
                _notifiedEmbeddedFocus=target;
                target?.NotifyFocus(true);
            }
        }
        finally{_notifyingEmbeddedFocus=false;}
    }
    internal void RaiseEmbedded(Window window)
    {
        if(!window.Visible||window.GetTree()!=this)return;
        if(_embeddedWindows.Count==0||_embeddedWindows[^1]!=window)
        {
            _embeddedWindows.Remove(window);_embeddedWindows.Add(window);Changed();
        }
        if(!window.Unfocusable)FocusEmbedded(window);
    }
    internal void RemoveEmbedded(Window window)
    {
        if(!_embeddedWindows.Remove(window))return;
        if(FocusedEmbeddedWindow==window)FocusEmbedded(_embeddedWindows.LastOrDefault(w=>w.Visible&&!w.Unfocusable));
        Changed();
    }
    internal Window? EmbeddedAt(Vector2 point)=>_embeddedWindows.LastOrDefault(window=>
        new Rect2(window.Position.X,window.Position.Y-window.FrameHeaderHeight,window.Size.X,window.Size.Y+window.FrameHeaderHeight).HasPoint(point));
    internal bool CloseEmbeddedPopupOutside(Vector2 point)
    {
        if(FocusedEmbeddedWindow is not {PopupWindow:true,Exclusive:false} popup||EmbeddedAt(point)==popup)return false;
        popup.Hide();return true;
    }

    internal int EmbeddedLayer(Window window)=>4_000+Math.Clamp(_embeddedWindows.IndexOf(window),0,999);
    private readonly List<AcceptDialog> _dialogs=[];
    public AcceptDialog? TopDialog=>_dialogs.Count==0?null:_dialogs[^1];
    internal bool IsTopDialog(AcceptDialog dialog)
    {
        var surface=NativeInputSurface(dialog);
        return _dialogs.LastOrDefault(window=>NativeInputSurface(window)==surface)==dialog;
    }
    public AcceptDialog? ActiveDialog
    {
        get{for(int i=_dialogs.Count-1;i>=0;i--)if(_dialogs[i].Exclusive)return _dialogs[i];return null;}
    }
    internal void PushDialog(AcceptDialog dialog)
    {
        var surface=NativeInputSurface(dialog);
        if(ActivePopup is {} menu&&NativeInputSurface(menu)==surface)menu.ClosePopup(false);
        if(ActivePopupPanel is {} popup&&NativeInputSurface(popup)==surface)popup.Hide();
        _dialogs.Remove(dialog);_dialogs.Add(dialog);OrderDialogs();
    }
    internal void RemoveDialog(AcceptDialog dialog)
    {if(_dialogs.Remove(dialog))OrderDialogs();}
    private void OrderDialogs()
    {
        for(int i=0;i<_dialogs.Count;i++)_dialogs[i].OverlayLayer=5_000+Math.Min(i,4_900);
        Changed();Control.InvalidateSharedLayout();
    }
    private Window NativeInputSurface(Node node)=>node.NativeWindowOwner()??Root;
    internal bool IsNativeModalBlocked(Node node)=>_nativeModals.ContainsKey(NativeInputSurface(node));

    public bool AllowsModalInput(Node node)
    {
        var surface=NativeInputSurface(node);
        // The owner surface cannot bypass its native modal by opening an embedded
        // dialog or popup. A modal on another surface must not capture input here.
        if(_nativeModals.ContainsKey(surface))return false;
        if(ActivePopup is {} menu&&NativeInputSurface(menu)==surface)
            return node==menu||menu.IsAncestorOf(node);
        if(ActivePopupPanel is {} popup&&NativeInputSurface(popup)==surface)
            return node==popup||popup.IsAncestorOf(node);

        var dialog=_dialogs.LastOrDefault(window=>window.Exclusive&&NativeInputSurface(window)==surface);
        if(dialog is null)
        {
            var modal=_embeddedWindows.LastOrDefault(window=>window.Visible&&window.Exclusive&&NativeInputSurface(window)==surface);
            return modal is null||ReferenceEquals(modal,node)||modal.IsAncestorOf(node);
        }
        for(Node? parent=node;parent is not null&&NativeInputSurface(parent)==surface;parent=parent.Parent)
            if(parent is AcceptDialog {Visible:true} window)return window.OverlayLayer>=dialog.OverlayLayer;
        return false;
    }
    public bool AutoAcceptQuit {get;set;}=true;
    public Node? CurrentScene{get;private set;}
    public long Revision{get;private set;}
    public bool IsDisposed {get;private set;}
    public static class SignalName
    {
        public const string ProcessFrame="process_frame",PhysicsFrame="physics_frame";
    }
    public event Action? SceneChanged,ProcessFrame,PhysicsFrame;
    private readonly HashSet<TaskCompletionSource> _frameWaiters=[];
    private readonly List<TaskCompletionSource> _postDrawWaiters=[];
    internal bool HasPostDrawWaiters=>_postDrawWaiters.Count!=0;
    internal Task WaitPostDraw()
    {
        if(IsDisposed)return Task.FromCanceled(new CancellationToken(true));
        var waiter=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _postDrawWaiters.Add(waiter);return waiter.Task;
    }
    internal void EmitPostDraw()
    {
        // Complete a snapshot so a continuation waiting for another draw never consumes this one twice.
        if(_postDrawWaiters.Count==0)return;
        var ready=_postDrawWaiters.ToArray();_postDrawWaiters.Clear();
        foreach(var waiter in ready)waiter.TrySetResult();
    }
    internal void EmitFrame(bool physics)
    {
        if(physics)PhysicsFrame?.Invoke();else ProcessFrame?.Invoke();
    }
    internal Task WaitFrame(string signal)
    {
        if(IsDisposed)return Task.FromCanceled(new CancellationToken(true));
        bool physics=signal==SignalName.PhysicsFrame;
        if(!physics&&signal!=SignalName.ProcessFrame)throw new NotSupportedException($"scene signal {signal}");
        var result=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _frameWaiters.Add(result);
        void Resume()
        {
            if(physics)PhysicsFrame-=Resume;else ProcessFrame-=Resume;
            _frameWaiters.Remove(result);result.TrySetResult();
        }
        if(physics)PhysicsFrame+=Resume;else ProcessFrame+=Resume;
        return result.Task;
    }
    public event Action<Node>? NodeAdded,NodeRemoved;
    internal void NotifyNodeAdded(Node node)=>NodeAdded?.Invoke(node);
    internal void NotifyNodeRemoved(Node node)=>NodeRemoved?.Invoke(node);
    internal Action<Control>? PrepareControl{get;set;}
    public Func<IAudioHost>? AudioHostFactory {get;set;}
    internal IAudioHost? InitializedAudioHost {get;set;}
    internal Func<string>? AudioDriverName {get;set;}
    public bool QuitRequested{get;private set;}
    public int ExitCode{get;private set;}
    public SceneTree(Func<string,PackedScene?> loader,Func<string,Texture2D?>? loadTexture=null,Func<string,Shader?>? loadShader=null)
    {
        _loader=loader;_loadTexture=loadTexture;_loadShader=loadShader;Active=this;
        Root=new(){Name="root",Tree=this,ReadyInTree=true,ReadyNotified=true};
    }
    public void Quit(int exitCode=0){QuitRequested=true;ExitCode=exitCode;}
    public Func<FileDialogRequest,Action<FileDialogResult>,bool>? ShowNativeFileDialog {get;set;}
    internal void Changed()=>Revision++;
    internal void NotifyWindowFocus(Window window,bool focused)=>
        NotifyNodes(window,focused?Node.NotificationWMWindowFocusIn:Node.NotificationWMWindowFocusOut,skipChildWindows:true);
    public void NotifyApplicationFocus(bool focused)
    {
        var menu=ActivePopup;
        var panel=ActivePopupPanel;
        NotifyNodes(Root,focused?Node.NotificationApplicationFocusIn:Node.NotificationApplicationFocusOut);
        if(focused)return;
        if(menu==ActivePopup)menu?.ClosePopup(false);
        if(panel==ActivePopupPanel)panel?.Hide();
    }
    private void NotifyNodes(Node start,int what,bool skipChildWindows=false)
    {
        Visit(start);
        void Visit(Node node)
        {
            if(node.Tree!=this)return;
            var children=node.Children;
            node._Notification(what);
            foreach(var child in children)
                if(child.Parent==node&&(!skipChildWindows||child is not Window))Visit(child);
        }
    }
    internal PackedScene? GetScene(string path)=>_loader(path);
    public Font? ProjectFont {get;private set;}
    internal Func<Font>? GetEngineDefaultFont {get;set;}
    public Theme? ProjectTheme {get;set;}
    private Font? _projectFontResource,_projectFontBase;
    public void BindProjectFont(Font font,Font resource)
    {
        ProjectFont=font;_projectFontResource=resource;_projectFontBase=resource is FontVariation wrapper?wrapper.BaseFont:resource;
    }
    private readonly Dictionary<string,WeakReference<Resource>> _namedResources=new(StringComparer.Ordinal);
    internal Resource? CachedResource(string path)
    {
        if(!_namedResources.TryGetValue(path,out var reference))return null;
        if(reference.TryGetTarget(out var item)&&GodotObject.IsInstanceValid(item))return item;
        _namedResources.Remove(path);return null;
    }
    internal void InvalidateCachedResource(string path)
    {
        CachedResource(path)?.Relinquish(path);
        _namedResources.Remove(path);
    }
    internal void ForgetResource(string path,Resource item)
    {
        if(CachedResource(path)==item)_namedResources.Remove(path);
    }
    internal void RememberResource(string path,Resource item,bool replace)
    {
        if(_namedResources.ContainsKey(path))
        {
            var previous=CachedResource(path);
            if(replace||previous is null)
            {
                if(previous!=item)previous?.Relinquish(path);
                _namedResources[path]=new(item);
            }
            return;
        }
        if(_namedResources.Count>=4096)
            foreach(var key in _namedResources.Where(p=>!p.Value.TryGetTarget(out var old)||!GodotObject.IsInstanceValid(old)).Select(p=>p.Key).ToArray())
                _namedResources.Remove(key);
        if(_namedResources.Count>=4096)
        {
            if(replace)throw new InvalidOperationException("managed resource path count exceeds profile limit");
            return;
        }
        _namedResources[path]=new(item);
    }
    internal Func<string,VideoStream?>? ResolveVideoStream {get;set;}
    public Func<string,AnimationLibrary?>? ResolveAnimationLibrary {get;set;}
    internal Func<string,bool,bool>? MountAssetPack {get;set;}
    public Func<string,bool>? IsPackResource {get;set;}
    internal bool HasResource(string path)
    {
        if(CachedResource(path) is not null||_projectFontResource?.ResourcePath==path||_projectFontBase?.ResourcePath==path)return true;
        return IsPackResource?.Invoke(path)??ResolveResource(path) is not null;
    }
    internal Resource? GetResource(string path)
    {
        if(CachedResource(path) is {} cached)return cached;
        var item=ResolveResource(path);
        if(!GodotObject.IsInstanceValid(item))return null;
        if(item!.ResourcePath.Length==0)item.ResourcePath=path;
        RememberResource(path,item,replace:false);return item;
    }
    private Resource? ResolveResource(string path)
    {
        if(_projectFontResource is { } font&&font.ResourcePath==path)return font;
        if(_projectFontBase is {} baseFont&&baseFont.ResourcePath==path)return baseFont;
        return (Resource?)GetScene(path)??(Resource?)_loadTexture?.Invoke(path)??(Resource?)_loadShader?.Invoke(path)??(Resource?)ResolveAnimationLibrary?.Invoke(path)??ResolveVideoStream?.Invoke(path);
    }
    internal void Defer(Action a)=>_deferred.Enqueue(a);
    internal void Queue(Node n)=>_free.Enqueue(n);
    public void Start(Node scene)
    {
        if(CurrentScene is not null)throw new InvalidOperationException("already started");
        CurrentScene=scene;Root.AddChild(scene);
    }
    public Error ChangeSceneToFile(string path)
    {
        var scene=ResourceLoader.Load<PackedScene>(this,path);
        return scene is null?Error.CantOpen:ChangeSceneToPacked(scene);
    }
    public Error ChangeSceneToPacked(PackedScene? scene)
    {
        if(scene is null)return Error.CantOpen;
        var incoming=scene.Instantiate();
        _pending?.Release();
        _pending=incoming;
        if(CurrentScene is {} old)
        {
            CurrentScene=null;
            Root.RemoveChild(old);
            _free.Enqueue(old);
        }
        return Error.Ok;
    }
    public void Flush()
    {
        int budget=1024;
        while(_deferred.TryDequeue(out var a))
        {
            if(--budget<0)throw new InvalidOperationException("deferred call budget exceeded");
            a();
        }
        while(_free.TryDequeue(out var node))
        {
            if(CurrentScene==node)CurrentScene=null;
            node.Release();
        }
        if(_pending is {} incoming)
        {
            _pending=null;CurrentScene=incoming;Root.AddChild(incoming);
            if(CurrentScene==incoming)SceneChanged?.Invoke();
        }
    }
    public void Dispose()
    {
        if(IsDisposed)return;
        Root.Release();_pending?.Release();FrameUpdates.Clear();InputUpdates.Clear();
        IsDisposed=true;ProcessFrame=null;PhysicsFrame=null;ViewportInputPushed=null;GuiBranchUnavailable=null;GlobalInputPushed=null;ViewportReadback=null;PrepareControl=null;ResizingEmbeddedWindow=null;
        foreach(var wait in _frameWaiters)wait.TrySetCanceled();
        _frameWaiters.Clear();
        foreach(var wait in _postDrawWaiters)wait.TrySetCanceled();
        _postDrawWaiters.Clear();
        while(_free.TryDequeue(out var node))node.Release();
        _deferred.Clear();_namedResources.Clear();
        foreach(var tween in _tweens)tween.Kill();
        foreach(var timer in _timers)timer.Discard();
        _tweens.Clear();_timers.Clear();CurrentScene=null;
        if(Active==this)Active=null;
    }
}
