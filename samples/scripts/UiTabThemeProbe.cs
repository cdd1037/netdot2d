using Godot;

namespace Demo;

public partial class UiTabThemeProbe:TabContainer
{
    private int _frame,_exitOn;
    public override void _Ready()
    {
        Theme=Skin(3,7);
        for(int i=0;i<GetTabCount();i++)SetTabTitle(i,"");
        SetTabDisabled(2,true);
        var args=OS.GetCmdlineUserArgs();
        if(args.Length==1)int.TryParse(args[0],out _exitOn);
    }
    public override void _Process(double delta)
    {
        switch(++_frame)
        {
            case 2: Report("initial");break;
            case 3: CurrentTab=1;TabsPosition=TabPosition.Top;break;
            case 5: Report("switch");break;
            case 6: Theme=Skin(7,4);break;
            case 8: Report("retheme");break;
            case 9: SetTabHidden(0,true);SetTabHidden(2,true);break;
            case 11: Report("all-hidden");break;
            case 12: SetTabHidden(0,false);SetTabHidden(1,false);break;
            case 14: Report("shown");break;
            case 15: SetTabHidden(0,true);break;
            case 17: Report("replacement");break;
            case 18: SetTabHidden(1,true);break;
            case 20: Report("deselected");break;
            case 21: SetTabHidden(0,false);SetTabHidden(1,false);CurrentTab=1;TabsPosition=TabPosition.Bottom;break;
            case 23: Report("bottom");break;
            case 24: OffsetRight=OffsetLeft+92;CurrentTab=0;break;
            case 26: Report("overflow-left");break;
            case 27: CurrentTab=1;break;
            case 29: Report("overflow-right");break;
        }
        if(_frame==_exitOn)GetTree()?.Quit();
    }
    private static Theme Skin(int top,int margin)
    {
        var t=new Theme();
        t.SetStylebox("tabbar_background","TabContainer",Box(new(.125f,.125f,.125f),5,top,4,3));
        t.SetStylebox("panel","TabContainer",Box(new(.5f,.25f,.125f),4,2,4,3));
        var selected=Box(new(.25f,.5f,.75f),21,6,21,7);
        selected.BorderWidthTop=3;selected.BorderColor=new(.75f,.125f,.125f);
        t.SetStylebox("tab_selected","TabContainer",selected);
        t.SetStylebox("tab_unselected","TabContainer",Box(new(.25f,.25f,.25f),16,5,16,5));
        t.SetStylebox("tab_hovered","TabContainer",Box(new(.5f,.5f,.125f),19,5,19,5));
        t.SetStylebox("tab_disabled","TabContainer",Box(new(.125f,.125f,.25f),16,3,16,4));
        using var arrow=Image.CreateEmpty(7,5,false,Image.Format.Rgba8);
        arrow.Fill(new Color(.75f,.75f,.125f));
        t.SetIcon("increment","TabContainer",ImageTexture.CreateFromImage(arrow));
        t.SetIcon("decrement","TabContainer",ImageTexture.CreateFromImage(arrow));
        t.SetConstant("side_margin","TabContainer",margin);
        t.SetConstant("tab_separation","TabContainer",4);
        return t;
    }
    private static StyleBoxFlat Box(Color color,int left,int top,int right,int bottom)=>new()
    {
        BgColor=color,ContentMarginLeft=left,ContentMarginTop=top,
        ContentMarginRight=right,ContentMarginBottom=bottom
    };
    private void Report(string stage)
    {
        if(CurrentTab<0){GD.Print($"TABS {stage} current=-1");return;}
        var page=GetCurrentTabControl()!;
        GD.Print(FormattableString.Invariant($"TABS {stage} current={CurrentTab} hidden={IsTabHidden(0)},{IsTabHidden(1)},{IsTabHidden(2)} visible={page.Visible} position={TabsPosition} rect={page.Position.X:0},{page.Position.Y:0}:{page.Size.X:0},{page.Size.Y:0}"));
    }
}
