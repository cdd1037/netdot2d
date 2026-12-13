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
    public bool HasThemeFont(StringName name,StringName type=default)=>FindNamedFont(name.Value,type) is not null;
    public bool HasThemeFontSize(StringName name,StringName type=default)=>FindNamedSize(name.Value,type).HasValue;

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

    private bool HasLocalThemeScope(StringName requested)=>
        string.IsNullOrEmpty(requested.Value)||requested.Value==_themeVariation||requested.Value==Godot.Theme.NativeTypes(this)[0];
    private T? ResolveThemeResource<T>(string name,StringName type,Dictionary<string,T>? local,
        Func<Theme,string,string,T?> find) where T:class
    {
        if(HasLocalThemeScope(type)&&local?.TryGetValue(name,out var own)==true)return own;
        return Godot.Theme.Lookup(this,_themeVariation,type,name,find);
    }

    public StyleBox? FindStyleBox(string name,StringName type=default)=>
        ResolveThemeResource<StyleBox>(name,type,_localStyle,static(t,n,k)=>t.FindStyle(n,k));
    public StyleBox GetThemeStylebox(StringName name,StringName type=default)=>FindStyleBox(name.Value,type)??new StyleBoxEmpty();
    public Texture2D? FindThemeIcon(string name,StringName type=default)=>
        ResolveThemeResource<Texture2D>(name,type,_localIcon,static(t,n,k)=>t.FindIcon(n,k));
    public bool HasThemeIcon(StringName name,StringName type=default)=>FindThemeIcon(name.Value,type) is not null;
    public Texture2D? GetThemeIcon(StringName name,StringName type=default)=>FindThemeIcon(name.Value,type);
    public Color? FindThemeColor(string name,StringName type=default)
    {
        if(HasLocalThemeScope(type)&&_localColor?.TryGetValue(name,out var local)==true)return local;
        return Godot.Theme.Lookup(this,_themeVariation,type,name,static(t,n,k)=>t.FindColor(n,k));
    }
    public Color GetThemeColor(StringName name,StringName type=default)=>FindThemeColor(name.Value,type)??Colors.White;
    public int? FindThemeConstant(string name,StringName type=default)
    {
        if(HasLocalThemeScope(type)&&_localConstant?.TryGetValue(name,out var local)==true)return local;
        return Godot.Theme.Lookup(this,_themeVariation,type,name,static(t,n,k)=>t.FindConstant(n,k));
    }
    public int GetThemeConstant(StringName name,StringName type=default)=>FindThemeConstant(name.Value,type)??0;
    private int? FindNamedSize(string name,StringName type)
    {
        if(HasLocalThemeScope(type)&&_localSize?.TryGetValue(name,out var local)==true&&local>0)return local;
        return Godot.Theme.Lookup<int?>(this,_themeVariation,type,name,static(t,n,k)=>t.FindSize(n,k) is >0 and var size?size:null);
    }
    public int GetThemeFontSize(StringName name,StringName type=default)=>FindThemeFontSize(name,type)??16;
    internal int? FindThemeFontSize(StringName name,StringName type=default)=>
        FindNamedSize(name.Value,type)??Godot.Theme.ScopedDefaultFontSize(this);
    public int GetThemeDefaultFontSize()=>Godot.Theme.ScopedDefaultFontSize(this)??16;

    private Font? FindNamedFont(string name,StringName type)=>
        ResolveThemeResource<Font>(name,type,_localFont,static(t,n,k)=>t.FindFont(n,k));
    public Font? FindThemeFont(string name="font",StringName type=default)=>
        FindNamedFont(name,type)??Godot.Theme.ScopedDefaultFont(this)??CaptionFont??(Tree??SceneTree.Active)?.ProjectFont??
        (Tree??SceneTree.Active)?.GetEngineDefaultFont?.Invoke();
    public Font GetThemeDefaultFont()=>Godot.Theme.ScopedDefaultFont(this)??(Tree??SceneTree.Active)?.ProjectFont??CaptionFont??
        (Tree??SceneTree.Active)?.GetEngineDefaultFont?.Invoke()??throw new InvalidOperationException("No default theme font is bound");
    public Font GetThemeFont(StringName name,StringName type=default)=>FindThemeFont(name.Value,type)
        ??throw new InvalidOperationException("No theme font is bound");
}
