using Godot;
namespace Demo;
public partial class TextProbe : Control
{
    internal const string Replacement="设置已保存，返回主菜单。继续探索奇妙世界！";
    public override void _Ready()
    {
        GetNode<Button>("Change").Pressed+=()=>GetNode<Label>("Caption").Text=Replacement;
    }
    public void Report(string phase)
    {
        var l=GetNode<Label>("Caption");
        GD.Print(FormattableString.Invariant($"TEXT {phase} rect={l.GlobalPosition.X:0.###},{l.GlobalPosition.Y:0.###},{l.Size.X:0.###},{l.Size.Y:0.###} lines={l.GetLineCount()} value={l.Text}"));
    }
}
