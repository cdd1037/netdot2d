using Godot;
namespace Demo;
public partial class SceneUnused : Node2D
{
    public override void _Ready()=>GD.Print("SCENE ERROR superseded scene entered");
}
