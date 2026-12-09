using System.Collections.Concurrent;

namespace Godot;

[Flags]
internal enum FrameWork
{
    None=0,IdleScript=1,FixedScript=2,IdleInternal=4,FixedInternal=8
}

public partial class Node
{
    internal int FrameDepth {get;set;}
    internal int FrameSiblingOrder {get;private set;}
    internal FrameRegistration? FrameRegistration {get;set;}

    private static readonly ConcurrentDictionary<Type,FrameWork> ScriptUpdates=new();
    internal void RefreshFrameUpdates()
    {
        if(Tree is not {} tree)return;
        var script=ScriptUpdates.GetOrAdd(GetType(),static (_,node)=>DetectScriptUpdates(node),this);
        if(!WantsProcess)script&=~FrameWork.IdleScript;
        if(!WantsPhysics)script&=~FrameWork.FixedScript;
        tree.FrameUpdates.Update(this,script|InternalFrameWork);
    }
    // Ask the bound virtual delegate which override would execute; no name lookup
    // or requirement to retain methods that are otherwise unreachable under trimming.
    private static FrameWork DetectScriptUpdates(Node node)=>
        DetectScriptUpdate(node._Process,FrameWork.IdleScript)|
        DetectScriptUpdate(node._PhysicsProcess,FrameWork.FixedScript);
    private static FrameWork DetectScriptUpdate(Action<double> callback,FrameWork work)
    {
        try{return callback.Method.DeclaringType==typeof(Node)?FrameWork.None:work;}
        catch(NotSupportedException){return work;}
    }

    internal virtual FrameWork InternalFrameWork=>FrameWork.None;
    internal virtual void UpdateInternalFrame(double delta,double rawDelta,bool physics){}
}

// A registration lives only while at least one update is enabled. Each channel
// gets a new ticket when re-enabled; an older pass entry can never revive it.
internal sealed class FrameRegistration(Node node)
{
    internal Node Node {get;}=node;
    internal uint IdleScript,FixedScript,IdleInternal,FixedInternal;
    private uint _next;
    internal bool Set(ref uint ticket,bool on)
    {
        if((ticket!=0)==on)return false;
        if(on&&++_next==0)++_next;
        ticket=on?_next:0;
        return true;
    }
}

internal sealed class FrameUpdateRegistry
{
    internal FrameUpdatePhase Idle {get;}=new(false);
    internal FrameUpdatePhase Fixed {get;}=new(true);
    internal void OrderChanged(){Idle.OrderChanged();Fixed.OrderChanged();}
    internal void Clear(){Idle.Clear();Fixed.Clear();}
    internal void Update(Node node,FrameWork work)
    {
        var r=node.FrameRegistration;
        if(r is null)
        {
            if(work==FrameWork.None)return;
            node.FrameRegistration=r=new(node);
        }
        bool idle=r.Set(ref r.IdleScript,(work&FrameWork.IdleScript)!=0);
        idle|=r.Set(ref r.IdleInternal,(work&FrameWork.IdleInternal)!=0);
        bool fixedStep=r.Set(ref r.FixedScript,(work&FrameWork.FixedScript)!=0);
        fixedStep|=r.Set(ref r.FixedInternal,(work&FrameWork.FixedInternal)!=0);
        if(idle)Idle.Changed(r);
        if(fixedStep)Fixed.Changed(r);
        if(work==FrameWork.None)node.FrameRegistration=null;
    }
}

internal sealed class FrameUpdatePhase(bool physics)
{
    internal readonly record struct Entry(FrameRegistration Registration,uint Script,uint BuiltIn)
    {
        internal Node Node=>Registration.Node;
        internal bool HasWork=>Script!=0||BuiltIn!=0;
        internal bool CanRunScript(bool physics)=>Script!=0&&Script==(physics?Registration.FixedScript:Registration.IdleScript);
        internal bool CanRunInternal(bool physics)=>BuiltIn!=0&&BuiltIn==(physics?Registration.FixedInternal:Registration.IdleInternal);
    }

    private readonly List<Entry> _ordered=[];
    private readonly HashSet<FrameRegistration> _changed=[];
    private bool _orderDirty,_dispatching,_clearAfterDispatch;
    internal void Changed(FrameRegistration registration)=>_changed.Add(registration);
    internal void OrderChanged()=>_orderDirty=true;
    internal List<Entry> Begin()
    {
        if(_dispatching)throw new InvalidOperationException("frame update phase is already running");
        if(_changed.Count!=0)
        {
            // Reconcile only the active list at the boundary. Live tickets change
            // immediately, but callbacks cannot mutate the list being traversed.
            int write=0;
            for(int i=0;i<_ordered.Count;i++)
            {
                var entry=_ordered[i];
                if(_changed.Remove(entry.Registration))entry=Snapshot(entry.Registration);
                if(entry.HasWork)_ordered[write++]=entry;
            }
            if(write<_ordered.Count)_ordered.RemoveRange(write,_ordered.Count-write);
            foreach(var r in _changed)
            {
                var entry=Snapshot(r);
                if(entry.HasWork){_ordered.Add(entry);_orderDirty=true;}
            }
            _changed.Clear();
        }
        if(_orderDirty)
        {
            _ordered.Sort(physics?FixedOrder:IdleOrder);
            _orderDirty=false;
        }
        _dispatching=true;
        return _ordered;
    }
    internal void Clear()
    {
        _changed.Clear();
        if(_dispatching)_clearAfterDispatch=true;
        else _ordered.Clear();
    }
    internal void End()
    {
        _dispatching=false;
        if(_clearAfterDispatch){_ordered.Clear();_clearAfterDispatch=false;}
    }

    private Entry Snapshot(FrameRegistration r)=>physics?new(r,r.FixedScript,r.FixedInternal):new(r,r.IdleScript,r.IdleInternal);
    private static int FixedOrder(Entry a,Entry b)=>CompareTreeOrder(a.Node,b.Node);
    private static int IdleOrder(Entry a,Entry b)
    {
        int order=a.Node.ProcessPriority.CompareTo(b.Node.ProcessPriority);
        return order!=0?order:CompareTreeOrder(a.Node,b.Node);
    }
    private static int CompareTreeOrder(Node a,Node b)
    {
        if(ReferenceEquals(a,b))return 0;
        int leftDepth=a.FrameDepth,rightDepth=b.FrameDepth;
        int depthOrder=leftDepth.CompareTo(rightDepth);
        while(leftDepth>rightDepth){a=a.Parent!;leftDepth--;}
        while(rightDepth>leftDepth){b=b.Parent!;rightDepth--;}
        if(ReferenceEquals(a,b))return depthOrder; // ancestor precedes descendants
        while(!ReferenceEquals(a.Parent,b.Parent)){a=a.Parent!;b=b.Parent!;}
        return a.FrameSiblingOrder.CompareTo(b.FrameSiblingOrder);
    }
}
