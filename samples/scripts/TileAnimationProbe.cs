using Godot;

namespace Demo;

public partial class TileAnimationProbe : Node2D
{
    private int _frame,_captureFrame;
    public override void _Ready()
    {
        var args=OS.GetCmdlineUserArgs();
        if(args.Length==1)int.TryParse(args[0],out _captureFrame);
        GetNode<TileMapLayer>("Dynamic").SetCell(new Vector2I(17,8),0,Vector2I.Zero,4096);
    }
    public override void _Process(double delta)
    {
        if(++_frame==_captureFrame)GetTree()?.Quit();
    }
}
