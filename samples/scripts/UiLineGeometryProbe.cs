using Godot;

namespace Demo;

public partial class UiLineGeometryProbe:Control
{
    public override void _Ready()
    {
        foreach(var name in new[]{"Left","Center","Right"})
        {
            var edit=GetNode<LineEdit>(name);
            edit.CaretForceDisplayed=true;
            var style=edit.GetThemeStylebox(edit.Editable?"normal":"read_only");
            GD.Print(FormattableString.Invariant($"LINEBOX {name} caret={edit.CaretColumn} width={edit.GetThemeConstant("caret_width")} margins={style.GetMargin(Side.Left):0},{style.GetMargin(Side.Top):0},{style.GetMargin(Side.Right):0},{style.GetMargin(Side.Bottom):0}"));
        }
    }
}
