namespace Godot;

public sealed class FrameLoop
{
    private readonly double _step;
    private double _accumulator;
    public FrameLoop(int hz)
    {
        if(hz is <1 or >240)throw new ArgumentOutOfRangeException(nameof(hz));
        _step=1.0/hz;
    }
    public void Tick(Node root,ActionState input,double elapsed)
    {
        if(!double.IsFinite(elapsed)||elapsed<0)throw new ArgumentOutOfRangeException(nameof(elapsed));
        // Input and Engine queries in callbacks must observe the clock being ticked.
        var previous = Input.State;
        Input.UseState(input);
        try { TickCore(root, input, Math.Min(elapsed, .25)); }
        finally { Input.UseState(previous); }
    }

    private void TickCore(Node root, ActionState input, double elapsed)
    {
        _accumulator+=elapsed;
        int count=0;
        while(_accumulator+1e-12>=_step&&count<8)
        {
            Dispatch(root,input,_step,true);
            _accumulator=Math.Max(0,_accumulator-_step);count++;
        }
        if(count==8&&_accumulator>=_step)_accumulator%=_step;
        Dispatch(root,input,elapsed,false);
    }
    private static void Dispatch(Node root,ActionState input,double rawDelta,bool physics)
    {
        double delta=rawDelta*Engine.TimeScale;
        if(!physics)Engine.ProcessDelta=delta;
        input.Enter(physics);
        try
        {
            var tree=root.Tree;
            if(tree is null){DispatchDetached(root,delta,physics);return;}
            tree.EmitFrame(physics);
            var phase=physics?tree.FrameUpdates.Fixed:tree.FrameUpdates.Idle;
            var ordered=phase.Begin();
            try
            {
                foreach(var entry in ordered)
                {
                    var node=entry.Node;
                    if(node.Tree!=tree||(root!=tree.Root&&root!=node&&!root.IsAncestorOf(node))||
                        (!entry.CanRunInternal(physics)&&!entry.CanRunScript(physics))||!node.CanProcess())continue;
                    if(entry.CanRunInternal(physics))node.UpdateInternalFrame(delta,rawDelta,physics);
                    if(node.Tree!=tree||!entry.CanRunScript(physics))continue;
                    if(physics)node._PhysicsProcess(delta);else node._Process(delta);
                }
            }
            finally{phase.End();}
            tree.AdvanceScheduled(delta,rawDelta,physics);
        }
        finally{input.Leave();}
    }
    private static void DispatchDetached(Node node,double delta,bool physics)
    {
        if(physics){if(node.WantsPhysics)node._PhysicsProcess(delta);}
        else if(node.WantsProcess)node._Process(delta);
        if(node.Tree is null)
            foreach(var child in node.Children)
                if(child.Parent==node&&child.Tree is null)DispatchDetached(child,delta,physics);
    }
}
