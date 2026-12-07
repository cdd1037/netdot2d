using Godot;
namespace Demo;
public partial class ScenePickup : Node2D
{
    public override void _Ready()=>GD.Print($"SCENE pickup ready {Name}");
    public override void _ExitTree()=>GD.Print($"SCENE pickup exit {Name}");
}
