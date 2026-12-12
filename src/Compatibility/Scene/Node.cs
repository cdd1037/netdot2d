namespace Godot;

public partial class Node:GodotObject
{
    public const int NotificationApplicationFocusIn=2016,NotificationApplicationFocusOut=2017;
    public const int NotificationApplicationResumed=2014,NotificationApplicationPaused=2015;
    public const int NotificationWMWindowFocusIn=1004,NotificationWMWindowFocusOut=1005;
    public virtual void _Notification(int what){}
    private string _name="";
    public string Name
    {
        get=>_name;
        set
        {
            if(_name==value)return;
            var old=_name;_name=value;
            if(Parent is {} parent&&parent._childrenByName is not null)
            {
                parent.UnindexChildName(old);
                parent.IndexChildName(this);
            }
        }
    }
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
            if(Tree is not {} tree)return;
            if(hadOwner!=(value!=ProcessModeEnum.Inherit))
                UpdateProcessOwner(tree,value==ProcessModeEnum.Inherit?Parent?._processOwner:this);
            tree.RefreshAudioProcessing();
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

    public bool CanProcess()=>CanProcessByMode()&&(_windowScope is null||IsWindowChainVisible(_windowScope));

    // Godot's audio playback follows the node's process mode, not window visibility.
    internal bool CanProcessByMode()
    {
        if(Tree is not {} tree)return false;
        return (_processOwner?._processMode??ProcessModeEnum.Inherit) switch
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
    private void NotifyBranchExited()
    {
        if(Owner is {} owner&&!owner.IsAncestorOf(this))Owner=null;
        _removingChild=true;
        try
        {
            var children=Children;
            for(int i=children.Count-1;i>=0;i--)
                if(children[i].Parent==this)children[i].NotifyBranchExited();
        }
        finally{_removingChild=false;}
        TreeExited?.Invoke();
    }
    internal void NotifyTreeExiting()=>TreeExiting?.Invoke();
    public void Free()=>Release();
    public enum AutoTranslateModeEnum { Inherit,Always,Disabled }
    public enum InternalMode { Disabled,Front,Back }
    private InternalMode _internal;
    private Node[]? _publicChildren;
    public IReadOnlyList<Node> GetChildren(bool includeInternal=false)=>includeInternal?Children:(_publicChildren??=_children.Where(c=>c._internal==InternalMode.Disabled).ToArray());
    public int GetChildCount(bool includeInternal=false)=>GetChildren(includeInternal).Count;
    public Node GetChild(int index,bool includeInternal=false)
    {
        var children=GetChildren(includeInternal);
        return children[index<0?children.Count+index:index];
    }
    public int GetIndex(bool includeInternal=false)
    {
        if(Parent is null)return -1;
        return includeInternal?FrameSiblingOrder:FrameSiblingOrder-Parent.FindInternalBoundary(InternalOrder(_internal));
    }
    public bool IsAncestorOf(Node node)
    {
        for(var parent=node.Parent;parent is not null;parent=parent.Parent)if(parent==this)return true;
        return false;
    }
    public void MoveChild(Node child,int index)
    {
        if(child.Parent!=this)throw new InvalidOperationException("not a child");
        int order=InternalOrder(child._internal);
        int first=FindInternalBoundary(order);
        int count=FindInternalBoundary(order+1)-first;
        if(index<0)index+=count;
        if(index==count)index--;
        if((uint)index>=(uint)count)throw new ArgumentOutOfRangeException(nameof(index));
        int oldIndex=child.FrameSiblingOrder,newIndex=first+index;
        if(newIndex==oldIndex)return;
        _children.RemoveAt(oldIndex);_children.Insert(newIndex,child);
        UpdateFrameSiblingOrder(Math.Min(oldIndex,newIndex));
        Tree?.FrameUpdates.OrderChanged();
        Tree?.InputUpdates.OrderChanged();
        InvalidateChildren();Tree?.Changed();
    }
    private void UpdateFrameSiblingOrder(int start)
    {
        for(int i=start;i<_children.Count;i++)_children[i].FrameSiblingOrder=i;
    }
    private void InvalidateChildren(){_snapshot=null;_publicChildren=null;if(this is TabContainer tabs)tabs.PagesChanged();}
    public T GetChild<T>(int index,bool includeInternal=false) where T:Node=>(T)GetChild(index,includeInternal);
    public Node? Parent {get;private set;}
    public Node? GetParent()=>Parent;
    public T? GetParent<T>() where T:Node=>Parent as T;
    public IReadOnlyList<Node> Children=>_snapshot??=_children.ToArray();
    private Node[]? _snapshot;
    private readonly List<Node> _children=[];
    // Small UI branches keep the simple list. Wide branches allocate the
    // name index once. A null entry marks a duplicate introduced by renaming.
    private const int ChildNameIndexThreshold=16;
    private Dictionary<string,Node?>? _childrenByName;

    private Dictionary<string,Node?>? ChildNameIndex()
    {
        if(_childrenByName is null&&_children.Count>=ChildNameIndexThreshold)
        {
            _childrenByName=new(_children.Count,StringComparer.Ordinal);
            foreach(var child in _children)IndexChildName(child);
        }
        return _childrenByName;
    }
    private void IndexChildName(Node child)
    {
        if(_childrenByName is {} index&&child.Name is {} name&&!index.TryAdd(name,child))
            index[name]=null;
    }
    private void UnindexChildName(string? name)
    {
        if(name is null||_childrenByName is not {} index||!index.TryGetValue(name,out var old))return;
        if(old is not null){index.Remove(name);return;}
        // Duplicate names are rare and must still resolve in sibling order.
        Node? remaining=null;
        foreach(var child in _children)
        {
            if(child.Name!=name)continue;
            if(remaining is not null)return; // Still ambiguous.
            remaining=child;
        }
        if(remaining is null)index.Remove(name);
        else index[name]=remaining;
    }
    private bool HasChildName(string name)
    {
        if(ChildNameIndex() is {} index)return index.ContainsKey(name);
        foreach(var child in _children)if(child.Name==name)return true;
        return false;
    }
    private bool _removingChild;
    internal bool ExitingTree {get;set;}
    internal bool ReadyNotified,ReadyInTree;
    public bool IsNodeReady()=>ReadyInTree&&ReadyNotified;
    public void RequestReady()=>ReadyNotified=false;
    public event Action? Ready;
    internal void NotifyReady()=>Ready?.Invoke();
    public void Attach(string name,Node? parent)
    {
        ValidateAttachment(name,parent);
        if(parent?.HasChildName(name)==true)
            throw new InvalidOperationException($"Invalid child name or attachment: {name}");
        AttachValidated(name,parent);
    }
    private void ValidateAttachment(string name,Node? parent)
    {
        if(Freed||Parent is not null||Tree is not null||string.IsNullOrEmpty(name)||name.Contains('/'))
            throw new InvalidOperationException($"Invalid child name or attachment: {name}");
        for(var p=parent;p is not null;p=p.Parent)if(p==this)throw new InvalidOperationException("node cycle");
    }
    private void AttachValidated(string name,Node? parent)
    {
        Name=name;Parent=parent;
        if(parent is null)return;

        int next=parent.FindInternalBoundary(InternalOrder(_internal)+1);
        if(next==parent._children.Count){FrameSiblingOrder=next;parent._children.Add(this);}
        else {parent._children.Insert(next,this);parent.UpdateFrameSiblingOrder(next);}
        parent.IndexChildName(this);
        parent.InvalidateChildren();
    }
    // Children are partitioned into Front, public, and Back. Ordinary appends
    // don't walk the existing siblings to find the end of their partition.
    private int FindInternalBoundary(int order)
    {
        int lo=0,hi=_children.Count;
        if(hi==0||InternalOrder(_children[hi-1]._internal)<order)return hi;
        while(lo<hi)
        {
            int m=lo+(hi-lo)/2;
            if(InternalOrder(_children[m]._internal)<order)lo=m+1;
            else hi=m;
        }
        return lo;
    }

    private static int InternalOrder(InternalMode mode)=>mode==InternalMode.Front?0:mode==InternalMode.Disabled?1:2;
    public void AddChild(Node child,bool forceReadableName=false,InternalMode @internal=InternalMode.Disabled)
    {
        ArgumentNullException.ThrowIfNull(child);
        string name=string.IsNullOrEmpty(child.Name)?child.GetType().Name:child.Name;
        child.ValidateAttachment(name,this);
        string unique=name;
        for(int n=2;HasChildName(unique);n++)unique=$"{name}{n}";
        child._internal=@internal;child.AttachValidated(unique,this);
        if(Tree is {} tree)
        {
            SceneLifecycle.SelectWindowSurfaces(child,tree);
            tree.Changed();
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
        List<(Node Node,Node Owner)>? retainedOwners=null;
        if(old.Tree is not null)RememberCommonOwners(this);
        if(!old.TryRemoveChild(this))return;
        newParent.AddChild(this,@internal:kind);
        if(transform is {} basis&&this is Node2D transformNode)transformNode.GlobalTransform=basis;
        if(position is {} origin&&this is Control controlNode)controlNode.PositionAfterReparent(origin);
        if(retainedOwners is not null)
            foreach(var (node,owner) in retainedOwners)
                if(node.Owner is null&&owner.IsAncestorOf(node))node.Owner=owner;
        ClearForeignOwners(this);
        Control.InvalidateSharedLayout();

        void RememberCommonOwners(Node node)
        {
            // Detaching clears owners outside the branch. Keep those which
            // will still be ancestors once the branch reaches its new parent.
            if(node.Owner is {} owner&&(owner==newParent||owner.IsAncestorOf(newParent)))
                (retainedOwners??=[]).Add((node,owner));
            foreach(var child in node.Children)RememberCommonOwners(child);
        }

        static void ClearForeignOwners(Node node)
        {
            if(node.Owner is {} owner&&!owner.IsAncestorOf(node))node.Owner=null;
            foreach(var child in node.Children)ClearForeignOwners(child);
        }
    }
    public void RemoveChild(Node child)=>TryRemoveChild(child);
    private bool TryRemoveChild(Node child)
    {
        if(child.Parent!=this)throw new InvalidOperationException("not a child");
        // Keep the original parent visible to exit callbacks, but do not let
        // them re-enter a removal while the branch is being detached.
        if(_removingChild||child._removingChild||child.ExitingTree||
            (ExitingTree&&child.Tree is not null))
        {
            GD.PushError("RemoveChild cannot remove a node while its branch is exiting; defer the removal instead.");
            return false;
        }
        var tree=Tree;
        if(tree is not null)
        {
            _removingChild=true;
            try
            {
                // A parent is in the tree during its _EnterTree callback,
                // but its children may not have entered yet.
                if(child.Tree==tree)SceneLifecycle.Exit(child);
                tree.Changed();
            }
            finally{_removingChild=false;}
        }
        int index=child.FrameSiblingOrder;
        _children.RemoveAt(index);
        UnindexChildName(child.Name);
        UpdateFrameSiblingOrder(index);
        child.Parent=null;InvalidateChildren();
        if(tree is not null)child.NotifyBranchExited();
        return true;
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
        if(Parent is {} p)
        {
            if(!p.TryRemoveChild(this))return;
        }
        else
        {
            if(ExitingTree||_removingChild)
            {
                GD.PushError("Free cannot release a branch while it is exiting; defer the release instead.");
                return;
            }
            if(Tree is not null)
            {
                SceneLifecycle.Exit(this);
                NotifyBranchExited();
            }
        }
        foreach(var child in Children){child.Parent=null;child.Release();}
        _children.Clear();_childrenByName=null;_snapshot=null;_publicChildren=null;Freed=true;Queued=false;
        OnNodeFreed();
    }
    public T? GetNodeOrNull<T>(string path) where T:Node=>FindNode(path) as T;
    public T GetNode<T>(string path) where T:Node=>(T)(FindNode(path)??throw new KeyNotFoundException(path));
    private Node? FindNode(string path)
    {
        if(string.IsNullOrEmpty(path))return null;
        Node? node=this;
        var remaining=path.AsSpan();
        int property=remaining.IndexOf(':');
        if(property>=0)remaining=remaining[..property];
        if(remaining.IsEmpty)return null;
        if(remaining[0]=='/')
        {
            if(Tree is not {} tree)return null;
            node=tree.Root;
            remaining=remaining[1..];
            int slash=remaining.IndexOf('/');
            var name=slash<0?remaining:remaining[..slash];
            if(!name.SequenceEqual(node.Name))return null;
            if(slash<0)return node;
            remaining=remaining[(slash+1)..];
        }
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
        if(ChildNameIndex() is {} index)
        {
            var lookup=index.GetAlternateLookup<ReadOnlySpan<char>>();
            if(!lookup.TryGetValue(name,out var indexed))return null;
            if(indexed is not null)return indexed;
        }
        // A rename may introduce duplicate names; the first sibling still wins.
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
    // Engine lifecycle hooks must run even when script overrides omit base calls.
    internal virtual void OnEnteringTree(){}
    internal virtual void OnLeavingTree(){}
    internal virtual void OnNodeFreed(){}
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
