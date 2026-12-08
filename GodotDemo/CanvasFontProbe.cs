using Godot;

namespace Demo;

public partial class CanvasFontProbe : Node2D
{
    public override void _Ready()
    {
        var target=GetNode<Button>("Hud/TestClick");
        target.Pressed+=()=>GD.Print("STRETCH click");
        target.MouseEntered+=()=>GD.Print("STRETCH enter");
        target.MouseExited+=()=>GD.Print("STRETCH exit");
        GD.Print("STRETCH ready");
    }
}
