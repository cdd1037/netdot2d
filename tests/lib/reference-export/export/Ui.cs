using Godot;
using NetDot2D.Pack;
using System.Security.Cryptography;

public partial class Export
{
    private static TextFitRecord? ReadTextFit(bool enabled,int minimum,int maximum)=>
        !enabled&&minimum==10&&maximum==60?null:new(enabled,minimum,maximum);

    private LabelRecord ReadLabel(Label l,string here)
    {
        if((int)l.VerticalAlignment is <0 or >2)
            throw new InvalidDataException($"{here}: unsupported vertical alignment");
        return Caption(l,here,l.Text,(int)l.HorizontalAlignment) with {
            Spacing=l.GetThemeConstant("line_spacing"),Wrap=(int)l.AutowrapMode,Vertical=(int)l.VerticalAlignment,
            ClipText=l.ClipText,Overrun=(int)l.TextOverrunBehavior,MaxLines=l.MaxLinesVisible,
            FontFit=ReadTextFit(l.ResizeFontToFit,l.MinimumFontSize,l.MaximumFontSize),
            Settings=l.LabelSettings is {} a ? new(a.Font is {} face?SaveFontAsset(face,here,out _):null,a.Font?.ResourcePath,
                a.FontSize,a.LineSpacing,Rgba(a.FontColor),a.OutlineSize,Rgba(a.OutlineColor),a.ShadowSize,a.ShadowOffset.X,a.ShadowOffset.Y,Rgba(a.ShadowColor)):null
        };
    }
    private static bool CommonUiProperty(Control c,string key,Variant value) =>
        (c is ColorRect&&key=="color") ||
        (c is TextureRect&&key is "texture" or "expand_mode" or "stretch_mode" or "flip_h" or "flip_v") ||
        key is "theme" or "theme_type_variation" or "tooltip_text" or "mouse_default_cursor_shape" || IsThemeOverride(key) ||
        (c is LineEdit&&key is "text" or "placeholder_text" or "editable" or "select_all_on_focus" or "max_length" or "context_menu_enabled" or "clear_button_enabled" or "alignment" or "keep_editing_on_text_submit") ||
        (c is TabContainer&&(key is "current_tab" or "tabs_visible" or "tabs_position" or "use_hidden_tabs_for_min_size"||
            key.Split('/',2) is [var tabKey,"title" or "hidden" or "disabled"]&&
            tabKey.StartsWith("tab_",StringComparison.Ordinal)&&int.TryParse(tabKey.AsSpan(4),out int tabIndex)&&tabIndex>=0)) ||
        (c is Tree&&key is "columns" or "hide_root" or "column_titles_visible" or "select_mode") ||
        (c is HFlowContainer&&key=="alignment") ||
        (c is BoxContainer&&key=="reverse_sort") ||
        key is "focus_neighbor_left" or "focus_neighbor_top" or "focus_neighbor_right" or "focus_neighbor_bottom" ||
        (c is SpinBox&&key is "format" or "plural_format" or "format_auto_translate_mode" or "editable" or "select_all_on_focus" or "update_on_text_changed" or "custom_arrow_step" or "alignment") ||
        (c is OptionButton&&(key is "selected" or "allow_reselect" or "fit_to_longest_item" or "item_count"||
            key.StartsWith("popup/item_",StringComparison.Ordinal)&&key.Split('/',3) is [_,_,var option]&&option is "text" or "id" or "disabled" or "separator" or "icon")) ||
        (c is TextureButton&&key is "texture_normal" or "texture_pressed" or "texture_hover" or "texture_disabled" or "texture_focused" or "stretch_mode" or "ignore_texture_size" or "flip_h" or "flip_v") ||
        (c is RichTextLabel&&key is "text" or "bbcode_enabled" or "fit_content" or "scroll_active" or "scroll_following" or "autowrap_mode" or "selection_enabled" or "visible_characters" or "visible_characters_behavior" or "horizontal_alignment" or
            "resize_font_to_fit" or "minimum_font_size" or "maximum_font_size") ||
        (c is MarginContainer&&key is "theme_override_constants/margin_left" or "theme_override_constants/margin_top" or
            "theme_override_constants/margin_right" or "theme_override_constants/margin_bottom") ||
        (c is CenterContainer&&key=="use_top_left") ||
        (c is GridContainer&&key is "columns" or "theme_override_constants/h_separation" or "theme_override_constants/v_separation") ||
        (c is BaseButton&&key is "disabled" or "toggle_mode" or "button_pressed" or "action_mode") ||
        (c is Button&&key is "text" or "alignment" or "flat" or "theme_override_fonts/font" or "theme_override_font_sizes/font_size" or "theme_override_colors/font_color") ||
        (c is Godot.Range&&key is "min_value" or "max_value" or "step" or "page" or "value" or "rounded" or "allow_greater" or "allow_lesser") ||
        (c is Slider&&key is "editable" or "scrollable" or "tick_count" or "ticks_on_borders" or "ticks_position" or "theme_override_constants/center_grabber") ||
        (c is ProgressBar&&key is "fill_mode" or "show_percentage" or "indeterminate" or "theme_override_fonts/font" or "theme_override_font_sizes/font_size" or "theme_override_colors/font_color") ||
        (c is ScrollContainer&&key is "scroll_horizontal" or "scroll_vertical" or "follow_focus" or
            "horizontal_scroll_mode" or "vertical_scroll_mode" or "scroll_horizontal_by_default" or
            "scroll_horizontal_custom_step" or "scroll_vertical_custom_step") ||
        key=="mouse_force_pass_scroll_events" ||
        (key=="clip_contents"&&(c is not ScrollContainer||value.AsBool()));
        private static bool IsThemeOverride(string key)=>key.StartsWith("theme_override_",StringComparison.Ordinal)&&
        key.Split('/',2) is [var prefix,var name]&&name.Length>0&&prefix is "theme_override_colors" or "theme_override_constants" or "theme_override_fonts" or "theme_override_font_sizes" or "theme_override_styles" or "theme_override_icons";
    private ThemeRecord? ReadProjectTheme()
    {
        string path=ProjectSettings.GetSetting("gui/theme/custom").AsString();
        if(path.Length==0)return null;
        return ReadTheme(ResourceLoader.Load<Theme>(path)??throw new InvalidDataException("project.godot: cannot load custom Theme "+path),path);
    }
    private ThemeRecord ReadTheme(Theme theme,string here)
    {
        var items=new List<ThemeItem>();
        var variations=new List<ThemeVariationRecord>();
        foreach(var type in theme.GetTypeList())
        {
            var baseType=theme.GetTypeVariationBase(type).ToString();
            if(baseType.Length>0)variations.Add(new(type,baseType));
            items.AddRange(theme.GetColorList(type).Select(n=>new ThemeItem(type,n,"color",Color:Rgba(theme.GetColor(n,type)))));
            items.AddRange(theme.GetConstantList(type).Select(n=>new ThemeItem(type,n,"constant",theme.GetConstant(n,type))));
            items.AddRange(theme.GetFontSizeList(type).Select(n=>new ThemeItem(type,n,"size",theme.GetFontSize(n,type))));
            items.AddRange(theme.GetFontList(type).Select(n=>{var f=theme.GetFont(n,type);return new ThemeItem(type,n,"font",Asset:SaveFontAsset(f,here,out _),Path:f.ResourcePath);}));
            items.AddRange(theme.GetStyleboxList(type).Select(n=>new ThemeItem(type,n,"style",Style:ReadStyle(theme.GetStylebox(n,type),here))));
            items.AddRange(theme.GetIconList(type).Select(n=>new ThemeItem(type,n,"icon",Asset:Asset(theme.GetIcon(n,type),here))));
        }
        var basis=theme.DefaultFont;
        return new(basis is null?null:SaveFontAsset(basis,here,out _),basis?.ResourcePath,theme.DefaultFontSize,items.ToArray(),
            variations.Count==0?null:variations.ToArray());
    }
    private ThemeItem[] ReadOverrides(Control c,string here)
    {
        var items=new List<ThemeItem>();
        foreach(var metadata in c.GetPropertyList())
        {
            var key=metadata["name"].AsString();
            if(!IsThemeOverride(key))continue;
            string n=key.Split('/',2)[1];
            if(c.HasThemeColorOverride(n)&&key.StartsWith("theme_override_colors/"))items.Add(new("",n,"color",Color:Rgba(c.GetThemeColor(n))));
            if(c.HasThemeConstantOverride(n)&&key.StartsWith("theme_override_constants/"))items.Add(new("",n,"constant",c.GetThemeConstant(n)));
            if(c.HasThemeFontSizeOverride(n)&&key.StartsWith("theme_override_font_sizes/"))items.Add(new("",n,"size",c.GetThemeFontSize(n)));
            if(c.HasThemeFontOverride(n)&&key.StartsWith("theme_override_fonts/"))
            {var f=c.GetThemeFont(n);items.Add(new("",n,"font",Asset:SaveFontAsset(f,here,out _),Path:f.ResourcePath));}
            if(c.HasThemeIconOverride(n)&&key.StartsWith("theme_override_icons/"))
                items.Add(new("",n,"icon",Asset:Asset(c.GetThemeIcon(n),here)));
            if(c.HasThemeStyleboxOverride(n)&&key.StartsWith("theme_override_styles/"))items.Add(new("",n,"style",Style:ReadStyle(c.GetThemeStylebox(n),here)));
        }
        return items.ToArray();
    }
    private StyleRecord ReadStyle(StyleBox s,string here)
    {
        float[] margins=[s.ContentMarginLeft,s.ContentMarginTop,s.ContentMarginRight,s.ContentMarginBottom];
        return s switch
        {
            StyleBoxFlat f=>new("flat",margins,Rgba(f.BgColor),Rgba(f.BorderColor),
                [f.BorderWidthLeft,f.BorderWidthTop,f.BorderWidthRight,f.BorderWidthBottom],
                [f.CornerRadiusTopLeft,f.CornerRadiusTopRight,f.CornerRadiusBottomRight,f.CornerRadiusBottomLeft],
                [f.ExpandMarginLeft,f.ExpandMarginTop,f.ExpandMarginRight,f.ExpandMarginBottom],f.DrawCenter,
                ShadowSize:f.ShadowSize,ShadowColor:Rgba(f.ShadowColor),ShadowOffset:[f.ShadowOffset.X,f.ShadowOffset.Y],
                AntiAliasing:f.AntiAliasing,AntiAliasingSize:f.AntiAliasingSize,CornerDetail:f.CornerDetail),
            StyleBoxTexture t=>new("texture",margins,Rgba(t.ModulateColor),Expand:[t.ExpandMarginLeft,t.ExpandMarginTop,t.ExpandMarginRight,t.ExpandMarginBottom],
                Center:t.DrawCenter,Texture:Asset(t.Texture,here),Region:[t.RegionRect.Position.X,t.RegionRect.Position.Y,t.RegionRect.Size.X,t.RegionRect.Size.Y],
                TextureMargins:[t.TextureMarginLeft,t.TextureMarginTop,t.TextureMarginRight,t.TextureMarginBottom],H:(int)t.AxisStretchHorizontal,V:(int)t.AxisStretchVertical),
            StyleBoxEmpty=>new("empty",margins),
            _=>throw new InvalidDataException($"{here}: unsupported stylebox {s.GetClass()}")
        };
    }
    private static float[] Rgba(Color c)=>[c.R,c.G,c.B,c.A];
    private ProjectFontRecord? ReadProjectFont()
    {
        const string here="project.godot:gui/theme/custom_font";
        string path=ProjectSettings.GetSetting("gui/theme/custom_font").AsString();
        if(path.Length==0)return null;
        if(!path.StartsWith("res://",StringComparison.Ordinal))
            throw new InvalidDataException($"{here}: expected a project resource");
        var font=ResourceLoader.Load<Font>(path)??throw new InvalidDataException($"{here}: cannot load {path}");
        string key=SaveFontAsset(font,here,out string basePath);
        // Preserve the official logical metrics even when the raster backend scales to a different pixel density.
        return new(path,basePath,key,font is FontVariation,
            Enumerable.Range(6,123).Select(font.GetAscent).ToArray(),
            Enumerable.Range(6,123).Select(font.GetDescent).ToArray());
    }
    private static Font PlainFont(Font font,string here)
    {
        if(font is not FontVariation v)return font;
        if(v.BaseFont is not FontFile||v.Fallbacks.Count!=0||v.VariationOpentype.Count!=0||
            v.VariationFaceIndex!=0||v.VariationEmbolden!=0||v.VariationTransform!=Transform2D.Identity||
            v.OpentypeFeatures.Count!=0||v.SpacingGlyph!=0||v.SpacingSpace!=0||v.SpacingTop!=0||
            v.SpacingBottom!=0||v.BaselineOffset!=0||v.PaletteIndex!=0||v.PaletteCustomColors.Length!=0)
            throw new InvalidDataException($"{here}: only an unmodified FontVariation over a FontFile is supported");
        return v.BaseFont;
    }
    private string SaveFontAsset(Font source,string here,out string path)
    {
        Font font=PlainFont(source,here);
        path=font.ResourcePath;
        string ext=Path.GetExtension(path).ToLowerInvariant();
        byte[] bytes=path.StartsWith("res://",StringComparison.Ordinal)&&ext is ".ttf" or ".otf"
            ?Godot.FileAccess.GetFileAsBytes(path):font is FontFile raw?raw.Data:[];
        if(bytes.Length==0)throw new InvalidDataException($"{here}: expected a TTF or OTF font");
        string sha=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        string dir=Path.Combine(_out,"fonts"); Directory.CreateDirectory(dir);
        bool builtIn=path.Length==0;
        if(builtIn)
        {
            // The pinned official Godot build embeds Open Sans Semibold as WOFF2.
            if(sha!="55809808749613ed9ef9ad4f61424a14d2aa265d74369ad43403b9761aa6bac4")
                throw new InvalidDataException($"{here}: unknown built-in font; use an explicit external TTF or OTF");
            string license=Path.Combine(dir,"OpenSans-OFL.txt");
            if(!File.Exists(license))
            {
                using var notice=typeof(Export).Assembly.GetManifestResourceStream("NetDot2D.OpenSansOFL")
                    ??throw new InvalidDataException("missing Open Sans font license");
                using var file=File.Create(license);
                notice.CopyTo(file);
            }
        }
        else if(!path.StartsWith("res://",StringComparison.Ordinal)||ext is not (".ttf" or ".otf"))
            throw new InvalidDataException($"{here}: use an explicit external TTF or OTF");
        string key=sha+(builtIn?".woff2":ext);
        string output=Path.Combine(dir,key);
        if(!File.Exists(output))File.WriteAllBytes(output,bytes);
        return key;
    }
    private LabelRecord Caption(Control c,string here,string text,int alignment)
    {
        Font font=c.GetThemeFont("font");
        int px=c.GetThemeFontSize("font_size");
        if(px is <6 or >128||alignment is <0 or >2)
            throw new InvalidDataException($"{here}: caption needs a TTF font at 6–128 px");
        string key=SaveFontAsset(font,here,out _);
        return new(text,key,px,0,0,alignment,1,Rgba(c.GetThemeColor("font_color")),font.ResourcePath,
            font.GetInstanceId()==ThemeDB.GetDefaultTheme().DefaultFont.GetInstanceId());
    }
    private UiRecord ReadUi(Control c,string here)
    {
        Vector2 minimum=c is BoxContainer or PanelContainer or MarginContainer or CenterContainer or GridContainer or ScrollContainer or TextureRect or TabContainer or HFlowContainer or ProgressBar {ShowPercentage:false}
            ?c.CustomMinimumSize:c.GetCombinedMinimumSize();
        CommonUiRecord? common=null;
        switch(c)
        {
            case ColorRect color:
                common=new(Color:Rgba(color.Color));break;
            case ScrollContainer scroll:
                var defaultScroll=ThemeDB.GetDefaultTheme();
                common=new(Scroll:new(scroll.ScrollHorizontal,scroll.ScrollVertical,(int)scroll.HorizontalScrollMode,(int)scroll.VerticalScrollMode,
                    scroll.FollowFocus,scroll.ScrollHorizontalByDefault,
                    DefaultScrollThickness(defaultScroll,false),DefaultScrollThickness(defaultScroll,true),
                    defaultScroll.GetConstant("scrollbar_h_separation","ScrollContainer"),
                    defaultScroll.GetConstant("scrollbar_v_separation","ScrollContainer"),
                    scroll.ScrollHorizontalCustomStep,scroll.ScrollVerticalCustomStep));break;
            case PanelContainer:
                var style=ThemeDB.GetDefaultTheme().GetStylebox("panel","PanelContainer");
                common=new(Panel:new(Rgba(style is StyleBoxFlat panelStyle?panelStyle.BgColor:Colors.Transparent),
                    new[]{Side.Left,Side.Top,Side.Right,Side.Bottom}.Select(style.GetMargin).ToArray()));break;
            case Panel:
                common=new(Color:Rgba(ThemeDB.GetDefaultTheme().GetStylebox("panel","Panel") is StyleBoxFlat flat?flat.BgColor:Colors.Transparent));break;
            case TextureButton picture:
                common=new(Button:new("",0,false,picture.Disabled,picture.ToggleMode,picture.ButtonPressed,(int)picture.ActionMode),
                    TextureButton:new(Asset(picture.TextureNormal,here),Asset(picture.TexturePressed,here),Asset(picture.TextureHover,here),
                        Asset(picture.TextureDisabled,here),Asset(picture.TextureFocused,here),(int)picture.StretchMode,picture.IgnoreTextureSize,picture.FlipH,picture.FlipV));break;
            case RichTextLabel rich:
                var font=rich.GetThemeFont("normal_font");
                common=new(RichText:new(rich.Text,rich.BbcodeEnabled,rich.FitContent,rich.ScrollActive,rich.ScrollFollowing,(int)rich.AutowrapMode,
                    rich.SelectionEnabled,rich.VisibleCharacters,(int)rich.VisibleCharactersBehavior,(int)rich.HorizontalAlignment,
                    ReadTextFit(rich.ResizeFontToFit,rich.MinimumFontSize,rich.MaximumFontSize)),
                    Caption:new("",SaveFontAsset(font,here,out _),rich.GetThemeFontSize("normal_font_size"),0,0,0,0,Rgba(rich.GetThemeColor("default_color")),font.ResourcePath));break;
            case TextureRect image:
                if((int)image.ExpandMode is <0 or >1||(int)image.StretchMode is <0 or 1 or >6)
                    throw new InvalidDataException($"{here}: unsupported TextureRect expand/stretch mode");
                common=new(Image:new(image.Texture is ViewportTexture?null:Asset(image.Texture,here),(int)image.ExpandMode,(int)image.StretchMode,image.FlipH,image.FlipV));break;
            case MarginContainer:
                var defaults=ThemeDB.GetDefaultTheme();
                common=new(Container:new(Margins:new[]{"margin_left","margin_top","margin_right","margin_bottom"}
                    .Select(p=>defaults.GetConstant(p,"MarginContainer")).ToArray()));break;
            case CenterContainer center:
                common=new(Container:new(TopLeft:center.UseTopLeft));break;
            case GridContainer grid:
                var gridDefaults=ThemeDB.GetDefaultTheme();
                common=new(Container:new(Columns:grid.Columns,HSeparation:gridDefaults.GetConstant("h_separation","GridContainer"),
                    VSeparation:gridDefaults.GetConstant("v_separation","GridContainer")));break;
            case LineEdit line:
                common=new(LineEdit:new(line.Text,line.PlaceholderText,line.Editable,line.SelectAllOnFocus,line.MaxLength,line.ContextMenuEnabled,
                    line.ClearButtonEnabled,(int)line.Alignment,line.KeepEditingOnTextSubmit),
                    Caption:Caption(line,here,"",(int)line.Alignment));break;
            case Tree tree:
                common=new(Tree:new(tree.Columns,tree.HideRoot,tree.ColumnTitlesVisible,(int)tree.SelectMode),
                    Caption:Caption(tree,here,"",0));break;
            case TabContainer tabs:
                common=new(Tab:new(tabs.CurrentTab,tabs.TabsVisible,tabs.UseHiddenTabsForMinSize,
                    Enumerable.Range(0,tabs.GetTabCount()).Select(tabs.GetTabTitle).ToArray(),
                    Enumerable.Range(0,tabs.GetTabCount()).Select(tabs.IsTabDisabled).ToArray(),
                    Enumerable.Range(0,tabs.GetTabCount()).Select(tabs.IsTabHidden).ToArray(),(int)tabs.TabsPosition));break;
            case HFlowContainer flow:
                common=new(FlowAlignment:(int)flow.Alignment);break;
            case SpinBox spin:
                common=new(Range:ReadRange(spin),Spin:new(spin.Format,spin.PluralFormat,spin.Editable,spin.SelectAllOnFocus,spin.UpdateOnTextChanged,
                    spin.CustomArrowStep,(int)spin.Alignment,(int)spin.FormatAutoTranslateMode));break;
            case OptionButton options:
                common=new(Button:new(options.Text,(int)options.Alignment,options.Flat,options.Disabled,options.ToggleMode,options.ButtonPressed,(int)options.ActionMode),
                    Option:new(options.Selected,options.AllowReselect,options.FitToLongestItem,
                        Enumerable.Range(0,options.ItemCount).Select(i=>new OptionItem(options.GetItemText(i),options.GetItemId(i),
                            options.IsItemDisabled(i),options.IsItemSeparator(i),Asset(options.GetItemIcon(i),here))).ToArray()));break;
            case Button button:
                // Keep the previous text-free, dependency-free path for empty ordinary buttons.
                common=new(Button:new(button.Text,(int)button.Alignment,button.Flat,button.Disabled,button.ToggleMode,button.ButtonPressed,(int)button.ActionMode),
                    Caption:button.Text.Length==0&&!button.HasThemeFontOverride("font")?null:Caption(button,here,button.Text,(int)button.Alignment));break;
            case Slider slider:
                var icon=slider.GetThemeIcon("grabber");
                common=new(Range:ReadRange(slider) with {Editable=slider.Editable,Scrollable=slider.Scrollable,Ticks=slider.TickCount,TicksOnBorders=slider.TicksOnBorders,TicksPosition=(int)slider.TicksPosition,
                    CenterGrabber=slider.GetThemeConstant("center_grabber")!=0,Grabber=slider is VSlider?icon.GetHeight():icon.GetWidth()});
                break;
            case ProgressBar bar:
                common=new(Range:ReadRange(bar) with {Percentage=bar.ShowPercentage,Fill=(int)bar.FillMode,Indeterminate=bar.Indeterminate},
                    Caption:bar.ShowPercentage&&!bar.Indeterminate?Caption(bar,here,"",1):null);break;
        }
        var overrides=ReadOverrides(c,here);
        if(c.Theme is not null||overrides.Length>0)common=(common??new()) with {Theme=c.Theme is {} ownTheme?ReadTheme(ownTheme,here):null,Overrides=overrides};
        return new([c.AnchorLeft,c.AnchorTop,c.AnchorRight,c.AnchorBottom],
            [c.OffsetLeft,c.OffsetTop,c.OffsetRight,c.OffsetBottom],minimum.X,minimum.Y,
            (int)c.SizeFlagsHorizontal,(int)c.SizeFlagsVertical,c.SizeFlagsStretchRatio,(int)c.FocusMode,
            c is BoxContainer b ? ThemeDB.GetDefaultTheme().GetConstant("separation",b.GetClass()) : 0,c.Visible,(int)c.MouseFilter,common,c.ClipContents,c.MouseForcePassScrollEvents,(int)c.GrowHorizontal,(int)c.GrowVertical,c is BoxContainer box?(int)box.Alignment:0,
            c.Rotation,c.Scale.X,c.Scale.Y,c.PivotOffset.X,c.PivotOffset.Y,c.ThemeTypeVariation.ToString(),c.TooltipText,(int)c.MouseDefaultCursorShape,(int)c.ClipChildren,BoxReverseSort:c is BoxContainer {ReverseSort:true},
            FocusNeighbors:Enum.GetValues<Side>().Select(side=>c.GetFocusNeighbor(side).ToString()).ToArray() is {} paths &&
                paths.Any(path=>path.Length!=0)?paths:null);
    }
    private static float DefaultScrollThickness(Theme theme,bool vertical)
    {
        string type=vertical?"VScrollBar":"HScrollBar";
        var size=theme.GetStylebox("scroll",type).GetMinimumSize();
        int a=theme.GetConstant(vertical?"padding_left":"padding_top",type);
        int b=theme.GetConstant(vertical?"padding_right":"padding_bottom",type);
        var icon=theme.GetIcon("increment",type);
        return MathF.Max(vertical?size.X:size.Y,vertical?icon.GetWidth():icon.GetHeight())+Math.Max(0,a)+Math.Max(0,b);
    }
    private static RangeUiRecord ReadRange(Godot.Range r)=>new(r.MinValue,r.MaxValue,r.Step,r.Page,r.Value,r.Rounded,r.AllowGreater,r.AllowLesser);
}
