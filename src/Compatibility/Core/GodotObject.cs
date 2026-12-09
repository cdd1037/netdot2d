namespace Godot;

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
