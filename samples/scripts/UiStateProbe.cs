using Godot;

namespace Demo;

public partial class UiStateProbe:Control
{
    public override void _Ready()
    {
        var hot=GetNode<HSlider>("SliderHot");
        hot.GrabFocus();
        var radio=GetNode<CheckBox>("RadioOn");
        radio.ButtonGroup=new ButtonGroup();
        foreach(var name in new[]{"SliderHot","SliderPlain","SliderDisabled"})
        {
            var slider=GetNode<Slider>(name);
            GD.Print(FormattableString.Invariant($"STATE {name} focus={slider.HasFocus()} editable={slider.Editable} value={slider.Value:0}"));
        }
    }
}
