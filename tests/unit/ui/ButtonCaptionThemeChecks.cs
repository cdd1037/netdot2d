using Godot;

internal static partial class UnitChecks
{
    private static void ButtonCaptionTheme()
    {
        var theme=new Theme {DefaultFont=new FontFile("",_=>(10,4),(text,_,_)=>text.Length*8)};
        Color normal=new(.9f,.8f,.7f),focus=new(1,1,0),hover=new(0,1,0),pressed=new(0,0,1),
            hoverPressed=new(1,0,1),disabled=new(.5f,.5f,.5f),outline=new(1,0,0);
        theme.SetColor("font_color","Button",normal);
        theme.SetColor("font_focus_color","Button",focus);
        theme.SetColor("font_hover_color","Button",hover);
        theme.SetColor("font_pressed_color","Button",pressed);
        theme.SetColor("font_hover_pressed_color","Button",hoverPressed);
        theme.SetColor("font_disabled_color","Button",disabled);
        theme.SetColor("font_outline_color","Button",outline);
        theme.SetConstant("outline_size","Button",2);

        using var scene=new SceneTree(_=>null){ViewportSize=new(360,250)};
        var root=new Control {Theme=theme};
        foreach(Button button in new Button[]{new(),new MenuButton(),new OptionButton()})
        {
            button.Text="Caption";
            button.Size=new(200,40);
            button.ToggleMode=true;
            button.FocusMode=Control.FocusModeEnum.All;
            root.AddChild(button);
        }
        scene.Start(root);
        new UiFocus(root.GetChildren().OfType<Control>().ToArray()).Attach();
        foreach(Button button in root.GetChildren().OfType<Button>())
        {
            string type=button.GetType().Name;
            var fallback=new Texture2D("fallback",8,8);
            var explicitIcon=new Texture2D("explicit",8,8);
            button.AddThemeIconOverride("icon",fallback);
            Check(button.Icon is null&&ReferenceEquals(button.ResolvedIcon,fallback),type+" resolves a themed default icon");
            button.Icon=explicitIcon;
            Check(ReferenceEquals(button.ResolvedIcon,explicitIcon),type+" honors an explicit icon before the theme");
            button.Icon=null;
            Expect(normal);
            button.GrabFocus();
            Expect(focus);
            button.GrabFocus(hideFocus:true);
            Expect(normal);
            button.GrabFocus();
            button.NotifyMouseOver(true);
            Expect(hover);
            button.SetPressedNoSignal(true);
            Expect(hoverPressed);
            button.NotifyMouseOver(false);
            Expect(pressed);
            button.Disabled=true;
            Expect(disabled);
            button.AddThemeColorOverride("font_outline_color",Colors.Transparent);
            Check(button.DrawList().Count(c=>c.Text?.Line=="Caption")==1,type+" skips invisible outline");

            void Expect(Color ink)
            {
                var calls=button.DrawList().Where(c=>c.Text?.Line=="Caption").ToArray();
                Check(calls is [var border,var fill]&&border.Text!.Outline==2&&border.Color==outline&&
                    fill.Text!.Outline==0&&fill.Color==ink&&border.Text.Baseline==fill.Text.Baseline&&
                    border.Text.Width==fill.Text.Width,type+" uses the current caption role and draws the outline before fill");
            }
        }
        Console.WriteLine("PASS button, menu and option caption share theme state, focus and outline");
    }
}
