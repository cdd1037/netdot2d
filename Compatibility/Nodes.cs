namespace Godot;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class ExportAttribute : Attribute;

public readonly record struct Vector2(float X, float Y)
{
    public static Vector2 Zero => default;
    public static Vector2 One => new(1,1);
    public static Vector2 operator -(Vector2 a, Vector2 b)=>new(a.X-b.X,a.Y-b.Y);
    public static Vector2 operator *(Vector2 a,float b)=>new(a.X*b,a.Y*b);
    public static Vector2 operator /(Vector2 a,float b)=>new(a.X/b,a.Y/b);
    public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.X+b.X,a.Y+b.Y);
}

public static partial class Mathf
{
    public static int CeilToInt(float value)=>(int)MathF.Ceiling(value);
    public static int FloorToInt(float value)=>(int)MathF.Floor(value);
}

public static class GD
{
    public static void Print(string message)=>Console.WriteLine(message);
    public static void PushError(string message)=>Console.Error.WriteLine(message);
    public static T? Load<T>(string path) where T:class=>ResourceLoader.Load<T>(path);
}

public class GodotObject
{
    public static bool IsInstanceValid(GodotObject? item)=>item is not (null or Node {IsFreed:true} or ImageTexture {Disposed:true});
}

public class Node:GodotObject
{
    public const int NotificationApplicationFocusIn=2016,NotificationApplicationFocusOut=2017;
    public virtual void _Notification(int what){}
    public string Name {get;set;}="";
    public Node? Owner {get;set;}
    public bool UniqueNameInOwner {get;set;}
    internal SceneTree? Tree;
    public enum ProcessModeEnum { Inherit,Pausable,WhenPaused,Always,Disabled }
    public ProcessModeEnum ProcessMode {get;set;}
    public bool CanProcess()
    {
        if(Tree is not {} tree)return false;
        var mode=ProcessMode;
        for(var p=Parent;mode==ProcessModeEnum.Inherit&&p is not null;p=p.Parent)mode=p.ProcessMode;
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
    public Viewport? GetViewport()=>Tree?.Root;
    public Window? GetWindow()=>Tree?.Root;
    public Tween CreateTween()=>(Tree??throw new InvalidOperationException("CreateTween requires a node in the tree")).CreateTween().BindNode(this);
    public bool IsInsideTree()=>Tree is not null;
    public bool IsQueuedForDeletion()=>Queued;
    public bool IsFreed=>Freed;
    public event Action? TreeExiting;
    internal void NotifyTreeExiting()=>TreeExiting?.Invoke();
    public void Free()=>Release();
    public int GetChildCount()=>_children.Count;
    public Node GetChild(int index)=>_children[index<0?_children.Count+index:index];
    public T GetChild<T>(int index) where T:Node=>(T)GetChild(index);
    public Node? Parent {get;private set;}
    public Node? GetParent()=>Parent;
    public T? GetParent<T>() where T:Node=>Parent as T;
    public IReadOnlyList<Node> Children=>_snapshot??=_children.ToArray();
    private Node[]? _snapshot;
    private readonly List<Node> _children=[];
    internal bool ReadyNotified;
    public void Attach(string name,Node? parent)
    {
        if(Freed||Parent is not null||Tree is not null||string.IsNullOrEmpty(name)||name.Contains('/')||
           parent?._children.Any(c=>c.Name==name)==true)
            throw new InvalidOperationException($"Invalid child name or attachment: {name}");
        for(var p=parent;p is not null;p=p.Parent)if(p==this)throw new InvalidOperationException("node cycle");
        Name=name;Parent=parent;
        if(parent is not null){parent._children.Add(this);parent._snapshot=null;}
    }
    public void AddChild(Node child)
    {
        ArgumentNullException.ThrowIfNull(child);
        string name=string.IsNullOrEmpty(child.Name)?child.GetType().Name:child.Name;
        string unique=name;
        for(int n=2;_children.Any(c=>c.Name==unique);n++)unique=$"{name}{n}";
        child.Attach(unique,this);
        if(Tree is {} tree)
        {
            tree.Changed();
            tree.PrepareAttach?.Invoke(child);
            SceneLifecycle.Start(child,tree);
        }
    }
    public void RemoveChild(Node child)
    {
        if(child.Parent!=this)throw new InvalidOperationException("not a child");
        if(Tree is {} tree){SceneLifecycle.Exit(child);tree.Changed();}
        _children.Remove(child);_snapshot=null;child.Parent=null;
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
        _children.Clear();_snapshot=null;Freed=true;Queued=false;
    }
    public T GetNode<T>(string path) where T:Node
    {
        Node n=this;
        foreach(string part in path.Split('/'))
            n=part switch { "."=>n, ".."=>n.Parent??throw new KeyNotFoundException(path),
                _ when part.StartsWith('%')=>FindOwnedUnique(n,part[1..])??(n.Owner is {} o?FindOwnedUnique(o,part[1..]):null)??throw new KeyNotFoundException(path),
                _=>n._children.SingleOrDefault(c=>c.Name==part)??throw new KeyNotFoundException(path) };
        return (T)n;
    }
    private static Node? FindOwnedUnique(Node owner,string name)
    {
        foreach(var c in owner.Children)if(Visit(c) is {} found)return found;
        return null;
        Node? Visit(Node n)
        {
            if(n.Owner==owner&&n.UniqueNameInOwner&&n.Name==name)return n;
            foreach(var child in n.Children)if(Visit(child) is {} found)return found;
            return null;
        }
    }
    public virtual void _EnterTree(){}
    public virtual void _Ready(){}
    public virtual void _ExitTree(){}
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
    internal bool WantsProcess {get;private set;}=true;
    internal bool WantsPhysics {get;private set;}=true;
    public void SetProcess(bool enabled)=>WantsProcess=enabled;
    public void SetPhysicsProcess(bool enabled)=>WantsPhysics=enabled;
    public bool IsProcessing()=>WantsProcess;
    public bool IsPhysicsProcessing()=>WantsPhysics;
}

internal static class SceneLifecycle
{
    internal static void Start(Node root,SceneTree tree)
    {
        Enter(root,tree);Ready(root,tree);
    }
    private static void Enter(Node node,SceneTree tree)
    {
        if(node.Tree==tree)return;
        node.Tree=tree;
        if(node is Camera2D camera)tree.AddCamera(camera);
        if(node is CanvasItem canvas)canvas.QueueRedraw();
        node._EnterTree();
        foreach(var n in node.Children)if(n.Parent==node)Enter(n,tree);
    }
    private static void Ready(Node node,SceneTree tree)
    {
        foreach(var n in node.Children)if(n.Parent==node&&n.Tree==tree)Ready(n,tree);
        if(node.Tree==tree&&!node.ReadyNotified)
        {
            node.ReadyNotified=true;
            if(node is Timer timer)timer.StartIfAutomatic();
            if(node is AnimatedSprite2D sprite)sprite.StartIfAutomatic();
            if(node is AnimationPlayer animation)animation.StartIfAutomatic();
            node._Ready();
        }
    }
    internal static void Exit(Node node)
    {
        var children=node.Children;
        for(int i=children.Count-1;i>=0;i--)
            if(children[i].Parent==node&&children[i].Tree==node.Tree)Exit(children[i]);
        node._ExitTree();node.NotifyTreeExiting();
        if(node is Camera2D camera)node.Tree?.RemoveCamera(camera);
        node.Tree=null;
    }
}

public class CanvasLayer : Node { public int Layer {get;set;} }
public class Texture2D(string asset,int width,int height,string resourcePath=""):GodotObject,IDisposable
{
    public string Asset {get;}=asset;
    public string ResourcePath {get;}=resourcePath;
    public Vector2 GetSize()=>new(GetWidth(),GetHeight());
    public virtual int GetWidth()=>width;
    public virtual int GetHeight()=>height;
    public void DrawRectRegion(Rid canvasItem,Rect2 rect,Rect2 srcRect,Color? modulate=null,bool transpose=false,bool clipUv=true)
    {
        if(transpose)throw new NotSupportedException("transposed Texture2D.DrawRectRegion");
        if(rect.HasArea()&&srcRect.HasArea()&&GetWidth()>0&&GetHeight()>0)
            canvasItem.DrawRegion(this,rect,srcRect,modulate??Colors.White,clipUv);
    }
    public virtual void Dispose(){}
}
public class Sprite2D : Node2D
{
    public Texture2D? Texture {get;set;}
    public ShaderMaterial? Material {get;set;}
    public bool Centered {get;set;}=true;
}
public sealed class ShaderMaterial
{
    private readonly Dictionary<string,int> _indexes;
    public string ShaderId { get; }
    public float[] Values { get; }=new float[4];
    public ShaderMaterial(string id,string[] names,float[] defaults)
    {
        ShaderId=id;
        if(names.Length>4||defaults.Length!=names.Length) throw new InvalidDataException("Invalid shader ABI");
        _indexes=names.Select((n,i)=>(n,i)).ToDictionary(x=>x.n,x=>x.i,StringComparer.Ordinal);
        defaults.CopyTo(Values,0);
    }
    public void SetShaderParameter(string parameter,float value)
    {
        if(!float.IsFinite(value) || !_indexes.TryGetValue(parameter,out int slot))
            throw new ArgumentException($"Shader {ShaderId}: invalid shader parameter {parameter}");
        Values[slot]=value;
    }
}
