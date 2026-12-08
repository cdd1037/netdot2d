using Godot;
namespace Demo;
public partial class UiProbe : Control
{
    private static readonly string[] Names=["Row/Left/A","Row/Left/B","Row/C"];
    public override void _Ready()
    {
        foreach(var path in Names)
        {
            var b=GetNode<Button>(path);
            b.FocusEntered+=()=>GD.Print($"UI focus {b.Name}");
            b.Pressed+=()=>GD.Print($"UI press {b.Name}");
        }
    }
    public void BeginFocus()=>GetNode<Button>(Names[0]).GrabFocus();
    public void Report(string phase)
    {
        Print(this,phase);
        foreach(var name in Names)Print(GetNode<Button>(name),phase);
    }
    private static void Print(Control c,string phase)=>GD.Print(FormattableString.Invariant(
        $"UI {phase} {c.Name} {c.GlobalPosition.X:0.###},{c.GlobalPosition.Y:0.###} {c.Size.X:0.###}x{c.Size.Y:0.###}"));
}
