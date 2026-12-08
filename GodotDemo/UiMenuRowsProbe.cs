using Godot;

namespace Demo;

public partial class UiMenuRowsProbe:Control
{
    private OptionButton _options=null!;
    private int _frame,_exitOn;
    public override void _Ready()
    {
        _options=GetNode<OptionButton>("Select");
        var menu=_options.GetPopup();
        menu.AddCheckItem("",32);
        menu.SetItemChecked(1,true);
        menu.AddSeparator("",33);
        GD.Print($"MENU imported count={menu.ItemCount} icon={_options.GetItemIcon(0)?.GetWidth()} ids={menu.GetItemId(0)},{menu.GetItemId(1)},{menu.GetItemId(2)}");
        var args=OS.GetCmdlineUserArgs();
        if(args.Length==1)int.TryParse(args[0],out _exitOn);
    }
    public override void _Process(double delta)
    {
        if(++_frame==2)_options.ShowPopup();
        if(_frame==5)
        {
            var menu=_options.GetPopup();
            GD.Print($"MENU checkable={menu.IsItemCheckable(1)} checked={menu.IsItemChecked(1)} separator={menu.IsItemSeparator(2)} themeicon={menu.GetThemeIcon("checked")?.GetWidth()}");
        }
        if(_frame==_exitOn)GetTree()?.Quit();
    }
}
