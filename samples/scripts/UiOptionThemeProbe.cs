using Godot;

namespace Demo;

public partial class UiOptionThemeProbe:Control
{
    private OptionButton _active=null!;
    private int _frame,_exitOn;
    public override void _Ready()
    {
        foreach(var name in new[]{"Active","Disabled"})
        {
            var button=GetNode<OptionButton>(name);
            var arrow=button.GetThemeIcon("arrow");
            var size=button.GetMinimumSize();
            GD.Print(FormattableString.Invariant($"OPTION {name} arrow={arrow?.GetWidth()} margin={button.GetThemeConstant("arrow_margin")} min={size.X:0},{size.Y:0}"));
        }
        _active=GetNode<OptionButton>("Active");
        Theme!.SetConstant("probe_far","PopupMenu",37);
        var local=new Theme();
        local.SetConstant("probe_near","PopupMenu",19);
        _active.Theme=local;
        var own=new Theme();
        own.SetConstant("probe_own","PopupMenu",61);
        _active.GetPopup().Theme=own;
        _active.AddItem("",42);
        var args=OS.GetCmdlineUserArgs();
        if(args.Length==1)int.TryParse(args[0],out _exitOn);
    }
    public override void _Process(double delta)
    {
        switch(++_frame)
        {
            case 1: Report("closed");break;
            case 2: _active.ShowPopup();break;
            case 4: Report("open");_active.GetPopup().Hide();break;
            case 6: Report("restored");break;
        }
        if(_frame==_exitOn)GetTree()?.Quit();
    }
    private void Report(string stage)
    {
        var popup=_active.GetPopup();
        GD.Print($"OPTION popup {stage} own={popup.GetThemeConstant("probe_own")} near={popup.GetThemeConstant("probe_near")} far={popup.GetThemeConstant("probe_far")}");
    }
}
