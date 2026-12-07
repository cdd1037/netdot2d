namespace Godot;

public partial class Control
{
    private Theme? _theme;
    private string? _themeVariation;
    private Dictionary<string,StyleBox>? _localStyle;
    private Dictionary<string,Color>? _localColor;
    private Dictionary<string,int>? _localConstant,_localSize;
    private Dictionary<string,Font>? _localFont;
    public Theme? Theme {get=>_theme;set{if(_theme!=value){_theme=value;Godot.Theme.Invalidate();}}}
    public StringName ThemeTypeVariation
    {get=>new(_themeVariation??"");set{_themeVariation=value.Value;Godot.Theme.Invalidate();}}
    public bool UsesThemedText=>_localFont is not null||_localSize is not null||_localColor is not null||NearestTheme() is not null;

    public void AddThemeStyleboxOverride(StringName name,StyleBox value){(_localStyle??=[])[name.Value]=value;Godot.Theme.Invalidate();}
    public void AddThemeColorOverride(StringName name,Color value){(_localColor??=[])[name.Value]=value;Godot.Theme.Invalidate();}
    public void AddThemeConstantOverride(StringName name,int value){(_localConstant??=[])[name.Value]=value;Godot.Theme.Invalidate();}
    public void AddThemeFontOverride(StringName name,Font value){(_localFont??=[])[name.Value]=value;Godot.Theme.Invalidate();}
    public void AddThemeFontSizeOverride(StringName name,int value){(_localSize??=[])[name.Value]=value;Godot.Theme.Invalidate();}
    public void RemoveThemeStyleboxOverride(StringName name){if(_localStyle?.Remove(name.Value)==true)Godot.Theme.Invalidate();}
    public void RemoveThemeColorOverride(StringName name){if(_localColor?.Remove(name.Value)==true)Godot.Theme.Invalidate();}
    public void RemoveThemeConstantOverride(StringName name){if(_localConstant?.Remove(name.Value)==true)Godot.Theme.Invalidate();}
    public void RemoveThemeFontOverride(StringName name){if(_localFont?.Remove(name.Value)==true)Godot.Theme.Invalidate();}
    public void RemoveThemeFontSizeOverride(StringName name){if(_localSize?.Remove(name.Value)==true)Godot.Theme.Invalidate();}

    internal Theme? NearestTheme()
    {
        for(Node? p=this;p is not null;p=p.Parent)if(p is Control {Theme:{} theme})return theme;
        return null;
    }
    private IEnumerable<(Theme Theme,string Type)> ThemeCandidates(StringName requested=default)
    {
        for(Node? p=this;p is not null;p=p.Parent)
        {
            if(p is not Control {Theme:{} theme})continue;
            if(!string.IsNullOrEmpty(requested.Value)){yield return(theme,requested.Value);continue;}
            if(!string.IsNullOrEmpty(_themeVariation))yield return(theme,_themeVariation);
            for(var type=GetType();type is not null&&typeof(Control).IsAssignableFrom(type);type=type.BaseType)
                yield return(theme,type.Name);
        }
    }
    public StyleBox? FindStyleBox(string name,StringName type=default)
    {
        if(_localStyle?.TryGetValue(name,out var local)==true)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindStyle(name,key) is {} value)return value;
        return null;
    }
    public StyleBox GetThemeStylebox(StringName name,StringName type=default)=>FindStyleBox(name.Value,type)??new StyleBoxEmpty();
    public Color? FindThemeColor(string name,StringName type=default)
    {
        if(_localColor?.TryGetValue(name,out var local)==true)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindColor(name,key) is {} value)return value;
        return null;
    }
    public Color GetThemeColor(StringName name,StringName type=default)=>FindThemeColor(name.Value,type)??Colors.White;
    public int? FindThemeConstant(string name,StringName type=default)
    {
        if(_localConstant?.TryGetValue(name,out var local)==true)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindConstant(name,key) is {} value)return value;
        return null;
    }
    public int GetThemeConstant(StringName name,StringName type=default)=>FindThemeConstant(name.Value,type)??0;
    public int GetThemeFontSize(StringName name,StringName type=default)
    {
        if(_localSize?.TryGetValue(name.Value,out var local)==true&&local>0)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindSize(name.Value,key) is >0 and var value)return value;
        for(Node? p=this;p is not null;p=p.Parent)
            if(p is Control {Theme.DefaultFontSize:>0} owner)return owner.Theme!.DefaultFontSize;
        return 16;
    }
    public Font? FindThemeFont(string name="font",StringName type=default)
    {
        if(_localFont?.TryGetValue(name,out var local)==true)return local;
        foreach(var (theme,key) in ThemeCandidates(type))if(theme.FindFont(name,key) is {} value)return value;
        for(Node? p=this;p is not null;p=p.Parent)
            if(p is Control {Theme.DefaultFont:{} fallback})return fallback;
        return CaptionFont??Tree?.ProjectFont??SceneTree.Active?.ProjectFont;
    }
    public Font GetThemeDefaultFont()
    {
        for(Node? p=this;p is not null;p=p.Parent)
            if(p is Control {Theme.DefaultFont:{} fallback})return fallback;
        return Tree?.ProjectFont??SceneTree.Active?.ProjectFont??CaptionFont??
            throw new InvalidOperationException("No default theme font is bound");
    }
    public Font GetThemeFont(StringName name,StringName type=default)=>FindThemeFont(name.Value,type)
        ??throw new InvalidOperationException("No theme font is bound");
}
