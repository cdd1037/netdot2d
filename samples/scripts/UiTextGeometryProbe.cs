using Godot;

namespace Demo;

public partial class UiTextGeometryProbe:Control
{
    public override void _Ready()
    {
        Add(false,23);
        Add(true,113);
    }
    private void Add(bool readOnly,int y)
    {
        var edit=new TextEdit{Position=new(24,y),Size=new(200,76),Text="你\n好",Editable=!readOnly};
        AddChild(edit);
        var box=edit.GetThemeStylebox(readOnly?"read_only":"normal");
        GD.Print(FormattableString.Invariant($"TEXTBOX readonly={readOnly} lines={edit.GetLineCount()} margin={box.GetMargin(Side.Left):0},{box.GetMargin(Side.Top):0}"));
    }
}
