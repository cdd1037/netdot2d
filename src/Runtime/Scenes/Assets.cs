using System.Diagnostics.CodeAnalysis;
using Godot;
using NetDot2D.Pack;
using System.Buffers.Binary;
using System.Text.Json;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class Assets(nint host,string directory) : IDisposable
{
    private readonly Dictionary<string,(nint Handle,Texture2D Texture)> _textures=[];
    private readonly Dictionary<string,Texture2D> _namedTextures=new(StringComparer.Ordinal);
    public Texture2D? LoadNamed(IReadOnlyDictionary<string,string>? index,string path)
    {
        if(!TryFindNamed(path,index,_overlayTextureNames,out var key))return null;
        if(_namedTextures.TryGetValue(path,out var cached))return cached;
        var texture=Load(key)??throw new InvalidDataException($"missing texture asset for {path}");
        var named=new Texture2D(texture.Asset,texture.GetWidth(),texture.GetHeight(),path);
        _namedTextures.Add(path,named);
        return named;
    }
    private readonly Dictionary<(string Key,int? Blend),(nint Handle,ShaderDescriptor Desc)> _programs=[];
    public Texture2D? Load(string? key)
    {
        if(key is null)return null;
        if(!IsTextureKey(key))throw new InvalidDataException("invalid texture key");
        if(!_textures.TryGetValue(key,out var t))
        {
            byte[] data=File.ReadAllBytes(_overlayTextureFiles.GetValueOrDefault(key)??Path.Combine(directory,"textures",key));
            if(data.Length<8)throw new InvalidDataException("bad RGBA header");
            int w=BinaryPrimitives.ReadInt32LittleEndian(data),h=BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
            if(w is <1 or >4096 || h is <1 or >4096 || data.Length!=8+4*w*h)
                throw new InvalidDataException("invalid RGBA length");
            t=(CreateTexture(w,h,data.AsSpan(8)),new(key,w,h));
            _textures.Add(key,t);
        }
        return t.Texture;
    }
    public nint CreateTexture(int w,int h,ReadOnlySpan<byte> rgba)
    {
        fixed(byte* p=rgba)
        {
            nint t=Gpu.s2_texture(host,w,h,p);
            return t!=0?t:throw Gpu.Fail("create texture");
        }
    }
    public nint Get(Texture2D t)=>t is ImageTexture image?GetGenerated(image):_textures[t.Asset].Handle;

    public (nint Handle,ShaderDescriptor Desc) Program(string key,int? blend=null)
    {
        if(key is not ("default" or "tiles" or "solid" or "radial") && (key.Length!=64||!IsHex(key)))throw new InvalidDataException("invalid shader key");
        if(_programs.TryGetValue((key,blend),out var p))return p;
        string file=Path.Combine(directory,"programs",key);
        var desc=JsonSerializer.Deserialize(File.ReadAllBytes(file+".json"),PackJson.Default.ShaderDescriptor)
            ??throw new InvalidDataException("missing shader metadata");
        int samplers=desc.SamplerNames?.Length??0;
        if(desc.Blend is <0 or >2||desc.Names.Length>4||desc.Defaults.Length!=desc.Names.Length||
            samplers>4||samplers!=(desc.SamplerLinear?.Length??0)||(samplers>0&&key is ("default" or "tiles" or "solid" or "radial")))
            throw new InvalidDataException("invalid shader metadata");
        var vertex=ReadSpirv(file+".vert.spv");var fragment=ReadSpirv(file+".frag.spv");
        fixed(byte* v=vertex,f=fragment)
        {
            nint h=samplers==0
                ?Gpu.s2_pipeline_v2(host,v,vertex.Length,f,fragment.Length,blend??desc.Blend,key=="tiles"?1:key=="solid"?2:0)
                :Gpu.s2_pipeline_v3(host,v,vertex.Length,f,fragment.Length,desc.Blend,0,samplers);
            if(h==0)throw Gpu.Fail($"pipeline {key}");
            _programs.Add((key,blend),p=(h,desc));
        }
        return p;
    }
    private readonly Dictionary<string,Shader> _namedShaders=new(StringComparer.Ordinal);
    public Shader? LoadNamedShader(IReadOnlyDictionary<string,string>? index,string path)
    {
        if(index is null||!index.TryGetValue(path,out string? id))return null;
        return ShaderFor(path,id);
    }
    private Shader ShaderFor(string path,string id)
    {
        if(!PackResourcePath.IsShader(path))throw new InvalidDataException("invalid shader resource path");
        if(_namedShaders.TryGetValue(path,out var shader))
            return shader.ProgramId==id?shader:throw new InvalidDataException($"conflicting shader resource {path}");
        return _namedShaders[path]=CreateShader(path,id);
    }
    private Shader CreateShader(string path,string id)
    {
        var desc=Program(id).Desc;
        return new Shader(path,id,desc.Names,desc.Defaults,desc.VectorNames,desc.VectorKinds,desc.VectorDefaults,desc.SamplerNames,desc.SamplerLinear,desc.CanvasBuiltins,desc.ScreenSampler,desc.ScreenMipmaps);
    }
    public ShaderMaterial Material(MaterialRecord meta)
    {
        var material=new ShaderMaterial { Shader=meta.SourcePath is {} path?ShaderFor(path,meta.Shader):CreateShader("",meta.Shader) };
        foreach(var (n,v) in meta.Params)material.SetShaderParameter(n,v);
        if(meta.IntParams is not null)
            foreach(var (n,v) in meta.IntParams)material.SetShaderParameter(n,v);
        if(meta.BoolParams is not null)
            foreach(var (n,v) in meta.BoolParams)material.SetShaderParameter(n,v);
        if(meta.VectorParams is not null)
            foreach(var (name,v) in meta.VectorParams)
                material.SetShaderParameter(name,v.Length switch
                {
                    2=>(Variant)new Vector2(v[0],v[1]),
                    3=>(Variant)new Vector3(v[0],v[1],v[2]),
                    4=>(Variant)new Vector4(v[0],v[1],v[2],v[3]),
                    _=>throw new InvalidDataException("invalid packed shader uniform")
                });
        if(meta.SamplerParams is not null)
            foreach(var (name,key) in meta.SamplerParams)material.SetShaderParameter(name,Load(key));
        return material;
    }
    private static bool TryFindNamed<T>(string path,IReadOnlyDictionary<string,T>? index,IReadOnlyDictionary<string,T> overlays,
        [MaybeNullWhen(false)] out T value)
    {
        if(overlays.TryGetValue(path,out value))return true;
        if(index is not null)return index.TryGetValue(path,out value);
        value=default;
        return false;
    }
    private static bool IsTextureKey(string? key)=>
        key is {Length:69}&&key.EndsWith(".rgba",StringComparison.Ordinal)&&IsHex(key.AsSpan(0,64));
    private static byte[] ReadSpirv(string path)
    {
        var data=File.ReadAllBytes(path);
        if(data.Length<20||data.Length%4!=0||BinaryPrimitives.ReadUInt32LittleEndian(data)!=0x07230203)
            throw new InvalidDataException($"invalid SPIR-V header: {path}");
        return data;
    }
    private static bool IsHex(ReadOnlySpan<char> s)
    {
        foreach(char c in s)if(!char.IsAsciiHexDigitLower(c))return false;
        return true;
    }
    public void Dispose()
    {
        ClearGenerated();
        foreach(var map in _tileMaps.Values)if(map.Original.Buffer!=0)Gpu.s2_free_tiles(host,map.Original.Buffer);
        foreach(var v in _programs.Values)Gpu.s2_free_pipeline(host,v.Handle);
        foreach(var v in _textures.Values)Gpu.s2_free_texture(host,v.Handle);
    }
}
