using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private readonly Dictionary<string,ThemeRecord> _themes = new(StringComparer.Ordinal);
    private static readonly string[] Sides = ["left", "top", "right", "bottom"];
    private static readonly string[] Corners = ["top_left", "top_right", "bottom_right", "bottom_left"];

    private ThemeRecord ReadTheme(Section resource, TextScene document)
    {
        if (_themes.TryGetValue(resource.At, out var cached)) return cached;
        var items = new List<ThemeItem>();
        var variations = new Dictionary<string,Value>(StringComparer.Ordinal);
        string? font = null, fontPath = null;
        int size = -1;
        foreach (var (key, raw) in resource.Properties)
        {
            var value = new AuthoredValue(raw, document);
            if (IsResourceMetadata(key)) continue;
            if (key == "default_base_scale" && raw.Number() is 0 or 1) continue;
            if (key == "default_font")
            {
                if (raw.Data is not null) (font, fontPath) = ReadFont(value);
                continue;
            }
            if (key == "default_font_size") { size = raw.Int(); continue; }
            if (key.Split('/') is [var name, "base_type"] && name.Length != 0)
            {
                if (raw.Text().Length == 0) throw raw.Error("expected a nonempty theme variation base");
                variations.Add(name, raw);
                continue;
            }
            if (key.Split('/') is not [var type, var group, var item] || item.Length == 0)
                throw raw.Error($"unsupported Theme property {key}");
            if (ReadThemeItem(type, group, item, value) is { } member) items.Add(member);
        }
        foreach (var (name, raw) in variations)
        {
            var chain = new HashSet<string>(StringComparer.Ordinal) {name};
            for (var basis = raw.Text(); variations.TryGetValue(basis, out var parent); basis = parent.Text())
                if (!chain.Add(basis)) throw raw.Error($"cyclic Theme variation {name}");
        }
        return _themes[resource.At] = new(font, fontPath, size, items.ToArray(),
            variations.Count==0?null:variations.Select(v=>new ThemeVariationRecord(v.Key,v.Value.Text())).ToArray());
    }

    private ThemeItem[] ReadThemeOverrides(Dictionary<string,AuthoredValue> properties)
    {
        const string prefix = "theme_override_";
        var items = new List<ThemeItem>();
        foreach (var (key, value) in properties.Where(kv=>kv.Key.StartsWith(prefix,StringComparison.Ordinal)).ToArray())
        {
            if (key[prefix.Length..].Split('/') is not [var group, var name] || name.Length==0)
                throw value.Value.Error($"invalid theme override {key}");
            if (ReadThemeItem("", group, name, value) is { } item) items.Add(item);
            properties.Remove(key);
        }
        return items.ToArray();
    }

    private ThemeItem? ReadThemeItem(string type, string group, string name, AuthoredValue value)
    {
        var raw = value.Value;
        switch (group)
        {
            case "colors": return new(type,name,"color",Color:Color(raw));
            case "constants": return new(type,name,"constant",raw.Int());
            case "font_sizes": return new(type,name,"size",raw.Int());
            case "fonts":
                if (raw.Data is null) return null;
                var (asset,path) = ReadFont(value);
                return new(type,name,"font",Asset:asset,Path:path);
            case "icons": return raw.Data is null?null:new(type,name,"icon",Asset:Texture(External(value)));
            case "styles": return raw.Data is null?null:new(type,name,"style",Style:ReadStyle(value));
            default: throw raw.Error($"unsupported Theme item {group}/{name}");
        }
    }

    private LabelSettingsRecord ReadLabelSettings(AuthoredValue value)
    {
        var (resource,doc)=Resource(value,"LabelSettings");
        var fields=new Dictionary<string,Value>(resource.Properties,StringComparer.Ordinal);
        Value? Get(string key)=>fields.Remove(key,out var item)?item:null;
        float[] Tint(string key,float[] fallback)=>Get(key) is {} raw?Color(raw):fallback;
        var (font,path)=Get("font") is {Data:not null} source?ReadFont(new(source,doc)):(null,null);
        var shadow=Get("shadow_offset")?.AsCall("Vector2",2).Args.Select(v=>v.Float()).ToArray()??[1,1];
        var result=new LabelSettingsRecord(font,path,Get("font_size")?.Int()??16,Get("line_spacing")?.Float()??3,
            Tint("font_color",[1,1,1,1]),Get("outline_size")?.Int()??0,Tint("outline_color",[1,1,1,1]),
            Get("shadow_size")?.Int()??1,shadow[0],shadow[1],Tint("shadow_color",[0,0,0,0]));
        foreach(var (key,raw) in fields)
            if(!IsResourceMetadata(key))throw raw.Error($"unsupported LabelSettings property {key}");
        return result;
    }

    private StyleRecord ReadStyle(AuthoredValue value)
    {
        var (resource, doc, kind) = ReadResource(value);
        var fields = new Dictionary<string,Value>(resource.Properties,StringComparer.Ordinal);
        Value? Get(string key) => fields.Remove(key, out var entry)?entry:null;
        float F(string key, float fallback = 0) => Get(key)?.Float() ?? fallback;
        int I(string key, int fallback = 0) => Get(key)?.Int() ?? fallback;
        bool B(string key, bool fallback = false) => Get(key)?.Bool() ?? fallback;
        float[] Vector(string key, string ctor, float[] fallback) =>
            Get(key)?.AsCall(ctor,fallback.Length).Args.Select(v=>v.Float()).ToArray() ?? fallback;
        float[] Tint(string key, float[] fallback) => Get(key) is { } raw?Color(raw):fallback;
        float[] Floats(string prefix, float fallback=0) => Sides.Select(side=>F(prefix+side,fallback)).ToArray();
        int Axis(string key)
        {
            var raw = Get(key);
            var mode = raw?.Int() ?? 0;
            return mode is >=0 and <=2 ? mode : throw raw!.Error($"invalid {key}");
        }
        float[] margins = Floats("content_margin_", -1);
        for (int i=0;i<margins.Length;i++) if (margins[i]<-1)
            throw resource.Properties["content_margin_"+Sides[i]].Error("content margin must be at least -1");

        StyleRecord style;
        switch (kind)
        {
            case "StyleBoxEmpty":
                style = new("empty",margins);
                break;
            case "StyleBoxFlat":
                bool blend = B("border_blend");
                var skew = Vector("skew","Vector2",[0,0]);
                if (blend || skew.Any(n=>n!=0))
                    throw new InvalidDataException($"{resource.At}: StyleBoxFlat border blending and skew are unsupported");
                style = new("flat",margins,Tint("bg_color",[.6f,.6f,.6f,1]),Tint("border_color",[.8f,.8f,.8f,1]),
                    Sides.Select(side=>I("border_width_"+side)).ToArray(),Corners.Select(corner=>I("corner_radius_"+corner)).ToArray(),
                    Floats("expand_margin_"),B("draw_center",true),ShadowSize:I("shadow_size"),
                    ShadowColor:Tint("shadow_color",[0,0,0,.6f]),ShadowOffset:Vector("shadow_offset","Vector2",[0,0]),AntiAliasing:B("anti_aliasing",true),
                    AntiAliasingSize:Math.Clamp(F("anti_aliasing_size",1),.01f,10),CornerDetail:Math.Clamp(I("corner_detail",8),1,20));
                break;
            case "StyleBoxTexture":
                var texture = Get("texture");
                style = new("texture",margins,Tint("modulate_color",[1,1,1,1]),Expand:Floats("expand_margin_"),
                    Center:B("draw_center",true),Texture:texture is { Data:not null }?Texture(External(new(texture,doc))):null,
                    Region:Vector("region_rect","Rect2",[0,0,0,0]),TextureMargins:Floats("texture_margin_"),
                    H:Axis("axis_stretch_horizontal"),V:Axis("axis_stretch_vertical"));
                break;
            default: throw value.Value.Error($"unsupported StyleBox type {kind}");
        }
        if (fields.FirstOrDefault(kv=>!IsResourceMetadata(kv.Key)) is { Key:not null } unexpected)
            throw unexpected.Value.Error($"unsupported {kind} property {unexpected.Key}");
        return style;
    }

    private (string Asset, string Path) ReadFont(AuthoredValue value)
    {
        // A neutral FontVariation is flattened, matching the font profile the renderer can draw.
        var path = value.Value.Data is Call {Name:"ExtResource"}?External(value):null;
        if (path is not null && IsSourceFont(path)) return (StoreFont(path),path);
        var (resource, document, type) = ReadResource(value);
        string basis = ReadNeutralFontVariation(resource, document, type, value.Value);
        return (StoreFont(basis),path ?? basis);
    }

    private string ResolveFontPath(string path, Value at)
    {
        if (IsSourceFont(path)) return path;
        var (resource, document, type) = ReadTextResource(path, at);
        return ReadNeutralFontVariation(resource, document, type, at);
    }

    private string ReadNeutralFontVariation(Section resource, TextScene document, string type, Value at)
    {
        if (type != "FontVariation") throw at.Error($"expected a source TTF/OTF or neutral FontVariation, got {type}");
        foreach (var (key, raw) in resource.Properties)
        {
            if (key=="base_font" || IsResourceMetadata(key)) continue;
            throw raw.Error($"unsupported FontVariation property {key}; only unmodified FontVariation is supported");
        }
        if (!resource.Properties.TryGetValue("base_font",out var source))
            throw new InvalidDataException($"{resource.At}: FontVariation has no base_font");
        string basis = External(new(source,document));
        if (!IsSourceFont(basis)) throw source.Error("FontVariation base_font must be an external TTF or OTF");
        return basis;
    }

    private static bool IsSourceFont(string path) => Path.GetExtension(path).ToLowerInvariant() is ".ttf" or ".otf";
    private static bool IsResourceMetadata(string key) => key is "resource_name" or "resource_local_to_scene" ||
        key.StartsWith("metadata/",StringComparison.Ordinal);

    private string? _defaultFontAsset;
    private string DefaultFont()
    {
        if (_defaultFontAsset is not null) return _defaultFontAsset;
        byte[] Read(string name)
        {
            using var data = typeof(SourceExporter).Assembly.GetManifestResourceStream("NetDot2D.Authoring.Fonts."+name)
                ?? throw new InvalidDataException($"missing bundled font resource {name}");
            using var bytes = new MemoryStream();
            data.CopyTo(bytes);
            return bytes.ToArray();
        }
        var asset = Store("fonts",".woff2",Read("OpenSans_SemiBold.woff2"));
        return _defaultFontAsset = asset;
    }
}
