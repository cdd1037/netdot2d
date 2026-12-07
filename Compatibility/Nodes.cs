namespace Godot;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class ExportAttribute : Attribute;

public readonly record struct Vector2(float X, float Y)
{
    public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.X+b.X,a.Y+b.Y);
}

public static class GD
{
    public static void Print(string message)=>Console.WriteLine(message);
}

public class Node
{
    public string Name {get;private set;}="";
    public Node? Parent {get;private set;}
    public Node? GetParent()=>Parent;
    public T? GetParent<T>() where T:Node=>Parent as T;
    public IReadOnlyList<Node> Children=>_children;
    private readonly List<Node> _children=[];
    internal bool ReadyNotified;
    public void Attach(string name,Node? parent)
    {
        if(string.IsNullOrEmpty(name)||name.Contains('/')||Name!=""||parent?._children.Any(c=>c.Name==name)==true)
            throw new InvalidOperationException($"Invalid child name or attachment: {name}");
        Name=name; Parent=parent; parent?._children.Add(this);
    }
    public T GetNode<T>(string path) where T:Node
    {
        Node n=this;
        foreach(string part in path.Split('/'))
            n=part switch { "."=>n, ".."=>n.Parent??throw new KeyNotFoundException(path),
                _=>n._children.SingleOrDefault(c=>c.Name==part)??throw new KeyNotFoundException(path) };
        return (T)n;
    }
    public virtual void _EnterTree(){}
    public virtual void _Ready(){}
    public virtual void _ExitTree(){}
    public virtual void _Process(double delta){}
    public virtual void _PhysicsProcess(double delta){}
    internal bool WantsProcess {get;private set;}=true;
    internal bool WantsPhysics {get;private set;}=true;
    public void SetProcess(bool enabled)=>WantsProcess=enabled;
    public void SetPhysicsProcess(bool enabled)=>WantsPhysics=enabled;
    public bool IsProcessing()=>WantsProcess;
    public bool IsPhysicsProcessing()=>WantsPhysics;
}

public static class SceneLifecycle
{
    public static void Start(Node root)
    {
        Enter(root); Ready(root);
    }
    private static void Enter(Node node)
    {
        node._EnterTree();
        foreach(var n in node.Children)Enter(n);
    }
    private static void Ready(Node node)
    {
        foreach(var n in node.Children)Ready(n);
        if(!node.ReadyNotified){node.ReadyNotified=true;node._Ready();}
    }
    public static void Exit(Node node)
    {
        for(int i=node.Children.Count-1;i>=0;i--)Exit(node.Children[i]);
        node._ExitTree();
    }
}

public class CanvasLayer : Node { public int Layer {get;set;} }
public class Node2D : Node { public Vector2 Position {get;set;} }
public sealed class Texture2D(string asset,int width,int height)
{
    public string Asset {get;}=asset;
    public int GetWidth()=>width;
    public int GetHeight()=>height;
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
