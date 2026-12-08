using Godot;
namespace Demo;
public partial class SceneLevel : Node2D
{
    private static int _generation;
    private int _this;
    public override void _Ready()
    {
        _this=++_generation;
        GD.Print($"SCENE level ready {_this} current={GetTree()!.CurrentScene==this}");
    }
    public override void _Process(double delta)
    {
        SetProcess(false);
        if(_this==1) GetTree()!.ChangeSceneToFile("res://scenes/SceneLevel.tscn");
        else {GD.Print("SCENE pass");GetTree()!.Quit();}
    }
    public override void _ExitTree()=>GD.Print($"SCENE level exit {_this}");
}
