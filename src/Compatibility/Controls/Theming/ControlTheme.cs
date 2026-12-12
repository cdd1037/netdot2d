namespace Godot;

public partial class Control
{
    public const int NotificationThemeChanged=45;
    private Theme? _theme;
    internal Control? ThemeParent {get;set;}
    private string? _themeVariation;
    private Dictionary<string,StyleBox>? _localStyle;
    private Dictionary<string,Color>? _localColor;
    private Dictionary<string,int>? _localConstant,_localSize;
    private Dictionary<string,Font>? _localFont;
    private Dictionary<string,Texture2D>? _localIcon;
    public Theme? Theme {get=>_theme;set{if(_theme!=value){_theme=value;NotifyThemeChanged(true);}}}
    public StringName ThemeTypeVariation
    {get=>new(_themeVariation??"");set{if(_themeVariation!=value.Value){_themeVariation=value.Value;NotifyThemeChanged(false);}}}
    public bool UsesThemedText=>_localFont is not null||_localSize is not null||_localColor is not null||
        (_themeVariation is {Length:>0}&&BuiltInTheme.Instance.VariationBase(_themeVariation) is not null)||NearestTheme() is not null;

    public void AddThemeStyleboxOverride(StringName name,StyleBox value){(_localStyle??=[])[name.Value]=value;NotifyThemeChanged(false);}
    public void AddThemeIconOverride(StringName name,Texture2D value){(_localIcon??=[])[name.Value]=value;NotifyThemeChanged(false);}
    public void RemoveThemeIconOverride(StringName name){if(_localIcon?.Remove(name.Value)==true)NotifyThemeChanged(false);}
    public void AddThemeColorOverride(StringName name,Color value){(_localColor??=[])[name.Value]=value;NotifyThemeChanged(false);}
    public void AddThemeConstantOverride(StringName name,int value){(_localConstant??=[])[name.Value]=value;NotifyThemeChanged(false);}
    public void AddThemeFontOverride(StringName name,Font value){(_localFont??=[])[name.Value]=value;NotifyThemeChanged(false);}
    public bool HasLocalFontSize(string name)=>_localSize?.ContainsKey(name)==true;
    public void AddThemeFontSizeOverride(StringName name,int value){(_localSize??=[])[name.Value]=value;NotifyThemeChanged(false);}
    public void RemoveThemeStyleboxOverride(StringName name){if(_localStyle?.Remove(name.Value)==true)NotifyThemeChanged(false);}
    public void RemoveThemeColorOverride(StringName name){if(_localColor?.Remove(name.Value)==true)NotifyThemeChanged(false);}
    public void RemoveThemeConstantOverride(StringName name){if(_localConstant?.Remove(name.Value)==true)NotifyThemeChanged(false);}
    public void RemoveThemeFontOverride(StringName name){if(_localFont?.Remove(name.Value)==true)NotifyThemeChanged(false);}
    public void RemoveThemeFontSizeOverride(StringName name){if(_localSize?.Remove(name.Value)==true)NotifyThemeChanged(false);}

    public bool HasThemeStyleboxOverride(StringName name)=>_localStyle?.ContainsKey(name.Value)==true;
    public bool HasThemeIconOverride(StringName name)=>_localIcon?.ContainsKey(name.Value)==true;
    public bool HasThemeColorOverride(StringName name)=>_localColor?.ContainsKey(name.Value)==true;
    public bool HasThemeConstantOverride(StringName name)=>_localConstant?.ContainsKey(name.Value)==true;
    public bool HasThemeFontOverride(StringName name)=>_localFont?.ContainsKey(name.Value)==true;
    public bool HasThemeFontSizeOverride(StringName name)=>HasLocalFontSize(name.Value);

    public bool HasThemeStylebox(StringName name,StringName type=default)=>FindStyleBox(name.Value,type) is not null;
    public bool HasThemeColor(StringName name,StringName type=default)=>FindThemeColor(name.Value,type).HasValue;
    public bool HasThemeConstant(StringName name,StringName type=default)=>FindThemeConstant(name.Value,type).HasValue;
    public bool HasThemeFont(StringName name,StringName type=default)=>
        (HasLocalThemeScope(type)&&HasThemeFontOverride(name))||
        ThemeCandidates(type).Any(pair=>pair.Theme.FindFont(name.Value,pair.Type) is not null);
    public bool HasThemeFontSize(StringName name,StringName type=default)=>
        (HasLocalThemeScope(type)&&HasThemeFontSizeOverride(name))||
        ThemeCandidates(type).Any(pair=>pair.Theme.FindSize(name.Value,pair.Type).HasValue);

    private void NotifyThemeChanged(bool inherited)
    {
        Godot.Theme.Invalidate();
        if(Tree is null)return;
        _Notification(NotificationThemeChanged);
        if(inherited)
            foreach(var child in Children)
                if(child is Control c)c.NotifyThemeChanged(true);
    }

    private IEnumerable<Theme> ThemesInScope()=>Godot.Theme.Scope(this);
    internal Theme? NearestTheme()=>ThemesInScope().FirstOrDefault();

    // Godot theme names are native classes, not the name of an attached C# script.
    private static readonly Dictionary<Type,string[]> NativeTypes=[];
    private string[] NativeThemeTypes()
    {
        var actual=GetType();
        if(NativeTypes.TryGetValue(actual,out var names))return names;
        var types=new List<string>();
        for(Type? type=actual;type is not null&&typeof(Control).IsAssignableFrom(type);type=type.BaseType)
            if(type.Assembly==typeof(Control).Assembly)types.Add(type.Name);
        return NativeTypes[actual]=types.ToArray();
    }
    private bool HasLocalThemeScope(StringName requested)=>
        string.IsNullOrEmpty(requested.Value)||requested.Value==_themeVariation||requested.Value==NativeThemeTypes()[0];
    private IEnumerable<(Theme Theme,string Type)> ThemeCandidates(StringName requested=default)
    {
        var types=NativeThemeTypes();
        var own=HasLocalThemeScope(requested);
        var themes=ThemesInScope().Append(BuiltInTheme.Instance);
        Theme? variationOwner=null;
        if(own&&!string.IsNullOrEmpty(_themeVariation))
            variationOwner=themes.FirstOrDefault(theme=>theme.VariationBase(_themeVariation) is not null);
        foreach(var theme in themes)
        {
            if(variationOwner is not null)
                for(string? type=_themeVariation;type is not null&&type!=types[0];type=variationOwner.VariationBase(type))
                    yield return(theme,type);
            int start=own?0:Array.IndexOf(types,requested.Value);
            if(start<0)yield return(theme,requested.Value);
            else for(int i=start;i<types.Length;i++)yield return(theme,types[i]);
        }
    }
    public StyleBox? FindStyleBox(string name,StringName type=default)
    {
        if(HasLocalThemeScope(type)&&_localStyle?.TryGetValue(name,out var local)==true)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindStyle(name,key) is {} value)return value;
        return null;
    }
    public StyleBox GetThemeStylebox(StringName name,StringName type=default)=>FindStyleBox(name.Value,type)??new StyleBoxEmpty();
    public Texture2D? FindThemeIcon(string name,StringName type=default)
    {
        if(HasLocalThemeScope(type)&&_localIcon?.TryGetValue(name,out var local)==true)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindIcon(name,key) is {} value)return value;
        return null;
    }
    public bool HasThemeIcon(StringName name,StringName type=default)=>FindThemeIcon(name.Value,type) is not null;
    public Texture2D? GetThemeIcon(StringName name,StringName type=default)=>FindThemeIcon(name.Value,type);
    public Color? FindThemeColor(string name,StringName type=default)
    {
        if(HasLocalThemeScope(type)&&_localColor?.TryGetValue(name,out var local)==true)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindColor(name,key) is {} value)return value;
        return null;
    }
    public Color GetThemeColor(StringName name,StringName type=default)=>FindThemeColor(name.Value,type)??Colors.White;
    public int? FindThemeConstant(string name,StringName type=default)
    {
        if(HasLocalThemeScope(type)&&_localConstant?.TryGetValue(name,out var local)==true)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindConstant(name,key) is {} value)return value;
        return null;
    }
    public int GetThemeConstant(StringName name,StringName type=default)=>FindThemeConstant(name.Value,type)??0;
    public int GetThemeFontSize(StringName name,StringName type=default)=>FindThemeFontSize(name,type)??16;
    internal int? FindThemeFontSize(StringName name,StringName type=default)
    {
        if(HasLocalThemeScope(type)&&_localSize?.TryGetValue(name.Value,out var local)==true&&local>0)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindSize(name.Value,key) is >0 and var value)return value;
        return FindThemeDefaultFontSize();
    }
    public int GetThemeDefaultFontSize()=>FindThemeDefaultFontSize()??16;
    private int? FindThemeDefaultFontSize()
    {
        foreach(var theme in ThemesInScope())if(theme.DefaultFontSize>0)return theme.DefaultFontSize;
        return null;
    }
    public Font? FindThemeFont(string name="font",StringName type=default)
    {
        if(HasLocalThemeScope(type)&&_localFont?.TryGetValue(name,out var local)==true)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindFont(name,key) is {} value)return value;
        foreach(var theme in ThemesInScope())if(theme.DefaultFont is {} fallback)return fallback;
        return CaptionFont??Tree?.ProjectFont??SceneTree.Active?.ProjectFont;
    }
    public Font GetThemeDefaultFont()
    {
        foreach(var theme in ThemesInScope())if(theme.DefaultFont is {} fallback)return fallback;
        return Tree?.ProjectFont??SceneTree.Active?.ProjectFont??CaptionFont??
            throw new InvalidOperationException("No default theme font is bound");
    }
    public Font GetThemeFont(StringName name,StringName type=default)=>FindThemeFont(name.Value,type)
        ??throw new InvalidOperationException("No theme font is bound");
}
