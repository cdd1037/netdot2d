using Godot;

sealed class ThemedProbe:Button;
sealed class Probe:Node
{
    public int ProcessDown,ProcessUp,FixedDown,FixedUp,FixedSteps,Frames,FireTap,FixedFireTap;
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
        if(Input.IsActionJustPressed("fire")&&Input.IsActionJustReleased("fire"))FixedFireTap++;
        if(Input.IsActionJustPressed("go"))FixedDown++;
        if(Input.IsActionJustReleased("go"))FixedUp++;
    }
}

sealed class RedrawProbe:Node2D
{
    public int Draws;
    public override void _Draw(){Draws++;DrawRect(new(3,4,5,6),Colors.White);}
}

sealed class NotificationProbe(Action<int> note):Node
{
    public override void _Notification(int what)=>note(what);
}

sealed class ManagedStyleProbe(Texture2D texture):StyleBox
{
    public Rid Saved {get;private set;}
    public override void _Draw(Rid canvas,Rect2 rect)
    {Saved=canvas;texture.DrawRectRegion(canvas,rect,new Rect2(Vector2.Zero,texture.GetSize()));}
}

sealed class DragSourceProbe:Control
{
    public bool Offer;
    public Control? Preview;
    public override Variant _GetDragData(Vector2 atPosition)
    {
        Preview=new Control();SetDragPreview(Preview);
        if(!Offer)return default;
        return new Godot.Collections.Dictionary {["source"]=this,["id"]=120};
    }
    public override void _Draw()=>DrawLine(new(2,3),new(5,7),Colors.White,2);
}

sealed class ProcessOrderProbe(string label,List<string> order):Node
{
    public override void _Process(double delta)=>order.Add(label);
}
