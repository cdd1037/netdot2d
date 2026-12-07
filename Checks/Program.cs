using Godot;
var state=new ActionState([new("go",.2f,[new(1,68),new(0,4194321)]),new("fire",.2f,[new(2,1)])]);
Input.UseState(state);
var root=new Probe();
var loop=new FrameLoop(60);
Check(InputMap.HasAction("fire")&&InputMap.ActionGetDeadzone("go")==.2f,"map");
state.Key(68,68,true);
loop.Tick(root,state,1.0/120);  // Process only; fixed edge must remain pending.
Check(root.ProcessDown==1 && root.FixedDown==0 && Input.IsActionPressed("go"),"pending physics press");
loop.Tick(root,state,1.0/120);
Check(root.ProcessDown==1 && root.FixedDown==1,"fixed press consumed once");
state.Key(4194321,4194321,true);
state.Key(68,68,false);
loop.Tick(root,state,1.0/60);
Check(Input.IsActionPressed("go")&&root.ProcessUp==0&&root.FixedUp==0,"two bindings keep held");
state.Reset();                 // e.g. lost window focus.
loop.Tick(root,state,1.0/30);  // exactly 2 physics calls, one release edge.
Check(!Input.IsActionPressed("go")&&root.ProcessUp==1&&root.FixedUp==1&&root.FixedSteps==4,"reset and fixed cadence");
state.Mouse(1,true);state.Mouse(1,false); // A short tap between frames retains both edges.
loop.Tick(root,state,1.0/60);
Check(root.FireTap==1,"short mouse press/release");
root.SetProcess(false);root.SetPhysicsProcess(false);
loop.Tick(root,state,1.0/60);
Check(root.FixedSteps==5 && root.Frames==5,"processing disabled");
Console.WriteLine("PASS input edges, multiple bindings, focus reset, short mouse tap and fixed cadence");
static void Check(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
sealed class Probe:Node
{
    public int ProcessDown,ProcessUp,FixedDown,FixedUp,FixedSteps,Frames,FireTap;
    public override void _Process(double delta)
    {
        if(Engine.IsInPhysicsFrame())throw new InvalidOperationException("process in physics");
        Frames++;
        if(Input.IsActionJustPressed("go"))ProcessDown++;
        if(Input.IsActionJustReleased("go"))ProcessUp++;
        if(Input.IsActionJustPressed("fire")&&Input.IsActionJustReleased("fire"))FireTap++;
    }
    public override void _PhysicsProcess(double delta)
    {
        if(!Engine.IsInPhysicsFrame()||Math.Abs(delta-1.0/60)>1e-10)throw new InvalidOperationException("fixed delta");
        FixedSteps++;
        if(Input.IsActionJustPressed("go"))FixedDown++;
        if(Input.IsActionJustReleased("go"))FixedUp++;
    }
}
