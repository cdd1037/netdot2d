namespace Godot;

/// <summary>Lightweight typed UI resource. Ancestor controls resolve resources from nearest to farthest.</summary>
public sealed class Theme:GodotObject
{
    private readonly Dictionary<(string Type,string Name),StyleBox> _styles=[];
    private readonly Dictionary<(string Type,string Name),Color> _colors=[];
    private readonly Dictionary<(string Type,string Name),int> _constants=[],_sizes=[];
    private readonly Dictionary<(string Type,string Name),Font> _fonts=[];
    private readonly Dictionary<(string Type,string Name),Texture2D> _icons=[];
    private Dictionary<string,string>? _variations;
    private Font? _defaultFont;
    private int _defaultSize;
    internal static long VisualRevision {get;private set;}
    internal static void Invalidate(){VisualRevision++;Control.InvalidateSharedLayout();}
    internal static IEnumerable<Theme> Scope(Node start)
    {
        for(Node? node=start;node is Control or Window;)
        {
            if(node is Control control)
            {
                if(control.Theme is {} local)yield return local;
                node=control.ThemeParent??control.Parent;
            }
            else
            {
                if(((Window)node).Theme is {} local)yield return local;
                node=node.Parent;
            }
        }
        if((start.GetTree()??SceneTree.Active)?.ProjectTheme is {} project)yield return project;
    }
    // Theme names are native classes, not names of attached game scripts.
    private static readonly Dictionary<Type,string[]> NativeClasses=[];
    internal static string[] NativeTypes(Node node)
    {
        var actual=node.GetType();
        if(NativeClasses.TryGetValue(actual,out var cached))return cached;
        var boundary=node is Window?typeof(Window):typeof(Control);
        var types=new List<string>();
        for(Type? type=actual;type is not null&&boundary.IsAssignableFrom(type);type=type.BaseType)
            if(type.Assembly==typeof(Control).Assembly)types.Add(type.Name);
        return NativeClasses[actual]=types.ToArray();
    }
    internal static IEnumerable<(Theme Theme,string Type)> Candidates(Node node,string? variation,StringName requested=default)
    {
        var types=NativeTypes(node);
        bool own=string.IsNullOrEmpty(requested.Value)||requested.Value==variation||requested.Value==types[0];
        var themes=Scope(node).Append(BuiltInTheme.Instance);
        var variationOwner=own&&!string.IsNullOrEmpty(variation)?
            themes.FirstOrDefault(theme=>theme.VariationBase(variation) is not null):null;
        foreach(var theme in themes)
        {
            if(variationOwner is not null)
                for(string? type=variation;type is not null&&type!=types[0];type=variationOwner.VariationBase(type))
                    yield return(theme,type);
            int start=own?0:Array.IndexOf(types,requested.Value);
            if(start<0)yield return(theme,requested.Value);
            else for(int i=start;i<types.Length;i++)yield return(theme,types[i]);
        }
    }
    // All theme item kinds and both themed node types use the same
    // ordered lookup. A null value is missing; zero/transparent are values.
    internal static T Lookup<T>(Node node,string? variation,StringName requested,string name,
        Func<Theme,string,string,T> find)
    {
        foreach(var (theme,type) in Candidates(node,variation,requested))
            if(find(theme,name,type) is {} value)return value;
        return default!;
    }

    internal static Font? ScopedDefaultFont(Node node)
    {
        foreach(var theme in Scope(node))if(theme.DefaultFont is {} value)return value;
        return null;
    }

    internal static int? ScopedDefaultFontSize(Node node)
    {
        foreach(var theme in Scope(node))if(theme.DefaultFontSize>0)return theme.DefaultFontSize;
        return null;
    }

    public Theme Duplicate(bool deep=false)
    {
        if(deep)throw new NotSupportedException("Deep Theme duplication is not supported");
        var copy=new Theme{_defaultFont=_defaultFont,_defaultSize=_defaultSize,
            _variations=_variations is null?null:new Dictionary<string,string>(_variations)};
        Copy(_styles,copy._styles);Copy(_colors,copy._colors);Copy(_constants,copy._constants);
        Copy(_sizes,copy._sizes);Copy(_fonts,copy._fonts);Copy(_icons,copy._icons);
        return copy;

        static void Copy<T>(Dictionary<(string,string),T> source,Dictionary<(string,string),T> target)
        {
            foreach(var entry in source)target.Add(entry.Key,entry.Value);
        }
    }
    public Font? DefaultFont {get=>_defaultFont;set{_defaultFont=value;Invalidate();}}
    public int DefaultFontSize {get=>_defaultSize;set{_defaultSize=value;Invalidate();}}
    public void SetStylebox(StringName name,StringName type,StyleBox value){_styles[(type.Value,name.Value)]=value;Invalidate();}
    public void SetColor(StringName name,StringName type,Color value){_colors[(type.Value,name.Value)]=value;Invalidate();}
    public void SetConstant(StringName name,StringName type,int value){_constants[(type.Value,name.Value)]=value;Invalidate();}
    public void SetIcon(StringName name,StringName type,Texture2D? value)
    {
        var key=(type.Value,name.Value);
        if(value is null)_icons.Remove(key);else _icons[key]=value;
        Invalidate();
    }
    public Texture2D? GetIcon(StringName name,StringName type)=>FindIcon(name.Value,type.Value);
    internal Texture2D? FindIcon(string name,string type)=>_icons.GetValueOrDefault((type,name));
    public void SetTypeVariation(StringName themeType,StringName baseType)
    {
        string name=themeType.Value,type=baseType.Value;
        if(string.IsNullOrEmpty(name)||string.IsNullOrEmpty(type))
            throw new ArgumentException("Theme variation and base type are required");
        for(string? current=type;current is not null;current=VariationBase(current))
            if(current==name)throw new ArgumentException("Cyclic theme variation");
        (_variations??=[])[name]=type;
        Invalidate();
    }
    public void ClearTypeVariation(StringName themeType)
    {if(_variations?.Remove(themeType.Value)==true)Invalidate();}
    public StringName GetTypeVariationBase(StringName themeType)=>new(VariationBase(themeType.Value)??"");
    internal string? VariationBase(string? type)=>string.IsNullOrEmpty(type)?null:_variations?.GetValueOrDefault(type);
    public void SetFont(StringName name,StringName type,Font value){_fonts[(type.Value,name.Value)]=value;Invalidate();}
    public void SetFontSize(StringName name,StringName type,int value){_sizes[(type.Value,name.Value)]=value;Invalidate();}
    public StyleBox GetStylebox(StringName name,StringName type)=>FindStyle(name.Value,type.Value)??new StyleBoxEmpty();
    public Color GetColor(StringName name,StringName type)=>FindColor(name.Value,type.Value)??Colors.White;
    public int GetConstant(StringName name,StringName type)=>FindConstant(name.Value,type.Value)??0;
    public Font? GetFont(StringName name,StringName type)=>FindFont(name.Value,type.Value)??DefaultFont;
    public int GetFontSize(StringName name,StringName type)=>FindSize(name.Value,type.Value)??(_defaultSize>0?_defaultSize:16);
    internal StyleBox? FindStyle(string name,string type)=>_styles.GetValueOrDefault((type,name));
    internal Font? FindFont(string name,string type)=>_fonts.GetValueOrDefault((type,name));
    internal Color? FindColor(string name,string type)=>_colors.TryGetValue((type,name),out var v)?v:null;
    internal int? FindConstant(string name,string type)=>_constants.TryGetValue((type,name),out var v)?v:null;
    internal int? FindSize(string name,string type)=>_sizes.TryGetValue((type,name),out var v)?v:null;
}
