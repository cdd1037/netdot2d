using Godot;

namespace Demo;

public partial class UiScrollGapProbe:Control
{
    private ScrollContainer _v=null!,_h=null!;
    private Control _vBody=null!,_hBody=null!;
    private int _frame,_exitOn;
    public override void _Ready()
    {
        _v=GetNode<ScrollContainer>("Vertical");_vBody=_v.GetNode<Control>("Content");
        _h=GetNode<ScrollContainer>("Horizontal");_hBody=_h.GetNode<Control>("Content");
        var args=OS.GetCmdlineUserArgs();
        if(args.Length==1)int.TryParse(args[0],out _exitOn);
    }
    public override void _Process(double delta)
    {
        switch(++_frame)
        {
            case 2: Report("initial");break;
            case 3:
                Theme!.SetConstant("scrollbar_h_separation","ScrollContainer",8);
                Theme.SetConstant("scrollbar_v_separation","ScrollContainer",9);
                break;
            case 5: Report("theme");break;
            case 6:
                _v.AddThemeConstantOverride("scrollbar_h_separation",0);
                _h.AddThemeConstantOverride("scrollbar_v_separation",0);
                break;
            case 8: Report("zero");break;
            case 9:
                Theme=null;
                _v.RemoveThemeConstantOverride("scrollbar_h_separation");
                _h.RemoveThemeConstantOverride("scrollbar_v_separation");
                break;
            case 11: Report("default");break;
            case 12:
                var skin=new Theme();
                AddBar(skin,false);AddBar(skin,true);
                Theme=skin;
                _v.ScrollVertical=44;_h.ScrollHorizontal=13;
                break;
            case 15: Report("skin");break;
        }
        if(_frame==_exitOn)GetTree()?.Quit();
    }
    private static void AddBar(Theme skin,bool vertical)
    {
        string type=vertical?"VScrollBar":"HScrollBar";
        skin.SetStylebox("scroll",type,new StyleBoxFlat
        {
            BgColor=new Color(.125f,.25f,.25f),
            ContentMarginLeft=4,ContentMarginRight=4,ContentMarginTop=4,ContentMarginBottom=4
        });
        skin.SetStylebox("grabber",type,new StyleBoxFlat
        {
            BgColor=new Color(.75f,.25f,.125f),
            ContentMarginLeft=5,ContentMarginRight=5,ContentMarginTop=5,ContentMarginBottom=5
        });
        skin.SetConstant(vertical?"padding_left":"padding_top",type,1);
        skin.SetConstant(vertical?"padding_right":"padding_bottom",type,2);
    }
    private void Report(string stage)=>
        GD.Print(FormattableString.Invariant($"GAP {stage} v={_vBody.Size.X:0},{_v.GetCombinedMinimumSize().X:0} h={_hBody.Size.Y:0},{_h.GetCombinedMinimumSize().Y:0}"));
}
