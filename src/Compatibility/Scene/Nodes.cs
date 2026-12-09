namespace Godot;

public enum PropertyHint { None=0,Range=1 }

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class ExportAttribute(PropertyHint hint=PropertyHint.None,string hintString="") : Attribute
{
    public PropertyHint Hint {get;}=hint;
    public string HintString {get;}=hintString;
}

public record struct Vector2(float X, float Y)
{
    public static Vector2 Zero => default;
    public static Vector2 One => new(1,1);
    public static Vector2 Up=>new(0,-1);
    public static Vector2 Down=>new(0,1);
    public static Vector2 Left=>new(-1,0);
    public static Vector2 Right=>new(1,0);
    public static Vector2 operator -(Vector2 a)=>new(-a.X,-a.Y);
    public static explicit operator Vector2I(Vector2 a)=>new((int)a.X,(int)a.Y);
    public readonly Vector2 Max(Vector2 other)=>new(MathF.Max(X,other.X),MathF.Max(Y,other.Y));
    public readonly Vector2 Min(Vector2 other)=>new(MathF.Min(X,other.X),MathF.Min(Y,other.Y));
    public readonly Vector2 Clamp(Vector2 min,Vector2 max)=>new(Math.Clamp(X,min.X,max.X),Math.Clamp(Y,min.Y,max.Y));
    public readonly Vector2 Round()=>new(Mathf.Round(X),Mathf.Round(Y));
    public readonly float Length()=>MathF.Sqrt(X*X+Y*Y);
    public readonly Vector2 Floor()=>new(MathF.Floor(X),MathF.Floor(Y));
    public readonly Vector2 Ceil()=>new(MathF.Ceiling(X),MathF.Ceiling(Y));
    public readonly Vector2 Abs()=>new(MathF.Abs(X),MathF.Abs(Y));
    public static Vector2 operator *(Vector2 a,Vector2 b)=>new(a.X*b.X,a.Y*b.Y);
    public static Vector2 operator /(Vector2 a,Vector2 b)=>new(a.X/b.X,a.Y/b.Y);
    public readonly float DistanceSquaredTo(Vector2 to)
    {
        var d=to-this;
        return d.X*d.X+d.Y*d.Y;
    }
    public readonly float DistanceTo(Vector2 to)=>MathF.Sqrt(DistanceSquaredTo(to));
    public readonly Vector2 Lerp(Vector2 to,float weight)=>this+(to-this)*weight;
    public readonly bool IsEqualApprox(Vector2 other)=>Mathf.IsEqualApprox(X,other.X)&&Mathf.IsEqualApprox(Y,other.Y);
    public static Vector2 operator -(Vector2 a, Vector2 b)=>new(a.X-b.X,a.Y-b.Y);
    public static Vector2 operator *(float a,Vector2 b)=>b*a;
    public static Vector2 operator *(Vector2 a,float b)=>new(a.X*b,a.Y*b);
    public static Vector2 operator /(Vector2 a,float b)=>new(a.X/b,a.Y/b);
    public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.X+b.X,a.Y+b.Y);
}

public static partial class Mathf
{
    public const float Pi=MathF.PI,Tau=MathF.Tau;
    public static float Lerp(float from,float to,float weight)=>from+(to-from)*weight;
    public static double Clamp(double value,double min,double max)=>Math.Clamp(value,min,max);
    public static float Max(float a,float b)=>MathF.Max(a,b);
    public static double Max(double a,double b)=>Math.Max(a,b);
    public static int Max(int a,int b)=>Math.Max(a,b);
    public static int Min(int a,int b)=>Math.Min(a,b);
    public static float Min(float a,float b)=>MathF.Min(a,b);
    public static double Min(double a,double b)=>Math.Min(a,b);
    public static float Abs(float value)=>MathF.Abs(value);
    public static double Abs(double value)=>Math.Abs(value);
    public static int Abs(int value)=>Math.Abs(value);
    public static float Floor(float value)=>MathF.Floor(value);
    public static double Floor(double value)=>Math.Floor(value);
    public static float Ceil(float value)=>MathF.Ceiling(value);
    public static double Ceil(double value)=>Math.Ceiling(value);
    public static float Round(float value)=>MathF.Round(value,MidpointRounding.AwayFromZero);
    public static double Round(double value)=>Math.Round(value,MidpointRounding.AwayFromZero);
    public static int RoundToInt(double value)=>(int)Math.Round(value,MidpointRounding.AwayFromZero);
    public static bool IsZeroApprox(float value)=>MathF.Abs(value)<1e-5f;
    public static bool IsEqualApprox(float a,float b)=>a==b||MathF.Abs(a-b)<MathF.Max(1e-5f,MathF.Abs(a)*1e-5f);
    public static float LinearToDb(float linear)=>20*MathF.Log10(linear);
    public static float DbToLinear(float db)=>MathF.Pow(10,db/20);
    public static float DegToRad(float degrees)=>degrees*(MathF.PI/180);
    public static int CeilToInt(float value)=>(int)MathF.Ceiling(value);
    public static int FloorToInt(float value)=>(int)MathF.Floor(value);
}

public static class GD
{
    public static void Print(string message)=>Console.WriteLine(message);
    public static void PushWarning(string message)=>Console.Error.WriteLine("WARNING: "+message);
    public static void PushError(string message)=>Console.Error.WriteLine(message);
    public static T? Load<T>(string path) where T:class=>ResourceLoader.Load<T>(path);
    public static WeakRef? WeakRef(GodotObject? item)=>GodotObject.WeakRef(item);
    public static double RandRange(double from,double to)=>from+(to-from)*Random.Shared.NextDouble();
    public static float Randf()=>Random.Shared.NextSingle();
}

public class GodotObject
{
    private static long _nextId;
    private readonly ulong _instanceId=(ulong)Interlocked.Increment(ref _nextId);
    public ulong GetInstanceId()=>_instanceId;
    public Error EmitSignal(string signal,params object?[] args)=>
        DispatchGeneratedSignal(signal,args)?Error.Ok:Error.Unavailable;
    protected virtual bool DispatchGeneratedSignal(string name,object?[] args)=>false;
    public static WeakRef? WeakRef(GodotObject? item)=>IsInstanceValid(item)?new(item!):null;
    public static bool IsInstanceValid(GodotObject? item)=>item is not (null or Node {IsFreed:true} or Resource {Disposed:true} or TreeItem {Current:false} or SceneTree {IsDisposed:true});
}

public partial class Node:GodotObject
{
    public const int NotificationApplicationFocusIn=2016,NotificationApplicationFocusOut=2017;
    public const int NotificationApplicationResumed=2014,NotificationApplicationPaused=2015;
    public const int NotificationWMWindowFocusIn=1004,NotificationWMWindowFocusOut=1005;
    public virtual void _Notification(int what){}
    public string Name {get;set;}="";
    public Node? Owner {get;set;}
    public bool UniqueNameInOwner {get;set;}
    internal SceneTree? Tree;
    public enum ProcessModeEnum { Inherit,Pausable,WhenPaused,Always,Disabled }
    private ProcessModeEnum _processMode;
    private Node? _processOwner;
    private Window? _windowScope;

    public ProcessModeEnum ProcessMode
    {
        get=>_processMode;
        set
        {
            if(_processMode==value)return;
            bool hadOwner=_processMode!=ProcessModeEnum.Inherit;
            _processMode=value;
            if(Tree is {} tree&&hadOwner!=(value!=ProcessModeEnum.Inherit))
                UpdateProcessOwner(tree,value==ProcessModeEnum.Inherit?Parent?._processOwner:this);
        }
    }

    // Only the identity of the inherited owner is cached. Its mode, tree
    // pause state and window visibility are read at the time of each query.
    private void UpdateProcessOwner(SceneTree tree,Node? owner)
    {
        _processOwner=owner;
        foreach(var child in _children)
            if(child.Tree==tree&&child._processMode==ProcessModeEnum.Inherit)
                child.UpdateProcessOwner(tree,owner);
    }

    internal void EnterAncestorScopes(SceneTree tree)
    {
        _processOwner=_processMode==ProcessModeEnum.Inherit?Parent?._processOwner:this;
        _windowScope=this is Window window&&this!=tree.Root?window:Parent?._windowScope;
    }
    internal void LeaveAncestorScopes(){_processOwner=null;_windowScope=null;}

    public bool CanProcess()
    {
        if(Tree is not {} tree||(_windowScope is {} window&&!IsWindowChainVisible(window)))return false;
        var mode=_processOwner?._processMode??ProcessModeEnum.Inherit;
        return mode switch
        {
            ProcessModeEnum.Always=>true,
            ProcessModeEnum.Disabled=>false,
            ProcessModeEnum.WhenPaused=>tree.Paused,
            _=>!tree.Paused
        };
    }
    internal bool Freed,Queued;
    public SceneTree? GetTree()=>Tree;
    public Task ToSignal(GodotObject? source,string signal)=>source switch
    {
        SceneTree scene=>scene.WaitFrame(signal),
        RenderingServer when signal==RenderingServer.SignalName.FramePostDraw && Tree is {} tree=>tree.WaitPostDraw(),
        SceneTreeTimer timer when signal==SceneTreeTimer.SignalName.Timeout=>timer.WaitTimeout(),
        Tween tween when signal==Tween.SignalName.Finished=>tween.WaitFinished(),
        AnimationMixer mixer when signal==AnimationMixer.SignalName.AnimationFinished=>WaitAnimationFinished(mixer),
        _=>throw new NotSupportedException($"signal {signal} is not in the frame profile")
    };
    private static Task WaitAnimationFinished(AnimationMixer mixer)
    {
        var wait=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if(mixer.IsFreed)return wait.Task;
        mixer.AnimationFinished+=OnFinished;
        mixer.TreeExiting+=Detach;
        return wait.Task;
        void OnFinished(string _) {Detach();wait.TrySetResult();}
        void Detach() {mixer.AnimationFinished-=OnFinished;mixer.TreeExiting-=Detach;}
    }
    internal Window? NativeWindowOwner()=>FindWindowOwner(nativeOnly:true);

    private Window? FindWindowOwner(bool nativeOnly)
    {
        if(Tree is not null)
        {
            for(var window=_windowScope;window is not null;window=window.Parent?._windowScope)
                if(window.UsesNativeSurface||(!nativeOnly&&window.ManagedEmbedded))return window;
        }
        else
        {
            for(Node? n=this;n is not null;n=n.Parent)
                if(n is Window window&&(window.UsesNativeSurface||(!nativeOnly&&window.ManagedEmbedded)))return window;
        }
        return null;
    }

    internal Viewport? SurfaceViewport;
    public Viewport? GetViewport()=>SurfaceViewport??Tree?.Root;
    // GUI focus tables are refreshed when a new subtree is attached, just before _EnterTree.
    internal Viewport? ProspectiveViewport()
    {
        for(Node? node=this;node is not null;node=node.Parent)
        {
            if(node.GetViewport() is {} entered)return entered;
            if(node is SubViewport view)return view;
            if(node is Window {UsesNativeSurface:true} window)return window;
        }
        return null;
    }
    public Window? GetWindow()=>FindWindowOwner(nativeOnly:false)??Tree?.Root;
    public Tween CreateTween()=>(Tree??throw new InvalidOperationException("CreateTween requires a node in the tree")).CreateTween().BindNode(this);
    public bool IsInsideTree()=>Tree is not null;
    public bool IsDialogBranchVisible()
    {
        if(Tree is not null)return _windowScope is null||IsWindowChainVisible(_windowScope);
        for(Node? n=this;n is not null;n=n.Parent)
            if(n is Window window&&IsWindowBlockingVisibility(window))return false;
        return true;
    }

    // Traverse only window ancestors. Include currently unmanaged windows so a
    // surface kind or visibility change never invalidates the cached ancestry.
    private static bool IsWindowChainVisible(Window window)
    {
        for(Window? w=window;w is not null;w=w.Parent?._windowScope)
            if(IsWindowBlockingVisibility(w))return false;
        return true;
    }
    private static bool IsWindowBlockingVisibility(Window w)=>
        (w is AcceptDialog or PopupPanel||w.ManagedEmbedded||w.UsesNativeSurface)&&!w.Visible;
    public bool IsQueuedForDeletion()=>Queued;
    public bool IsFreed=>Freed;
    public event Action? TreeExiting;
    public event Action? TreeExited;
    internal void NotifyTreeExited()=>TreeExited?.Invoke();
    internal void NotifyTreeExiting()=>TreeExiting?.Invoke();
    public void Free()=>Release();
    public enum InternalMode { Disabled,Front,Back }
    private InternalMode _internal;
    private Node[]? _publicChildren;
    public IReadOnlyList<Node> GetChildren(bool includeInternal=false)=>includeInternal?Children:(_publicChildren??=_children.Where(c=>c._internal==InternalMode.Disabled).ToArray());
    public int GetChildCount(bool includeInternal=false)=>GetChildren(includeInternal).Count;
    public Node GetChild(int index)
    {
        var children=GetChildren();
        return children[index<0?children.Count+index:index];
    }
    public int GetIndex(bool includeInternal=false)
    {
        if(Parent is null)return -1;
        var children=includeInternal?Parent.Children:Parent._children.Where(c=>c._internal==_internal).ToArray();
        for(int i=0;i<children.Count;i++)if(children[i]==this)return i;
        return -1;
    }
    public bool IsAncestorOf(Node node)
    {
        for(var parent=node.Parent;parent is not null;parent=parent.Parent)if(parent==this)return true;
        return false;
    }
    public void MoveChild(Node child,int index)
    {
        if(child.Parent!=this)throw new InvalidOperationException("not a child");
        int first=_children.FindIndex(n=>n._internal==child._internal);
        int count=_children.Count(n=>n._internal==child._internal);
        if(index<0)index+=count;
        if(index==count)index--;
        if((uint)index>=(uint)count)throw new ArgumentOutOfRangeException(nameof(index));
        int oldIndex=_children.IndexOf(child),newIndex=first+index;
        if(newIndex==oldIndex)return;
        _children.RemoveAt(oldIndex);_children.Insert(newIndex,child);
        UpdateFrameSiblingOrder(Math.Min(oldIndex,newIndex));
        Tree?.FrameUpdates.OrderChanged();
        InvalidateChildren();Tree?.Changed();
    }
    private void UpdateFrameSiblingOrder(int start)
    {
        for(int i=start;i<_children.Count;i++)_children[i].FrameSiblingOrder=i;
    }
    private void InvalidateChildren(){_snapshot=null;_publicChildren=null;if(this is TabContainer tabs)tabs.PagesChanged();}
    public T GetChild<T>(int index) where T:Node=>(T)GetChild(index);
    public Node? Parent {get;private set;}
    public Node? GetParent()=>Parent;
    public T? GetParent<T>() where T:Node=>Parent as T;
    public IReadOnlyList<Node> Children=>_snapshot??=_children.ToArray();
    private Node[]? _snapshot;
    private readonly List<Node> _children=[];
    internal bool ReadyNotified,ReadyInTree;
    public bool IsNodeReady()=>ReadyInTree;
    public event Action? Ready;
    internal void NotifyReady()=>Ready?.Invoke();
    public void Attach(string name,Node? parent)
    {
        if(Freed||Parent is not null||Tree is not null||string.IsNullOrEmpty(name)||name.Contains('/')||
           parent?._children.Any(c=>c.Name==name)==true)
            throw new InvalidOperationException($"Invalid child name or attachment: {name}");
        for(var p=parent;p is not null;p=p.Parent)if(p==this)throw new InvalidOperationException("node cycle");
        Name=name;Parent=parent;
        if(parent is not null)
        {
            int next=parent._children.FindIndex(c=>InternalOrder(c._internal)>InternalOrder(_internal));
            if(next<0){FrameSiblingOrder=parent._children.Count;parent._children.Add(this);}
            else {parent._children.Insert(next,this);parent.UpdateFrameSiblingOrder(next);}
            parent.InvalidateChildren();
        }
    }
    private static int InternalOrder(InternalMode mode)=>mode==InternalMode.Front?0:mode==InternalMode.Disabled?1:2;
    public void AddChild(Node child,bool forceReadableName=false,InternalMode @internal=InternalMode.Disabled)
    {
        ArgumentNullException.ThrowIfNull(child);
        string name=string.IsNullOrEmpty(child.Name)?child.GetType().Name:child.Name;
        string unique=name;
        for(int n=2;_children.Any(c=>c.Name==unique);n++)unique=$"{name}{n}";
        if(child.Parent is not null||child.Tree is not null||child.Freed)throw new InvalidOperationException("child already attached or freed");
        child._internal=@internal;child.Attach(unique,this);
        if(Tree is {} tree)
        {
            SceneLifecycle.SelectWindowSurfaces(child,tree);
            tree.Changed();
            tree.PrepareAttach?.Invoke(child);
            SceneLifecycle.Start(child,tree);
        }
    }
    public void Reparent(Node newParent,bool keepGlobalTransform=true)
    {
        ArgumentNullException.ThrowIfNull(newParent);
        var old=Parent??throw new InvalidOperationException("Reparent requires an existing parent");
        if(newParent==old)return;
        if(newParent==this||IsAncestorOf(newParent)||newParent.IsFreed||newParent.IsQueuedForDeletion()||IsQueuedForDeletion())
            throw new InvalidOperationException("invalid reparent target");
        var transform=keepGlobalTransform&&this is Node2D moved?moved.GlobalTransform:(Transform2D?)null;
        var position=keepGlobalTransform&&this is Control control?control.GlobalPosition:(Vector2?)null;
        var kind=_internal;
        old.RemoveChild(this);
        newParent.AddChild(this,@internal:kind);
        if(transform is {} basis&&this is Node2D transformNode)transformNode.GlobalTransform=basis;
        if(position is {} origin&&this is Control controlNode)controlNode.PositionAfterReparent(origin);
        ClearForeignOwners(this);
        Control.InvalidateLayout();

        static void ClearForeignOwners(Node node)
        {
            if(node.Owner is {} owner&&!owner.IsAncestorOf(node))node.Owner=null;
            foreach(var child in node.Children)ClearForeignOwners(child);
        }
    }
    public void RemoveChild(Node child)
    {
        if(child.Parent!=this)throw new InvalidOperationException("not a child");
        if(Tree is {} tree){SceneLifecycle.Exit(child);tree.Changed();}
        int index=_children.IndexOf(child);
        if(index>=0){_children.RemoveAt(index);UpdateFrameSiblingOrder(index);}
        child.Parent=null;InvalidateChildren();
    }
    public void QueueFree()
    {
        if(Queued||Freed)return;
        var target=Tree??SceneTree.Active??throw new InvalidOperationException("no active scene tree");
        Queued=true;target.Queue(this);
    }
    internal void Release()
    {
        if(Freed)return;
        if(Parent is {} p)p.RemoveChild(this);else if(Tree is not null)SceneLifecycle.Exit(this);
        foreach(var child in Children){child.Parent=null;child.Release();}
        _children.Clear();_snapshot=null;_publicChildren=null;Freed=true;Queued=false;
    }
    public T? GetNodeOrNull<T>(string path) where T:Node=>FindNode(path) as T;
    public T GetNode<T>(string path) where T:Node=>(T)(FindNode(path)??throw new KeyNotFoundException(path));
    private Node? FindNode(string path)
    {
        Node? node=this;
        var remaining=path.AsSpan(0,path.Length);
        while(node is not null)
        {
            int slash=remaining.IndexOf('/');
            var part=slash<0?remaining:remaining[..slash];
            if(part.SequenceEqual(".."))
                node=node.Parent;
            else if(!part.SequenceEqual("."))
                node=part.Length>0&&part[0]=='%'
                    ?FindOwnedUnique(node,part[1..])??(node.Owner is {} owner?FindOwnedUnique(owner,part[1..]):null)
                    :node.FindDirectChild(part);
            if(slash<0)return node;
            remaining=remaining[(slash+1)..];
        }
        return null;
    }
    private Node? FindDirectChild(ReadOnlySpan<char> name)
    {
        // The tree cannot change during this synchronous lookup. Use the ordered list
        // directly so renames and reparenting need no separate index or invalidation.
        foreach(var child in _children)
            if(child.Name is {} childName&&name.SequenceEqual(childName))return child;
        return null;
    }
    private static Node? FindOwnedUnique(Node owner,ReadOnlySpan<char> name)
    {
        foreach(var child in owner._children)
            if(FindOwnedUniqueBelow(child,owner,name) is {} found)return found;
        return null;
    }
    private static Node? FindOwnedUniqueBelow(Node node,Node owner,ReadOnlySpan<char> name)
    {
        if(node.Owner==owner&&node.UniqueNameInOwner&&node.Name is {} nodeName&&name.SequenceEqual(nodeName))
            return node;
        foreach(var child in node._children)
            if(FindOwnedUniqueBelow(child,owner,name) is {} found)return found;
        return null;
    }
    public virtual void _EnterTree(){}
    public virtual void _Ready(){}
    public virtual void _ExitTree(){}
    public double GetProcessDeltaTime()=>Engine.ProcessDelta;
    public virtual void _Process(double delta){}
    public virtual void _PhysicsProcess(double delta){}
    public virtual void _Input(InputEvent @event){}
    public virtual void _ShortcutInput(InputEvent @event){}
    public virtual void _UnhandledKeyInput(InputEvent @event){}
    public virtual void _UnhandledInput(InputEvent @event){}
    private bool _processShortcuts=true,_processUnhandledKeys=true;
    public void SetProcessShortcutInput(bool enable)=>_processShortcuts=enable;
    public void SetProcessUnhandledKeyInput(bool enable)=>_processUnhandledKeys=enable;
    public bool IsProcessingShortcutInput()=>_processShortcuts;
    public bool IsProcessingUnhandledKeyInput()=>_processUnhandledKeys;
    public bool IsProcessingInput(){return _processInput;}
    public bool IsProcessingUnhandledInput(){return _processUnhandledInput;}
    private bool _processInput=true,_processUnhandledInput=true;
    public void SetProcessInput(bool enable)=>_processInput=enable;
    public void SetProcessUnhandledInput(bool enable)=>_processUnhandledInput=enable;
    private int _processPriority;
    public int ProcessPriority
    {
        get=>_processPriority;
        set
        {
            if(value==_processPriority)return;
            _processPriority=value;
            if(FrameRegistration is { } r&&(r.IdleScript!=0||r.IdleInternal!=0))Tree?.FrameUpdates.Idle.OrderChanged();
        }
    }
    internal bool WantsProcess {get;private set;}=true;
    internal bool WantsPhysics {get;private set;}=true;
    public void SetProcess(bool enabled){if(WantsProcess!=enabled){WantsProcess=enabled;RefreshFrameUpdates();}}
    public void SetPhysicsProcess(bool enabled){if(WantsPhysics!=enabled){WantsPhysics=enabled;RefreshFrameUpdates();}}
    public bool IsProcessing()=>WantsProcess;
    public bool IsPhysicsProcessing()=>WantsPhysics;
}

internal static class SceneLifecycle
{
    internal static void SelectWindowSurfaces(Node root,SceneTree tree)
    {
        if(root is Window window && window!=tree.Root)
        {
            window.UsesNativeSurface=(window.ForceNative||!tree.Root.GuiEmbedSubwindows)&&window is not (AcceptDialog or FileDialog or PopupPanel);

        }
        foreach(var child in root.Children)SelectWindowSurfaces(child,tree);
    }
    internal static void Start(Node root,SceneTree tree)
    {
        Enter(root,tree);Ready(root,tree);
    }
    private static void Enter(Node node,SceneTree tree)
    {
        if(node.Tree==tree)return;
        if(node is Window window)window.PrepareEmbedded(tree);
        node.Tree=tree;
        node.EnterAncestorScopes(tree);
        node.FrameDepth=(node.Parent?.FrameDepth??-1)+1;
        node.SurfaceViewport=node switch
        {
            SubViewport viewport=>viewport,
            Window {UsesNativeSurface:true} nativeWindow=>nativeWindow,
            _=>node.Parent?.SurfaceViewport??tree.Root
        };
        if(node is Window {UsesNativeSurface:true} native)tree.NativeWindowEntered?.Invoke(native);
        if(node is CanvasItem item)item.PrepareVisibility();
        if(node is Camera2D camera)node.GetViewport()?.AddCamera(camera);
        if(node is CanvasItem canvas)canvas.QueueRedraw();
        node.RefreshFrameUpdates();
        node._EnterTree();
        if(node.Tree!=tree)return;
        tree.NotifyNodeAdded(node);
        foreach(var n in node.Children)if(n.Parent==node)Enter(n,tree);
        if(node is Window {ManagedEmbedded:true,Visible:true} embedded)tree.RaiseEmbedded(embedded);
    }
    private static void Ready(Node node,SceneTree tree)
    {
        if(node.Tree!=tree)return;
        node.ReadyInTree=true;
        foreach(var n in node.Children)if(n.Parent==node&&n.Tree==tree)Ready(n,tree);
        if(node.Tree==tree&&!node.ReadyNotified)
        {
            node.ReadyNotified=true;
            if(node is Timer timer)timer.StartIfAutomatic();
            if(node is AnimatedSprite2D sprite)sprite.StartIfAutomatic();
            if(node is AnimationPlayer animation)animation.StartIfAutomatic();
            node._Ready();
            if(node.Tree==tree)node.NotifyReady();
        }
    }
    internal static void Exit(Node node)
    {
        var children=node.Children;
        for(int i=children.Count-1;i>=0;i--)
            if(children[i].Parent==node&&children[i].Tree==node.Tree)Exit(children[i]);
        node._ExitTree();node.NotifyTreeExiting();
        if(node is Window window)
        {
            window.RemoveEmbedded();
            if(window.UsesNativeSurface)node.Tree?.NativeWindowExited?.Invoke(window);
        }
        if(node is Control control)control.ReleaseFocus();
        if(node is Camera2D camera)node.GetViewport()?.RemoveCamera(camera);
        node.Tree?.NotifyNodeRemoved(node);
        node.Tree?.FrameUpdates.Update(node,FrameWork.None);
        node.Tree=null;node.SurfaceViewport=null;node.ReadyInTree=false;
        node.LeaveAncestorScopes();
        node.NotifyTreeExited();
    }
}

public class CanvasLayer : Node
{
    private bool _visible=true;
    public int Layer {get;set;}
    public bool Visible
    {
        get=>_visible;
        set
        {
            if(_visible==value)return;
            _visible=value;VisibilityChanged?.Invoke();
            foreach(var child in Children)
                if(child is CanvasItem item&&item.Parent==this&&item.IsInsideTree())item.SetParentVisible(Visible);
        }
    }
    public event Action? VisibilityChanged;
    public void Show()=>Visible=true;
    public void Hide()=>Visible=false;
}
public class Texture2D(string asset,int width,int height,string resourcePath=""):Resource(resourcePath)
{
    public string Asset {get;}=asset;
    public Vector2 GetSize()=>new(GetWidth(),GetHeight());
    public virtual int GetWidth()=>width;
    public virtual int GetHeight()=>height;
    public virtual Image.Format GetFormat()=>Image.Format.Rgba8;
    public virtual Image? GetImage()=>null;
    public void Draw(Rid canvasItem,Vector2 position,Color? modulate=null,bool transpose=false)=>
        canvasItem.RequireCanvas().DrawTextureRect(this,new(position,GetSize()),false,modulate,transpose);
    public void DrawRectRegion(Rid canvasItem,Rect2 rect,Rect2 srcRect,Color? modulate=null,bool transpose=false,bool clipUv=true)
    {
        if(transpose)throw new NotSupportedException("transposed Texture2D.DrawRectRegion");
        if(rect.HasArea()&&srcRect.HasArea()&&GetWidth()>0&&GetHeight()>0)
            canvasItem.DrawRegion(this,rect,srcRect,modulate??Colors.White,clipUv);
    }
}
public class Sprite2D : Node2D
{
    public Texture2D? Texture {get;set;}
    public bool Centered {get;set;}=true;
    public Vector2 Offset {get;set;}
    private int _horizontal=1,_vertical=1,_frame;
    public int Hframes {get=>_horizontal;set{_horizontal=Math.Clamp(value,1,1024);_frame=Math.Min(_frame,_horizontal*_vertical-1);}}
    public int Vframes {get=>_vertical;set{_vertical=Math.Clamp(value,1,1024);_frame=Math.Min(_frame,_horizontal*_vertical-1);}}
    public int Frame {get=>_frame;set=>_frame=Math.Clamp(value,0,_horizontal*_vertical-1);}
    public Rect2? GetFrameRegion()
    {
        if(Texture is not {} asset||_horizontal==1&&_vertical==1)return null;
        var size=asset.GetSize()/new Vector2(_horizontal,_vertical);
        return new(new Vector2(_frame%_horizontal,_frame/_horizontal)*size,size);
    }
}
