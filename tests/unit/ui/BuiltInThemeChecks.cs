using Godot;

internal static partial class UnitChecks
{
    private static void BuiltInThemeAndLabel()
    {
        var tab=new TabContainer();
        var table=new Tree();
        var spin=new SpinBox();
        using var scene=new SceneTree(_=>null){ViewportSize=new(240,100)};
        var row=new HBoxContainer{Size=new(240,60)};
        var label=new Label{Text="倍率",TextMinimum=()=>new(40,18)};
        var fill=new Control{CustomMinimumSize=new(40,26)};
        row.AddChild(label);row.AddChild(fill);
        scene.Start(row);
        Layout2D.Arrange(scene.Root,scene.ViewportSize);
        Check(label.SizeFlagsVertical==Control.SizeFlags.ShrinkCenter&&label.Size.Y==18&&label.Position.Y==21,
            "a default Label uses its measured height and centers across its box row");
        label.SizeFlagsVertical=Control.SizeFlags.Fill;
        Layout2D.Arrange(scene.Root,scene.ViewportSize);
        Check(label.Size.Y==60&&label.Position.Y==0,"explicit Fill overrides the Label default");
        Check(tab.GetThemeConstant("side_margin")==8&&table.GetThemeConstant("icon_h_separation")==4,
            "built-in theme provides the tab margin and Tree icon gap");
        row.AddChild(tab);
        var project=scene.ProjectTheme=new Theme();
        project.SetConstant("side_margin","TabContainer",12);
        Check(tab.GetThemeConstant("side_margin")==12,"project theme precedes the built-in defaults");
        var ancestor=row.Theme=new Theme();
        ancestor.SetTypeVariation("CompactTabs","TabContainer");
        ancestor.SetConstant("side_margin","CompactTabs",5);
        tab.ThemeTypeVariation="CompactTabs";
        Check(tab.GetThemeConstant("side_margin")==5,"ancestor type variation precedes the project theme");
        tab.AddThemeConstantOverride("side_margin",0);
        table.AddThemeConstantOverride("icon_h_separation",0);
        Check(tab.GetThemeConstant("side_margin")==0&&table.GetThemeConstant("icon_h_separation")==0,
            "control overrides win even with zero");
        tab.RemoveThemeConstantOverride("side_margin");
        row.Theme=null;
        scene.ProjectTheme=null;
        Check(tab.GetThemeConstant("side_margin")==8,"removing themes restores the built-in default");
        Check(spin.GetThemeStylebox("up_background") is StyleBoxEmpty&&
            spin.GetThemeIcon("up")?.GetSize()==new Vector2(16,8)&&
            spin.GetLineEdit().GetThemeStylebox("normal") is StyleBoxFlat {BorderWidthBottom:2},
            "SpinBox takes its default arrows, backgrounds and embedded editor frame from theme");
        var empty=new StyleBoxEmpty();
        spin.GetLineEdit().AddThemeStyleboxOverride("normal",empty);
        Check(ReferenceEquals(spin.GetLineEdit().GetThemeStylebox("normal"),empty),
            "an explicit empty style box overrides a built-in field frame");
        var tooltip=new PanelContainer{ThemeTypeVariation="TooltipPanel"};
        var hint=new Label{ThemeTypeVariation="TooltipLabel"};
        tooltip.AddChild(hint);
        scene.Root.AddChild(tooltip);
        Check(tooltip.Style is StyleBoxFlat{BgColor.A:.5f}&&hint.UsesThemedText&&hint.GetThemeColor("font_color")==new Color(.875f,.875f,.875f),
            "default tooltip panel and text use built-in variations");
        var tooltipTheme=new Theme();
        var pale=new StyleBoxFlat{BgColor=new Color("ffffe1")};
        tooltipTheme.SetStylebox("panel","TooltipPanel",pale);
        tooltipTheme.SetColor("font_color","Label",Colors.White);
        tooltipTheme.SetColor("font_color","TooltipLabel",Colors.Black);
        tooltipTheme.SetFontSize("font_size","TooltipLabel",12);
        row.Theme=tooltipTheme;
        var trigger=new Control{Theme=new Theme()};
        row.AddChild(trigger);
        tooltip.ThemeParent=trigger;
        Check(ReferenceEquals(tooltip.Style,pale)&&hint.GetThemeColor("font_color")==Colors.Black&&hint.GetThemeFontSize("font_size")==12,
            "built-in tooltip variation names resolve in the full hovered control theme ancestry without project registration");
        TabIconTheme();
        Console.WriteLine("PASS centralized theme fallbacks, layout defaults and override precedence");
    }

    private static void TabIconTheme()
    {
        using var bitmap=Image.CreateEmpty(8,8,false,Image.Format.Rgba8);
        using var icon=ImageTexture.CreateFromImage(bitmap);
        var bar=new TabBar{Size=new(240,40)};
        var tabs=new TabContainer{Size=new(240,80)};
        for(int i=0;i<3;i++)
        {
            bar.AddTab("",icon);
            tabs.AddChild(new Control());
            tabs.SetTabTitle(i,"");
            tabs.SetTabIcon(i,icon);
        }
        CheckTint(bar,bar.SetTabDisabled);
        CheckTint(tabs,tabs.SetTabDisabled);

        void CheckTint(Control owner,Action<int,bool> setDisabled)
        {
            var defaultDraw=Icons();
            Check(defaultDraw.Length==3&&defaultDraw.All(draw=>draw.Color==Colors.White),
                "missing icon theme colors keep all tab artwork untinted");
            owner.AddThemeColorOverride("icon_selected_color",Colors.Red);
            owner.AddThemeColorOverride("icon_unselected_color",Colors.Green);
            owner.AddThemeColorOverride("icon_hovered_color",Colors.Blue);
            var faded=new Color(.8f,.7f,.6f,.3f);
            owner.AddThemeColorOverride("icon_disabled_color",faded);
            setDisabled(2,true);
            Check(ColorsMatch(Colors.Red,Colors.Green,faded),"tab icon tints resolve independently by state");
            MoveTo(1);
            Check(ColorsMatch(Colors.Red,Colors.Blue,faded),"an unselected hovered icon uses its hover tint");
            MoveTo(2);
            Check(ColorsMatch(Colors.Red,Colors.Green,faded),"disabled tint takes precedence over hover");
            setDisabled(0,true);
            MoveTo(0);
            Check(ColorsMatch(Colors.Red,Colors.Green,faded),"selected tint takes precedence over disabled and hover");

            CanvasItem.Rectangle[] Icons()=>owner.DrawList().Where(draw=>draw.Texture==icon).ToArray();
            bool ColorsMatch(params Color[] expected)=>Icons().Select(draw=>draw.Color).SequenceEqual(expected);
            void MoveTo(int index)
            {
                var r=Icons()[index].Rect;
                owner._GuiInput(new InputEventMouseMotion{Position=r.Position+r.Size/2});
            }
        }
    }
}
