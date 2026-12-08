using Godot;

namespace Demo;

public partial class UiThemeProbe:Control
{
    public override void _Ready()
    {
        var frame=GetNode<PanelContainer>("Frame");
        var icon=GetNode<CheckBox>("Icon");
        var style=(StyleBoxFlat)frame.GetThemeStylebox("panel");
        GD.Print($"THEME chain margin={style.GetMargin(Side.Left)} near={frame.GetThemeConstant("padding_marker")}");
        GD.Print($"THEME local icon={icon.GetThemeIcon("checked")?.GetWidth()}");
        icon.AddThemeConstantOverride("marker",63);
        GD.Print($"THEME scope own={icon.GetThemeConstant("marker")} label={icon.GetThemeConstant("marker","Label")}");
        icon.RemoveThemeConstantOverride("marker");
        GD.Print($"THEME native fallback={icon.GetThemeConstant("marker")}");

        var background=GetNode<ProgressBar>("Progress0").GetThemeStylebox("background");
        var fill=GetNode<ProgressBar>("Progress0").GetThemeStylebox("fill");
        var updated=new Theme();
        updated.SetTypeVariation("CompactPanel","PanelAccent");
        updated.SetTypeVariation("PanelAccent","PanelContainer");
        updated.SetStylebox("panel","PanelAccent",new StyleBoxFlat
        {
            BgColor=new Color(.125f,.5f,.25f),
            ContentMarginLeft=13,ContentMarginTop=8,ContentMarginRight=11,ContentMarginBottom=9
        });
        updated.SetStylebox("background","ProgressBar",background);
        updated.SetStylebox("fill","ProgressBar",fill);
        Theme=updated;
        GD.Print($"THEME switched margin={frame.GetThemeStylebox("panel").GetMargin(Side.Left)}");
    }
}
