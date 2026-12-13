using Godot;

internal static partial class UnitChecks
{
    private static void PopupMenuOutlineTheme()
    {
        var theme=new Theme {DefaultFont=new FontFile("",_=>(10,4),(text,_,_)=>text.Length*8)};
        using var scene=new SceneTree(_=>null){ViewportSize=new(360,250)};
        var root=new Control {Theme=theme};
        var menuButton=new MenuButton {Size=new(170,20)};
        root.AddChild(menuButton);
        var menu=menuButton.GetPopup();
        menu.AddItem("Hovered");
        menu.AddItem("Normal");
        menu.AddItem("Disabled");
        menu.SetItemDisabled(2,true);
        menu.AddSeparator("Section");
        var normalInk=new Color(.9f,.8f,.7f);
        var outlineInk=new Color(1,0,0);
        var hoverInk=new Color(0,0,1);
        var disabledInk=new Color(.4f,.4f,.4f);
        var separatorInk=new Color(0,1,0);
        theme.SetConstant("outline_size","PopupMenu",3);
        theme.SetColor("font_outline_color","PopupMenu",outlineInk);
        theme.SetColor("font_color","PopupMenu",normalInk);
        theme.SetColor("font_hover_color","PopupMenu",hoverInk);
        theme.SetColor("font_disabled_color","PopupMenu",disabledInk);
        theme.SetConstant("separator_outline_size","PopupMenu",1);
        theme.SetColor("font_separator_outline_color","PopupMenu",separatorInk);
        scene.Start(root);
        menuButton.ShowPopup();
        Check(menu.IsPopupVisible,"open menu before inspecting themed text");
        var menuCalls=menu.DrawList();
        CheckCaption("Hovered",outlineInk,3,hoverInk);
        CheckCaption("Normal",outlineInk,3,normalInk);
        CheckCaption("Disabled",outlineInk,3,disabledInk);
        CheckCaption("Section",separatorInk,1,null);

        menu.AddThemeColorOverride("font_outline_color",Colors.Transparent);
        menuCalls=menu.DrawList();
        Check(menuCalls.Count(c=>c.Text is {Line:"Normal",Outline:0})==1&&
            !menuCalls.Any(c=>c.Text is {Line:"Normal",Outline:>0}),
            "transparent outline emits no ordinary popup command");
        CheckCaption("Section",separatorInk,1,null);

        menu.AddThemeColorOverride("font_outline_color",outlineInk);
        menu.AddThemeConstantOverride("outline_size",0);
        Check(menu.DrawList().Count(c=>c.Text is {Line:"Normal"})==1,
            "zero outline size emits only the normal popup fill");
        Console.WriteLine("PASS popup menu draws ordinary and separator outlines before fill using their own theme keys");

        void CheckCaption(string label,Color outlineColor,int outlineSize,Color? fillColor)
        {
            var calls=menuCalls.Where(c=>c.Text?.Line==label).ToArray();
            Check(calls is [var outline,var fill]&&outline.Text!.Outline==outlineSize&&
                outline.Color==outlineColor&&fill.Text!.Outline==0&&
                (fillColor is null||fill.Color==fillColor)&&outline.Text.Baseline==fill.Text.Baseline&&
                outline.Text.Width==fill.Text.Width,"popup outline precedes fill without changing alignment or width: "+label);
        }
    }
}
