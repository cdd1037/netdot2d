using Godot;
namespace Demo;

public partial class CommonUiProbe:Control
{
    private bool _reported;
    public override void _Ready()
    {
        var one=GetNode<CheckButton>("Check");
        var two=GetNode<CheckBox>("Box");
        var horizontal=GetNode<HSlider>("Horizontal");
        var vertical=GetNode<VSlider>("Vertical");
        var progress=GetNode<ProgressBar>("Progress");
        one.ButtonDown+=()=>GD.Print("COMMON down");
        one.Toggled+=v=>GD.Print($"COMMON check {v}");
        one.Pressed+=()=>GD.Print($"COMMON pressed {one.ButtonPressed}");
        one.ButtonUp+=()=>GD.Print("COMMON up");
        two.Toggled+=v=>GD.Print($"COMMON box {v}");
        horizontal.DragStarted+=()=>GD.Print("COMMON horizontal begin");
        horizontal.DragEnded+=v=>GD.Print($"COMMON horizontal end {v}");
        horizontal.ValueChanged+=v=>{progress.Value=v;GD.Print($"COMMON horizontal {v:0.##} progress {progress.Value:0.##}");};
        vertical.DragStarted+=()=>GD.Print("COMMON vertical begin");
        vertical.DragEnded+=v=>GD.Print($"COMMON vertical end {v}");
        vertical.ValueChanged+=v=>GD.Print($"COMMON vertical {v:0.##}");
    }
    public override void _Process(double delta)
    {
        if(_reported)return;
        _reported=true;
        foreach(string path in new[]{"Margin","Margin/Grid","Margin/Grid/Color","Margin/Grid/Center","Margin/Grid/Center/Picture","Margin/Grid/Square"})
        {
            var child=GetNode<Control>(path);
            if(child.Size.X<=0){_reported=false;return;}
        }
        foreach(string path in new[]{"Margin","Margin/Grid","Margin/Grid/Color","Margin/Grid/Center","Margin/Grid/Center/Picture","Margin/Grid/Square"})
        {
            var c=GetNode<Control>(path);
            GD.Print($"COMMON layout {c.Name} {c.GlobalPosition.X:0.##},{c.GlobalPosition.Y:0.##} {c.Size.X:0.##}x{c.Size.Y:0.##}");
        }
        GD.Print("COMMON ready");
    }
}
