using Godot;

namespace Demo.Expedition;

public partial class ExpeditionPause:CanvasLayer
{
    private ExpeditionWorld _world=null!;
    private Control _menu=null!;
    private HSlider _speed=null!;
    private int _stepsAtPause;
    public override void _Ready()
    {
        _world=GetParent<ExpeditionWorld>()!;
        _menu=GetNode<Control>("Menu");
        _speed=GetNode<HSlider>("Menu/Speed");
        _speed.ValueChanged+=speed=>
        {
            _world.ChangeSpeed((int)speed);
            GD.Print($"TRAIL settings speed={(int)speed}");
        };
        GetNode<Button>("Menu/Resume").Pressed+=Toggle;
        GetNode<Button>("Menu/SaveTitle").Pressed+=()=>
        {
            _world.WriteCheckpoint();
            GetTree()!.Paused=false;
            if(GetTree()!.ChangeSceneToFile("res://Expedition/Title.tscn")!=Error.Ok)
                throw new InvalidOperationException("Title scene missing from export");
        };
    }
    public override void _Process(double delta)
    {
        if(Input.IsActionJustPressed("trail_pause"))Toggle();
    }
    private void Toggle()
    {
        var tree=GetTree()!;
        if(!tree.Paused)
        {
            _stepsAtPause=_world.MotionSteps;_speed.SetValueNoSignal(_world.TravelSpeed);
            _menu.Visible=true;tree.Paused=true;
            GD.Print("TRAIL paused");
        }
        else
        {
            GD.Print($"TRAIL resumed frozen={_stepsAtPause==_world.MotionSteps}");
            _menu.Visible=false;tree.Paused=false;
        }
    }
}
