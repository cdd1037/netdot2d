using System.Diagnostics.CodeAnalysis;
using Godot;
using NetDot2D.Pack;
using System.Buffers.Binary;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class Assets(nint host,string directory) : IDisposable
{
    private readonly Dictionary<string,(nint Handle,PackedTexture Texture)> _textures=[];
    private bool _disposed;
    private readonly Dictionary<string,Texture2D> _namedTextures=new(StringComparer.Ordinal);
    public Texture2D? LoadNamed(IReadOnlyDictionary<string,string>? index,string path)
    {
        if(!TryFindNamed(path,index,_overlayTextureNames,out var key))return null;
        if(_namedTextures.TryGetValue(path,out var cached))return cached;
        Load(key);
        var named=_textures[key].Texture.Named(path);
        _namedTextures.Add(path,named);
        return named;
    }
    public bool HasQuadBatch {get;}=File.Exists(Path.Combine(directory,"programs","quad_batch"+PackBinary.ShaderSuffix));
    private readonly Dictionary<nint,(int? Blend,int Format)> _defaultQuadPrograms=[];
    public bool TryGetQuadVariant(nint value,out (int? Blend,int Format) variant)=>_defaultQuadPrograms.TryGetValue(value,out variant);
    public bool HasRoundedMesh {get;}=File.Exists(Path.Combine(directory,"programs","rounded"+PackBinary.ShaderSuffix));
    public bool HasRoundedMask {get;}=File.Exists(Path.Combine(directory,"programs","rounded_mask"+PackBinary.ShaderSuffix));
    public bool HasNinePatch {get;}=File.Exists(Path.Combine(directory,"programs","nine_patch"+PackBinary.ShaderSuffix));
    private readonly Dictionary<(string Key,int? Blend,int Format,bool LineStrip),(nint Handle,ShaderDescriptor Desc)> _programs=[];
    public Texture2D? Load(string? key)
    {
        if(key is null)return null;
        if(!PackTexture.IsKey(key))throw new InvalidDataException("invalid texture key");
        if(!_textures.TryGetValue(key,out var t))
        {
            bool overlay=_overlayTextureFiles.TryGetValue(key,out var file);
            file??=Path.Combine(directory,"textures",key);
            var data=ReadTextureData(file,out int w,out int h);
            t=(CreateTexture(w,h,data),new(key,w,h,file,overlay?this:null));
            _textures.Add(key,t);
        }
        return t.Texture;
    }

    private static byte[] ReadTextureData(string path,out int width,out int height)
    {
        using var file=File.OpenRead(path);
        byte[] data=new byte[PackTexture.ReadHeader(file,out width,out height)];
        file.ReadExactly(data);
        return data;
    }
    private static byte[] ReadTextureSnapshot(Texture2D texture,string path)
    {
        var rgba=ReadTextureData(path,out int width,out int height);
        if(width!=texture.GetWidth()||height!=texture.GetHeight())
            throw new InvalidDataException("packed texture changed dimensions");
        return rgba;
    }

    // Base pack bytes are immutable. MOD pixels can change on disk, so read
    // those from the uploaded texture on demand instead of keeping a CPU copy.
    private sealed class PackedTexture(string key,int width,int height,string path,Assets? overlayOwner,string resourcePath=""):
        Texture2D(key,width,height,resourcePath)
    {
        public byte[] ReadPixels()=>overlayOwner is null?ReadTextureSnapshot(this,path):overlayOwner.DownloadTexture(this);
        public PackedTexture Named(string name)=>new(Asset,GetWidth(),GetHeight(),path,overlayOwner,name);
        public override Image? GetImage()
        {
            if(Disposed||overlayOwner?._disposed==true)return null;
            return Image.CreateFromData(GetWidth(),GetHeight(),false,Image.Format.Rgba8,ReadPixels());
        }
    }

    private byte[] DownloadTexture(PackedTexture texture)
    {
        ObjectDisposedException.ThrowIf(_disposed,this);
        int width=texture.GetWidth(),height=texture.GetHeight();
        var data=GC.AllocateUninitializedArray<byte>(checked(4*width*height));
        fixed(byte* pixels=data)
            if(Gpu.s2_read_texture_rgba(host,_textures[texture.Asset].Handle,width,height,pixels)==0)
                throw Gpu.Fail("read texture");
        return data;
    }

    public nint CreateTexture(int w,int h,ReadOnlySpan<byte> rgba)
    {
        fixed(byte* p=rgba)
        {
            nint t=Gpu.s2_texture(host,w,h,p);
            return t!=0?t:throw Gpu.Fail("create texture");
        }
    }
    public Action<nint>? BeforeTextureRelease;
    public void ReleaseTexture(nint handle)
    {
        BeforeTextureRelease?.Invoke(handle);
        Gpu.s2_free_texture(host,handle);
    }
    public nint Get(Texture2D t)=>t is ImageTexture image?GetGenerated(image):_textures[t.Asset].Handle;

    public (nint Handle,ShaderDescriptor Desc) Program(string key,int? blend=null,int format=0,bool lineStrip=false)
    {
        if(key is not ("default" or "tiles" or "solid" or "radial" or "nine_patch" or "quad_batch" or "rounded" or "rounded_mask") && (key.Length!=64||!IsHex(key)))throw new InvalidDataException("invalid shader key");
        if(_programs.TryGetValue((key,blend,format,lineStrip),out var p))return p;
        string file=Path.Combine(directory,"programs",key);
        using var descriptor=File.OpenRead(file+PackBinary.ShaderSuffix);
        var desc=PackBinary.ReadShader(descriptor);
        int samplers=desc.SamplerNames?.Length??0;
        if(desc.Blend is <0 or >2||desc.Names.Length>4||desc.Defaults.Length!=desc.Names.Length||
            samplers>4||samplers!=(desc.SamplerLinear?.Length??0)||(samplers>0&&key is ("default" or "tiles" or "solid" or "radial" or "nine_patch" or "quad_batch" or "rounded" or "rounded_mask")))
            throw new InvalidDataException("invalid shader metadata");
        var vertex=ReadSpirv(file+".vert.spv");var fragment=ReadSpirv(file+".frag.spv");
        fixed(byte* v=vertex,f=fragment)
        {
            int instanced=key switch {"tiles"=>1,"solid"=>lineStrip?4:2,"quad_batch"=>3,"rounded"=>5,"rounded_mask"=>6,_=>0};
            nint h=Gpu.s2_pipeline_v4(host,v,vertex.Length,f,fragment.Length,
                blend??desc.Blend,instanced,samplers,format);
            if(h==0)throw Gpu.Fail($"pipeline {key}");
            _programs.Add((key,blend,format,lineStrip),p=(h,desc));
            if(key=="default")_defaultQuadPrograms.Add(h,(blend,format));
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
        if(_disposed)return;
        _disposed=true;
        ClearGenerated();
        foreach(var map in _tileMaps.Values)if(map.Original.Buffer!=0)Gpu.s2_free_tiles(host,map.Original.Buffer);
        foreach(var v in _programs.Values)Gpu.s2_free_pipeline(host,v.Handle);
        foreach(var v in _textures.Values)ReleaseTexture(v.Handle);
    }
}
