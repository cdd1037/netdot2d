using Godot;

internal static partial class UnitChecks
{
    private static void SpinBoxThemeStates()
    {
        using var scene=new SceneTree(_=>null);
        var theme=new Theme();
        var inherited=new PanelContainer{Theme=theme};
        var parent=new Control{Size=new(100,41)};
        var spin=new SpinBox{Size=new(100,41),Value=5,MaxValue=9};
        inherited.AddChild(parent);
        parent.AddChild(spin);
        scene.Start(inherited);
        theme.SetConstant("buttons_width","SpinBox",16);
        theme.SetConstant("field_and_buttons_separation","SpinBox",4);
        theme.SetConstant("buttons_vertical_separation","SpinBox",3);
        theme.SetConstant("icon_max_width","SpinBox",10);
        var normal=new Color(.9f,.8f,.7f);
        var hover=new Color(.1f,.2f,.3f);
        var pressed=new Color(.3f,.4f,.5f);
        var disabled=new Color(.5f,.6f,.7f);
        var gap=new Color(.2f,.4f,.6f);
        var edge=new Color(.6f,.4f,.2f);
        var up=new Texture2D("normal",9,5);
        var upHover=new Texture2D("hover",21,9);
        var upPressed=new Texture2D("pressed",9,5);
        var upDisabled=new Texture2D("disabled",9,5);
        theme.SetIcon("up","SpinBox",up);
        theme.SetIcon("up_hover","SpinBox",upHover);
        theme.SetIcon("up_pressed","SpinBox",upPressed);
        theme.SetIcon("up_disabled","SpinBox",upDisabled);
        theme.SetColor("up_icon_modulate","SpinBox",normal);
        theme.SetColor("up_hover_icon_modulate","SpinBox",hover);
        theme.SetColor("up_pressed_icon_modulate","SpinBox",pressed);
        theme.SetColor("up_disabled_icon_modulate","SpinBox",disabled);
        theme.SetStylebox("up_background_hovered","SpinBox",new StyleBoxFlat{BgColor=hover});
        theme.SetStylebox("up_background_pressed","SpinBox",new StyleBoxFlat{BgColor=pressed});
        theme.SetStylebox("down_background_disabled","SpinBox",new StyleBoxFlat{BgColor=disabled});
        theme.SetStylebox("up_down_buttons_separator","SpinBox",new StyleBoxFlat{BgColor=gap});
        theme.SetStylebox("field_and_buttons_separator","SpinBox",new StyleBoxFlat{BgColor=edge});
        _=spin.GetCombinedMinimumSize();
        Check(spin.GetLineEdit().OffsetRight==-20,"SpinBox field reserves stepper width and separator");
        Check(spin.GetLineEdit().ThemeTypeVariation.Value=="SpinBoxInnerLineEdit","SpinBox inner field exposes its theme variation");

        CanvasItem.Rectangle Icon(Texture2D icon)=>spin.DrawList().Single(command=>command.Texture==icon);
        bool Patch(Rect2 bounds,Color color)=>spin.DrawList().Any(r=>r.Texture is null&&r.Rect==bounds&&r.Color==color);
        Check(Icon(up).Rect==new Rect2(87,7,9,5)&&Icon(up).Color==normal,"SpinBox normal icon and integral centering");
        Check(Patch(new(84,19,16,3),gap)&&Patch(new(80,0,4,41),edge),"SpinBox paints both theme separator rectangles");
        spin._GuiInput(new InputEventMouseMotion{Position=new(99,18)});
        Check(Icon(upHover).Rect==new Rect2(87,7,10,4)&&Icon(upHover).Color==hover&&Patch(new(84,0,16,19),hover),
            "SpinBox hover picks state style, max-width aspect-scaled icon and tint");
        spin._GuiInput(new InputEventMouseButton{Position=new(99,19),ButtonIndex=MouseButton.Left,Pressed=true});
        Check(spin.Value==5,"SpinBox vertical separator does not intercept step clicks");
        spin._GuiInput(new InputEventMouseButton{Position=new(99,18),ButtonIndex=MouseButton.Left,Pressed=true});
        Check(spin.Value==6&&Icon(upPressed).Color==pressed&&Patch(new(84,0,16,19),pressed),"SpinBox button press picks pressed theme and changes value");
        spin._GuiInput(new InputEventMouseButton{Position=new(99,18),ButtonIndex=MouseButton.Left,Pressed=false});
        Check(Icon(upHover).Color==hover,"SpinBox release restores hovered theme");
        spin.NotifyMouseOver(true);spin.NotifyMouseOver(false);
        Check(Icon(up).Color==normal,"SpinBox pointer exit restores normal theme");
        spin.Value=9;
        Check(Icon(upDisabled).Color==disabled,"SpinBox maximum value uses disabled icon tint");
        spin.Editable=false;
        Check(Patch(new(84,22,16,19),disabled),"SpinBox read-only uses the disabled style for both buttons");

        var legacy=new Texture2D("legacy",19,11);
        spin.AddThemeIconOverride("updown",legacy);
        Check(Icon(legacy).Rect==new Rect2(83,15,19,11)&&!spin.DrawList().Any(r=>r.Texture==upDisabled),
            "SpinBox legacy updown renders once centered and replaces both arrows");
        spin.AddThemeConstantOverride("set_min_buttons_width_from_icons",0);
        spin.AddThemeConstantOverride("buttons_width",8);
        _=spin.GetCombinedMinimumSize();
        Check(spin.GetLineEdit().OffsetRight==-12,"SpinBox fixed-width buttons can be narrower than an icon");
        spin.AddThemeConstantOverride("buttons_width",-1);
        _=spin.GetCombinedMinimumSize();
        Check(spin.GetLineEdit().OffsetRight==-14,"SpinBox automatic width uses the maximum icon width with the theme cap");
        spin.Editable=true;spin.Value=5;
        spin._GuiInput(new InputEventMouseButton{Position=new(89,15),ButtonIndex=MouseButton.Left,Pressed=true});
        spin._GuiInput(new InputEventMouseButton{Position=new(100,15),ButtonIndex=MouseButton.Left,Pressed=true});
        Check(spin.Value==5,"SpinBox narrow stepper excludes clicks on either side");
        spin._GuiInput(new InputEventMouseButton{Position=new(90,15),ButtonIndex=MouseButton.Left,Pressed=true});
        Check(spin.Value==6,"SpinBox width change takes effect in hit-testing");
        Console.WriteLine("PASS SpinBox theme states, separators, interaction geometry and legacy updown");
    }
}
