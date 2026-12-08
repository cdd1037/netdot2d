namespace Godot;

public partial class Window
{
    private Theme? _theme;
    private StringName _themeVariation;
    public Theme? Theme {get=>_theme;set{if(_theme!=value){_theme=value;Godot.Theme.Invalidate();}}}
    public StringName ThemeTypeVariation
    {get=>_themeVariation;set{if(_themeVariation!=value){_themeVariation=value;Godot.Theme.Invalidate();}}}

    private IEnumerable<(Theme Theme,string Type)> WindowThemeItems(StringName type)
    {
        var scope=Godot.Theme.Scope(this).ToArray();
        bool own=string.IsNullOrEmpty(type.Value)||type.Value=="Window"||type.Value==_themeVariation.Value;
        var variationOwner=own?scope.FirstOrDefault(t=>t.VariationBase(_themeVariation.Value) is not null):null;
        foreach(var theme in scope)
        {
            if(variationOwner is not null)
                for(string? key=_themeVariation.Value;key is not null&&key!="Window";key=variationOwner.VariationBase(key))
                    yield return(theme,key);
            yield return(theme,own?"Window":type.Value);
        }
    }
    private T? FindWindowResource<T>(string name,StringName type,Func<Theme,string,string,T?> find) where T:class
    {
        foreach(var (theme,key) in WindowThemeItems(type))if(find(theme,name,key) is {} value)return value;
        return null;
    }
    private T? FindWindowValue<T>(string name,StringName type,Func<Theme,string,string,T?> find) where T:struct
    {
        foreach(var (theme,key) in WindowThemeItems(type))if(find(theme,name,key) is {} value)return value;
        return null;
    }
    private int? FindWindowConstant(string name,StringName type=default)=>FindWindowValue<int>(name,type,static(t,n,k)=>t.FindConstant(n,k));
    public int GetThemeConstant(StringName name,StringName type=default)=>FindWindowConstant(name.Value,type)??0;
    public Color GetThemeColor(StringName name,StringName type=default)=>
        FindWindowValue<Color>(name.Value,type,static(t,n,k)=>t.FindColor(n,k))??Colors.White;
    public Texture2D? GetThemeIcon(StringName name,StringName type=default)=>
        FindWindowResource<Texture2D>(name.Value,type,static(t,n,k)=>t.FindIcon(n,k));
    private StyleBox? FindWindowStyle(string name,StringName type=default)=>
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
