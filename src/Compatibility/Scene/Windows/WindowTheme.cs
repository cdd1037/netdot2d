namespace Godot;

public partial class Window
{
    private Theme? _theme;
    private StringName _themeVariation;
    public Theme? Theme {get=>_theme;set{if(_theme!=value){_theme=value;Godot.Theme.Invalidate();}}}
    public StringName ThemeTypeVariation
    {get=>_themeVariation;set{if(_themeVariation!=value){_themeVariation=value;Godot.Theme.Invalidate();}}}

    private T? FindWindowResource<T>(string name,StringName type,Func<Theme,string,string,T?> find) where T:class
    {
        foreach(var (theme,key) in Godot.Theme.Candidates(this,_themeVariation.Value,type))if(find(theme,name,key) is {} value)return value;
        return null;
    }
    private T? FindWindowValue<T>(string name,StringName type,Func<Theme,string,string,T?> find) where T:struct
    {
        foreach(var (theme,key) in Godot.Theme.Candidates(this,_themeVariation.Value,type))if(find(theme,name,key) is {} value)return value;
        return null;
    }
    internal int? FindWindowConstant(string name,StringName type=default)=>FindWindowValue<int>(name,type,static(t,n,k)=>t.FindConstant(n,k));
    public int GetThemeConstant(StringName name,StringName type=default)=>FindWindowConstant(name.Value,type)??0;
    public Color GetThemeColor(StringName name,StringName type=default)=>
        FindWindowValue<Color>(name.Value,type,static(t,n,k)=>t.FindColor(n,k))??Colors.White;
    public Texture2D? GetThemeIcon(StringName name,StringName type=default)=>
        FindWindowResource<Texture2D>(name.Value,type,static(t,n,k)=>t.FindIcon(n,k));
    internal StyleBox? FindWindowStyle(string name,StringName type=default)=>
        FindWindowResource<StyleBox>(name,type,static(t,n,k)=>t.FindStyle(n,k));
    public StyleBox GetThemeStylebox(StringName name,StringName type=default)=>FindWindowStyle(name.Value,type)??new StyleBoxEmpty();
    private Font? FindWindowFont(string name,StringName type=default)=>
        FindWindowResource<Font>(name,type,static(t,n,k)=>t.FindFont(n,k))??
        Godot.Theme.Scope(this).Select(t=>t.DefaultFont).FirstOrDefault(f=>f is not null)??Tree?.ProjectFont??DefaultTitleFont;
    public Font GetThemeFont(StringName name,StringName type=default)=>FindWindowFont(name.Value,type)??
        throw new InvalidOperationException("No theme font is bound");
    public int GetThemeFontSize(StringName name,StringName type=default)=>
        FindWindowValue<int>(name.Value,type,static(t,n,k)=>t.FindSize(n,k) is >0 and var v?v:null)??
        (Godot.Theme.Scope(this).Select(t=>t.DefaultFontSize).FirstOrDefault(s=>s>0) switch {0=>16,var px=>px});
    internal Font? DefaultTitleFont {get;set;}
    internal StyleBox? FrameStyle {get;private set;}
}

// Embedded window chrome reads the window's theme type, not the implementation control's type.
internal sealed class WindowPanel(Window owner):Panel
{
    internal override StyleBox? PanelStyle=>owner.FindWindowStyle("panel");
}
