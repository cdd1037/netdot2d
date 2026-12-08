using Godot;

namespace Demo;

public partial class UiLayoutThemeProbe:Control
{
    private MarginContainer _margin=null!;
    private GridContainer _grid=null!;
    private Control _a=null!,_b=null!,_c=null!;
    private int _frame,_exitOn;
    public override void _Ready()
    {
        _margin=GetNode<MarginContainer>("Margin");
        _grid=GetNode<GridContainer>("Margin/Grid");
        _a=_grid.GetNode<Control>("A");_b=_grid.GetNode<Control>("B");_c=_grid.GetNode<Control>("C");
        var args=OS.GetCmdlineUserArgs();
        if(args.Length==1)int.TryParse(args[0],out _exitOn);
    }
    public override void _Process(double delta)
    {
        switch(++_frame)
        {
            case 2: Report("before");break;
            case 3:
                Theme!.SetConstant("margin_left","MarginContainer",6);
                Theme.SetConstant("margin_right","MarginContainer",2);
                break;
            case 5: Report("swap");break;
            case 6: _grid.AddThemeConstantOverride("h_separation",0);break;
            case 8: Report("zero");break;
            case 9: _b.Hide();break;
            case 11: Report("hide");break;
            case 12: Theme=null;_grid.RemoveThemeConstantOverride("h_separation");break;
            case 14: Report("restore");break;
        }
        if(_frame==_exitOn)GetTree()?.Quit();
    }
    private static string SizeText(Vector2 v)=>FormattableString.Invariant($"{v.X:0},{v.Y:0}");
    private static string RectText(Control n)=>$"{SizeText(n.Position)}:{SizeText(n.Size)}";
    private void Report(string state)=>GD.Print($"LAYOUT {state} min={SizeText(_margin.GetCombinedMinimumSize())} grid={RectText(_grid)} A={RectText(_a)} B={RectText(_b)} C={RectText(_c)}");
}
