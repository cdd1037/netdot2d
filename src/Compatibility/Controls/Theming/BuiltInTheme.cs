namespace Godot;

/// <summary>Runtime fallbacks. Project, inherited and control overrides take precedence.</summary>
internal static class BuiltInTheme
{
    public static Theme Instance {get;}=Create();

    private static Theme Create()
    {
        var theme=new Theme();
        theme.SetConstant("side_margin","TabContainer",8);
        theme.SetConstant("icon_h_separation","Tree",4);
        AddTooltip(theme);
        theme.SetStylebox("panel",nameof(AcceptDialog),new StyleBoxFlat
        {
            BgColor=new(.10f,.12f,.16f),ContentMarginLeft=12,ContentMarginTop=12,ContentMarginRight=12,ContentMarginBottom=8
        });
        theme.SetConstant("buttons_separation",nameof(AcceptDialog),12);
        theme.SetConstant("title_height",nameof(AcceptDialog),28);
        theme.SetConstant("buttons_min_width",nameof(AcceptDialog),86);
        theme.SetConstant("buttons_min_height",nameof(AcceptDialog),28);
        theme.SetStylebox("panel",nameof(PopupPanel),new StyleBoxFlat{BgColor=new(.18f,.18f,.18f)});
        AddLineEdit(theme);
        SpinBoxTheme.AddDefaults(theme);
        return theme;
    }

    private static void AddTooltip(Theme theme)
    {
        theme.SetTypeVariation("TooltipPanel",nameof(PopupPanel));
        theme.SetStylebox("panel","TooltipPanel",new StyleBoxFlat
        {
            BgColor=new(0,0,0,.5f),ContentMarginLeft=8,ContentMarginRight=8,
            ContentMarginTop=2,ContentMarginBottom=2,
        });
        theme.SetTypeVariation("TooltipLabel",nameof(Label));
        theme.SetColor("font_color","TooltipLabel",new(.875f,.875f,.875f));
    }

    private static void AddLineEdit(Theme theme)
    {
        const string type=nameof(LineEdit);
        theme.SetConstant("minimum_character_width",type,4);
        theme.SetConstant("caret_width",type,1);

        var normal=RoundedField(new(.1f,.1f,.1f,.6f));
        normal.BorderWidthBottom=2;normal.BorderColor=new(0,0,0,.6f);
        var readOnly=RoundedField(new(.1f,.1f,.1f,.3f));
        readOnly.BorderWidthBottom=2;readOnly.BorderColor=new(0,0,0,.3f);
        var focus=RoundedField(Colors.Transparent);
        focus.DrawCenter=false;focus.BorderColor=new(1,1,1,.75f);focus.SetBorderWidthAll(2);
        theme.SetStylebox("normal",type,normal);
        theme.SetStylebox("read_only",type,readOnly);
        theme.SetStylebox("focus",type,focus);
        theme.SetColor("font_color",type,new(.875f,.875f,.875f));
        theme.SetColor("font_uneditable_color",type,new(.875f,.875f,.875f,.5f));
        theme.SetColor("font_placeholder_color",type,new(.875f,.875f,.875f,.6f));
        theme.SetColor("font_selected_color",type,Colors.White);
        theme.SetColor("caret_color",type,new(.95f,.95f,.95f));
        theme.SetColor("selection_color",type,new(.5f,.5f,.5f));
        theme.SetColor("clear_button_color",type,new(.875f,.875f,.875f));
        theme.SetColor("clear_button_color_pressed",type,Colors.White);
    }

    internal static StyleBoxFlat RoundedField(Color color)=>new()
    {
        BgColor=color,ContentMarginLeft=4,ContentMarginTop=4,ContentMarginRight=4,ContentMarginBottom=4,
        CornerRadiusTopLeft=3,CornerRadiusTopRight=3,CornerRadiusBottomLeft=3,CornerRadiusBottomRight=3,
        CornerDetail=5,
    };
}
