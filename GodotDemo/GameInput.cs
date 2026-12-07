using Godot;
namespace Demo;
public partial class GameInput : Node2D
{
    private Sprite2D _sprite=null!;
    private float _start;
    private int _moves;
    public override void _Ready()
    {
        _sprite=GetParent()!.GetNode<Sprite2D>("Sprite");
        _start=_sprite.Position.X;
        GD.Print($"INPUT actions={InputMap.HasAction("move_right")&&InputMap.HasAction("fire")}");
    }
    public override void _Process(double delta)
    {
        if(Input.IsActionJustPressed("move_right"))GD.Print("INPUT frame right down");
        if(Input.IsActionJustReleased("move_right"))GD.Print("INPUT frame right up");
        if(Input.IsActionJustPressed("fire"))GD.Print("INPUT frame fire down");
        if(Input.IsActionJustReleased("fire"))GD.Print("INPUT frame fire up");
    }
    public override void _PhysicsProcess(double delta)
    {
        if(Input.IsActionJustPressed("move_right"))
            GD.Print($"INPUT fixed right down step_ok={Math.Abs(delta-1.0/60)<1e-4&&Engine.IsInPhysicsFrame()}");
        float dx=Input.GetAxis("move_left","move_right");
        if(dx>0){if(_moves==0)GD.Print("INPUT fixed moving");_moves++;_sprite.Position+=new Vector2(dx*60*(float)delta,0);}
        if(Input.IsActionJustReleased("move_right"))
            {GD.Print($"INPUT fixed right up moved={_moves>0&&_sprite.Position.X>_start}");_moves=0;_start=_sprite.Position.X;}
    }
}
