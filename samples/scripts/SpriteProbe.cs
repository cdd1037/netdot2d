using Godot;
namespace Demo;
public partial class SpriteProbe : Sprite2D
{
    public override void _Ready() => GD.Print("TRACE child-ready");
}
