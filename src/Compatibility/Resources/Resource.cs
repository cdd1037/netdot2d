namespace Godot;

/// <summary>A managed resource with a stable instance identity and optional path in the active scene.</summary>
public class Resource : GodotObject,IDisposable
{
    private string _resourcePath;
    public Resource():this(""){}
    protected Resource(string path)=>_resourcePath=path;
    public string ResourcePath
    {
        get=>_resourcePath;
        set
        {
            ObjectDisposedException.ThrowIf(Disposed,this);
            ArgumentNullException.ThrowIfNull(value);
            if(_resourcePath==value)return;
            if(value.Length!=0)value=ResourceLoader.CanonicalName(value);
            var tree=SceneTree.Active;
            if(tree?.CachedResource(_resourcePath)==this)
            {
                tree.ForgetResource(_resourcePath,this);
                if(value.Length!=0)tree.RememberResource(value,this,replace:false);
            }
            _resourcePath=value;
        }
    }
    public bool Disposed {get;private set;}
    public void TakeOverPath(string path)
    {
        ObjectDisposedException.ThrowIf(Disposed,this);
        var name=ResourceLoader.CanonicalName(path);
        var tree=SceneTree.Active??throw new InvalidOperationException("resource aliases require an active scene");
        tree.RememberResource(name,this,replace:true);
        if(_resourcePath!=name)tree.ForgetResource(_resourcePath,this);
        _resourcePath=name;
    }
    internal void Relinquish(string path)
    {if(_resourcePath==path)_resourcePath="";}
    public virtual void Dispose()
    {
        if(Disposed)return;
        Disposed=true;
        SceneTree.Active?.ForgetResource(_resourcePath,this);
    }
}

public sealed class WeakRef : GodotObject,IDisposable
{
    private WeakReference<GodotObject>? _target;
    internal WeakRef(GodotObject target)=>_target=new(target);
    public Variant GetRef()=>_target?.TryGetTarget(out var item)==true&&IsInstanceValid(item)?(Variant)item:default;
    public void Dispose(){_target=null;}
}
