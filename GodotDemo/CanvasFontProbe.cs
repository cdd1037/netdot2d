using Godot;

namespace Demo;

public partial class CanvasFontProbe : Node2D
{
    public override void _Ready()
    {
        GetNode<Button>("Hud/TestClick").Pressed+=()=>GD.Print("STRETCH click");
        GD.Print("STRETCH ready");
    }
}
