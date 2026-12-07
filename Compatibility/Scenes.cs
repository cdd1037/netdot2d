namespace Godot;

public enum Error { Ok,Failed,Unavailable,FileNotFound=7,FileUnrecognized=15,FileCorrupt=16,CantOpen=19 }
public sealed class PackedScene(Func<Node> instantiate)
{
    public Node Instantiate()=>instantiate();
    public T Instantiate<T>() where T:Node=>(T)Instantiate();
}
public static class ResourceLoader
{
    public static T? Load<T>(string path) where T:class=>SceneTree.Active?.GetResource(path) as T;
}
public readonly record struct Callable(Action Handler)
{
    public static Callable From(Action a)=>new(a);
    public void CallDeferred()=>(SceneTree.Active??throw new InvalidOperationException("no active tree")).Defer(Handler);
}
public sealed class SceneTree : GodotObject,IDisposable
{
    private readonly Func<string,PackedScene?> _loader;
    private readonly Func<string,Texture2D?>? _loadTexture;
    private readonly Func<string,Shader?>? _loadShader;
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _deferred=new();
    private readonly Queue<Node> _free=[];
    private Node? _pending;
    private readonly List<Tween> _tweens=[];
    private readonly List<SceneTreeTimer> _timers=[];
    public bool Paused {get;set;}
    internal string ClipboardText {get;set;}="";
    public Tween CreateTween(){var tween=new Tween();_tweens.Add(tween);return tween;}
    public SceneTreeTimer CreateTimer(double timeSec,bool processAlways=true,bool processInPhysics=false,bool ignoreTimeScale=false)
    {
        if(!double.IsFinite(timeSec)||timeSec<0)throw new ArgumentOutOfRangeException(nameof(timeSec));
        var timer=new SceneTreeTimer(timeSec,processInPhysics,processAlways);_timers.Add(timer);return timer;
    }
    internal void AdvanceScheduled(double delta,bool physics)
    {
        int timerCount=_timers.Count;
        for(int i=0;i<timerCount;i++)
            if(_timers[i].Physics==physics&&(!Paused||_timers[i].ProcessAlways)&&!_timers[i].Advance(delta))
            {_timers.RemoveAt(i--);timerCount--;}
        int tweenCount=_tweens.Count;
        for(int i=0;i<tweenCount;i++)
            if((_tweens[i].ProcessMode==Tween.TweenProcessMode.Physics)==physics&&!_tweens[i].Advance(delta,this))
            {_tweens.RemoveAt(i--);tweenCount--;}
    }
    private readonly List<Camera2D> _cameras=[];
    internal Camera2D? Camera {get;private set;}
    private Vector2 _viewportSize;
    public Vector2 ViewportSize
    {
        get=>_viewportSize;
        set{if(_viewportSize!=value){_viewportSize=value;Root.EmitSizeChanged();}}
    }
    internal void AddCamera(Camera2D camera){_cameras.Add(camera);SelectCamera();}
    internal void RemoveCamera(Camera2D camera){_cameras.Remove(camera);SelectCamera();}
    internal void MakeCurrent(Camera2D camera)
    {
        if(camera.Enabled&&_cameras.Contains(camera))Camera=camera;
    }
    internal void SelectCamera()
    {
        if(Camera is {Enabled:true} current&&_cameras.Contains(current))return;
        Camera=_cameras.FirstOrDefault(c=>c.Enabled);
    }
    public Transform2D CanvasTransform => Camera?.View(ViewportSize)??Transform2D.Identity;
    public static SceneTree? Active {get;private set;}
    public Window Root {get;}
    public PopupMenu? ActivePopup {get;internal set;}
    private readonly List<AcceptDialog> _dialogs=[];
    public AcceptDialog? TopDialog=>_dialogs.Count==0?null:_dialogs[^1];
    public AcceptDialog? ActiveDialog
    {
        get{for(int i=_dialogs.Count-1;i>=0;i--)if(_dialogs[i].Exclusive)return _dialogs[i];return null;}
    }
    internal void PushDialog(AcceptDialog dialog)
    {
        ActivePopup?.ClosePopup(false);
        _dialogs.Remove(dialog);_dialogs.Add(dialog);OrderDialogs();
    }
    internal void RemoveDialog(AcceptDialog dialog)
    {if(_dialogs.Remove(dialog))OrderDialogs();}
    private void OrderDialogs()
    {
        for(int i=0;i<_dialogs.Count;i++)_dialogs[i].OverlayLayer=5_000+Math.Min(i,4_900);
        Changed();Control.InvalidateLayout();
    }
    public bool AllowsModalInput(Node node)
    {
        if(ActivePopup is {} menu)return node==menu||menu.IsAncestorOf(node);
        if(ActiveDialog is not {} dialog)return true;
        for(Node? parent=node;parent is not null;parent=parent.Parent)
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
    public Action<Node>? PrepareAttach{get;set;}
    public Func<IAudioHost>? AudioHostFactory {get;set;}
    public bool QuitRequested{get;private set;}
    public int ExitCode{get;private set;}
    public SceneTree(Func<string,PackedScene?> loader,Func<string,Texture2D?>? loadTexture=null,Func<string,Shader?>? loadShader=null)
    {
        _loader=loader;_loadTexture=loadTexture;_loadShader=loadShader;Active=this;
        Root=new(){Name="root",Tree=this,ReadyInTree=true};
    }
    public void Quit(int exitCode=0){QuitRequested=true;ExitCode=exitCode;}
    public Func<FileDialogRequest,Action<FileDialogResult>,bool>? ShowNativeFileDialog {get;set;}
    internal void Changed()=>Revision++;
    public void NotifyWindowFocus(bool focused)=>NotifyNodes(focused?Node.NotificationWMWindowFocusIn:Node.NotificationWMWindowFocusOut);
    public void NotifyApplicationFocus(bool focused)=>NotifyNodes(focused?Node.NotificationApplicationFocusIn:Node.NotificationApplicationFocusOut);
    private void NotifyNodes(int what)
    {
        Visit(Root);
        void Visit(Node node)
        {
            if(node.Tree!=this)return;
            var children=node.Children;
            node._Notification(what);
            foreach(var child in children)
                if(child.Parent==node)Visit(child);
        }
    }
    internal PackedScene? GetScene(string path)=>_loader(path);
    public Font? ProjectFont {get;private set;}
    private Font? _projectFontResource,_projectFontBase;
    public void BindProjectFont(Font font,Font resource)
    {
        ProjectFont=font;_projectFontResource=resource;_projectFontBase=resource is FontVariation wrapper?wrapper.BaseFont:resource;
    }
    private readonly Dictionary<string,WeakReference<Texture2D>> _namedManagedTextures=new(StringComparer.Ordinal);
    internal void NameTexture(Texture2D texture,string oldPath,string path)
    {
        if(_namedManagedTextures.TryGetValue(oldPath,out var old)&&old.TryGetTarget(out var previous)&&previous==texture)
            _namedManagedTextures.Remove(oldPath);
        if(_namedManagedTextures.Count>=4096)
            foreach(var key in _namedManagedTextures.Where(p=>!p.Value.TryGetTarget(out var item)||!GodotObject.IsInstanceValid(item)).Select(p=>p.Key).ToArray())
                _namedManagedTextures.Remove(key);
        if(_namedManagedTextures.Count>=4096&&!_namedManagedTextures.ContainsKey(path))
            throw new InvalidOperationException("managed texture path count exceeds profile limit");
        _namedManagedTextures[path]=new(texture);
    }
    internal object? GetResource(string path)
    {
        if(_namedManagedTextures.TryGetValue(path,out var alias))
        {
            if(alias.TryGetTarget(out var texture)&&GodotObject.IsInstanceValid(texture))return texture;
            _namedManagedTextures.Remove(path);
        }
        if(_projectFontResource is { } font&&font.ResourcePath==path)return font;
        if(_projectFontBase is {} baseFont&&baseFont.ResourcePath==path)return baseFont;
        return (object?)GetScene(path)??(object?)_loadTexture?.Invoke(path)??_loadShader?.Invoke(path);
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
        var scene=_loader(path);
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
        Root.Release();_pending?.Release();
        IsDisposed=true;ProcessFrame=null;PhysicsFrame=null;
        foreach(var wait in _frameWaiters)wait.TrySetCanceled();
        _frameWaiters.Clear();
        while(_free.TryDequeue(out var node))node.Release();
        _deferred.Clear();_namedManagedTextures.Clear();
        foreach(var tween in _tweens)tween.Kill();
        _tweens.Clear();_timers.Clear();CurrentScene=null;
        if(Active==this)Active=null;
    }
}
