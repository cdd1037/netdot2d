using NetDot2D.Native;
using System.Security.Cryptography;
using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private readonly SortedDictionary<string,(string Asset,Vector2I Size)> _imageAssets = new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> _fonts = new(StringComparer.Ordinal);

    public static void ConfigureBridge(string? path)
    {
        if (path is null) return;
        var full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new UsageException($"Image codec bridge not found: {full}");
        BridgeContract.OverridePath(full);
    }

    private string Texture(string path)=>Texture(path,out _);

    private string Texture(string path,out Vector2I size)
    {
        if (_imageAssets.TryGetValue(path,out var existing))
        {
            size=existing.Size;
            return existing.Asset;
        }
        var file = FilePath(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (!PackResourcePath.IsTextureExtension(ext))
            throw new InvalidDataException($"{path}: unsupported source image");
        float scale = 1;
        bool fixAlpha = true;
        if (HasImport(file))
        {
            var settings = GodotText.Read(FilePath(path + ".import"), path + ".import");
            var importer = settings.FirstOrDefault(s => s.Kind == "remap")?.Properties.GetValueOrDefault("importer");
            if (importer is not null && importer.Text() != "texture") throw importer.Error("only ordinary texture import is supported");
            var expected = new Dictionary<string,object>(StringComparer.Ordinal)
            {
                ["compress/mode"]=0, ["compress/normal_map"]=0, ["compress/channel_pack"]=0,
                ["mipmaps/generate"]=false, ["roughness/mode"]=0, ["process/premult_alpha"]=false,
                ["process/normal_map_invert_y"]=false, ["process/size_limit"]=0,
                ["process/channel_remap/red"]=0, ["process/channel_remap/green"]=1,
                ["process/channel_remap/blue"]=2, ["process/channel_remap/alpha"]=3,
                ["editor/scale_with_editor_scale"]=false, ["editor/convert_colors_with_editor_theme"]=false,
                ["process/hdr_as_srgb"]=false, ["process/hdr_clamp_exposure"]=false
            };
            foreach (var (key,value) in settings.FirstOrDefault(s => s.Kind == "params")?.Properties ?? [])
            {
                if (key == "svg/scale") scale = value.Float();
                else if (key == "process/fix_alpha_border") fixAlpha = value.Bool();
                else if (expected.TryGetValue(key, out var standard) &&
                    (standard is bool boolean ? boolean != value.Bool() : (int)standard != value.Int()))
                    throw value.Error($"unsupported texture import setting {key}");
            }
        }
        if (scale is <= 0 or > 16) throw new InvalidDataException($"{path}: unsupported SVG scale");
        using var image = new Image();
        if (new FileInfo(file).Length > 72*1024*1024) throw new InvalidDataException($"{path}: image exceeds 72 MiB");
        var bytes = File.ReadAllBytes(file);
        Error status = ext switch
        {
            ".svg" => image.LoadSvgFromBuffer(bytes, scale),
            ".jpg" or ".jpeg" => image.LoadJpgFromBuffer(bytes),
            ".webp" => image.LoadWebpFromBuffer(bytes),
            _ => image.LoadPngFromBuffer(bytes)
        };
        if (status == Error.Unavailable)
            throw new InvalidDataException($"{path}: image codec unavailable. Use --bridge with a NetDot2D native library that supports {ext}.");
        if (status != Error.Ok) throw new InvalidDataException($"{path}: source image decode failed ({status})");
        image.Convert(Image.Format.Rgba8);
        if (fixAlpha) image.FixAlphaEdges();
        size=new(image.GetWidth(),image.GetHeight());
        var rgba=PackTexture.Encode(size.X,size.Y,image.GetData());
        var asset=Store("textures",PackTexture.Suffix,rgba);
        _imageAssets[path]=(asset,size);
        return asset;
    }

    private string VideoReference(AuthoredValue value)
    {
        if (value.Value.Data is Call {Name:"ExtResource"} && External(value) is {} path && PackResourcePath.IsVideo(path))
            return Video(path);
        var (resource,_) = Resource(value,"VideoStreamTheora");
        return Video(resource.Properties.TryGetValue("file",out var file)
            ? file.Text() : throw value.Value.Error("VideoStreamTheora is missing its file"));
    }

    private string Video(string path)
    {
        if (!PackResourcePath.IsVideo(path)) throw new InvalidDataException($"Expected a res:// OGV stream: {path}");
        if (_videos.ContainsKey(path)) return path;
        using var source=File.OpenRead(FilePath(path));
        if (source.Length<4) throw new InvalidDataException($"Empty OGV stream: {path}");
        Span<byte> magic=stackalloc byte[4];
        source.ReadExactly(magic);
        if (!magic.SequenceEqual("OggS"u8)) throw new InvalidDataException($"Invalid Ogg container: {path}");
        source.Position=0;
        string key=Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant()+".ogv";
        string target=Path.Combine(Directory.CreateDirectory(Path.Combine(output,"videos")).FullName,key);
        if (!File.Exists(target))
        {
            source.Position=0;
            using var file=File.Create(target);
            source.CopyTo(file);
        }
        _videos.Add(path,key);
        return path;
    }

    private string StoreFont(string path)
    {
        if (_fonts.TryGetValue(path, out var existing)) return existing;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".ttf" or ".otf")) throw new InvalidDataException($"{path}: font must be a source TTF or OTF");
        return _fonts[path] = Store("fonts", ext, File.ReadAllBytes(FilePath(path)));
    }

    private string Store(string group, string extension, byte[] bytes)
    {
        string name = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() + extension;
        var dir = Directory.CreateDirectory(Path.Combine(output, group)).FullName;
        File.WriteAllBytes(Path.Combine(dir,name), bytes);
        return name;
    }

    private string Shader(string path)
    {
        if (_shaders.TryGetValue(path, out var known)) return known;
        if (!PackResourcePath.IsShader(path)) throw new InvalidDataException($"{path}: expected an external .gdshader");
        var source = File.ReadAllBytes(FilePath(path));
        var name = Store("shader-source", ".gdshader", source);
        var key = Path.GetFileNameWithoutExtension(name);
        var pathFile = Path.Combine(output, "shader-source", key + ".path");
        // Resource paths stay distinct; the shared source only needs one path for diagnostics.
        if (!File.Exists(pathFile))
            File.WriteAllText(pathFile, path);
        _shaders.Add(path, key);
        return key;
    }

    private MaterialRecord Material(AuthoredValue value)
    {
        var (resource, doc) = Resource(value, "ShaderMaterial");
        if (!resource.Properties.TryGetValue("shader", out var shader))
            throw value.Value.Error("ShaderMaterial has no external shader");
        var source = External(new(shader, doc));
        var profile = Shaders.CanvasProfile.Parse(Shaders.CanvasGlsl.Normalize(File.ReadAllText(FilePath(source))), source);
        var floats = new Dictionary<string,float>(StringComparer.Ordinal);
        var vectors = new Dictionary<string,float[]>(StringComparer.Ordinal);
        var ints = new Dictionary<string,int>(StringComparer.Ordinal);
        var booleans = new Dictionary<string,bool>(StringComparer.Ordinal);
        var samplers = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (var (key, parameter) in resource.Properties)
        {
            const string prefix = "shader_parameter/";
            if (key is "shader" or "resource_name") continue;
            if (!key.StartsWith(prefix, StringComparison.Ordinal)) throw parameter.Error($"unsupported material property {key}");
            string name = key[prefix.Length..];
            switch (parameter.Data)
            {
                case double:
                    int index = profile.VectorNames.IndexOf(name);
                    if (index >= 0 && profile.VectorKinds[index] == "int") ints.Add(name, parameter.Int());
                    else if (profile.Names.Contains(name) || (index >= 0 && profile.VectorKinds[index] == "float"))
                        floats.Add(name, parameter.Float());
                    else throw parameter.Error($"unknown or non-numeric uniform {name}");
                    break;
                case bool boolean: booleans.Add(name, boolean); break;
                case Call { Name: "ExtResource" }: samplers.Add(name, Texture(External(new(parameter,doc)))); break;
                case Call { Name: "Vector2" or "Vector3" or "Vector4" or "Color" } vector
                    when vector.Args.Length == (vector.Name == "Color" ? 4 : vector.Name[^1] - '0'):
                    vectors.Add(name, vector.Args.Select(v=>v.Float()).ToArray()); break;
                default: throw parameter.Error($"unsupported shader parameter {name}");
            }
        }
        return new(Shader(source),floats,source,
            vectors.Count==0?null:vectors,samplers.Count==0?null:samplers,
            ints.Count==0?null:ints,booleans.Count==0?null:booleans);
    }
}
