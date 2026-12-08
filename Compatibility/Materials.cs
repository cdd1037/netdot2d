namespace Godot;

// Material state is CPU-side. GPU pipelines are shared and owned by the player.
public abstract class Material:Resource
{
}

public sealed class CanvasItemMaterial:Material
{
    public enum BlendModeEnum { Mix,Add,Sub,Mul,PremultAlpha }
    public BlendModeEnum BlendMode {get;set;}
}

public sealed class Shader:Resource
{
    public string ProgramId {get;}
    internal readonly Dictionary<string,int> Indexes;
    internal readonly float[] Defaults;
    internal readonly Dictionary<string,int> VectorIndexes;
    internal readonly float[] VectorDefaults;
    internal readonly string[] VectorKinds;
    internal readonly Dictionary<string,int> SamplerIndexes;
    private readonly bool[] _samplerLinear;
    public ReadOnlySpan<bool> SamplerLinear=>_samplerLinear;
    public bool CanvasBuiltins {get;}
    public int ScreenSampler {get;}
    public bool ScreenMipmaps {get;}
    public Shader(string path,string id,string[] names,float[] defaults,string[]? vectorNames=null,string[]? vectorKinds=null,float[]? vectorDefaults=null,string[]? samplerNames=null,bool[]? samplerLinear=null,bool canvasBuiltins=false,int screenSampler=-1,bool screenMipmaps=false)
    {
        vectorNames??=[];vectorKinds??=[];vectorDefaults??=[];samplerNames??=[];samplerLinear??=[];
        if(names.Length>4||defaults.Length!=names.Length||defaults.Any(v=>!float.IsFinite(v))||
            vectorNames.Length>6||vectorKinds.Length!=vectorNames.Length||vectorDefaults.Length!=4*vectorNames.Length||
            vectorDefaults.Any(v=>!float.IsFinite(v))||vectorKinds.Any(k=>k is not ("vec2" or "vec3" or "vec4" or "color" or "float" or "int" or "bool"))||
            samplerNames.Length>4||samplerNames.Length!=samplerLinear.Length||
            screenSampler < -1||screenSampler>=samplerNames.Length||screenSampler>=0&&!canvasBuiltins||screenMipmaps&&screenSampler<0||
            names.Concat(vectorNames).Concat(samplerNames).Distinct(StringComparer.Ordinal).Count()!=names.Length+vectorNames.Length+samplerNames.Length)
            throw new InvalidDataException("Invalid shader ABI");
        ResourcePath=path;ProgramId=id;CanvasBuiltins=canvasBuiltins;ScreenSampler=screenSampler;ScreenMipmaps=screenMipmaps;
        Indexes=names.Select((n,i)=>(n,i)).ToDictionary(x=>x.n,x=>x.i,StringComparer.Ordinal);
        VectorIndexes=vectorNames.Select((n,i)=>(n,i)).ToDictionary(x=>x.n,x=>x.i,StringComparer.Ordinal);
        Defaults=(float[])defaults.Clone();VectorDefaults=(float[])vectorDefaults.Clone();
        VectorKinds=(string[])vectorKinds.Clone();
        SamplerIndexes=samplerNames.Select((n,i)=>(n,i)).ToDictionary(x=>x.n,x=>x.i,StringComparer.Ordinal);
        _samplerLinear=(bool[])samplerLinear.Clone();
    }
}

public sealed class ShaderMaterial:Material
{
    private Shader? _shader;
    private readonly float[] _values=new float[4];
    private float[] _vectorValues=[];
    private Texture2D?[] _textures=[];
    public ReadOnlySpan<Texture2D?> SamplerTextures=>_textures;
    public ReadOnlySpan<float> Values=>_values;
    public ReadOnlySpan<float> VectorValues=>_vectorValues;
    public Shader? Shader
    {
        get=>_shader;
        set
        {
            if(value==_shader)return;
            _shader=value;Array.Clear(_values);
            value?.Defaults.CopyTo(_values,0);
            _vectorValues=value?.VectorDefaults.Length>0?new float[24]:[];
            value?.VectorDefaults.CopyTo(_vectorValues,0);
            _textures=value is null||value.SamplerIndexes.Count==0?[]:new Texture2D?[value.SamplerIndexes.Count];
        }
    }
    public void SetShaderParameter(string parameter,Variant value)
    {
        if(_shader is not null)
        {
            if(_shader.SamplerIndexes.TryGetValue(parameter,out int textureSlot)&&textureSlot!=_shader.ScreenSampler)
            {
                if(value.VariantType==Variant.Type.Nil){_textures[textureSlot]=null;return;}
                if(value.AsGodotObject() is Texture2D texture and not AtlasTexture)
                {
                    _textures[textureSlot]=texture;return;
                }
            }
            if(_shader.Indexes.TryGetValue(parameter,out int scalarSlot)&&value.VariantType is Variant.Type.Float or Variant.Type.Int)
            {
                float scalar=(float)value.AsDouble();
                if(float.IsFinite(scalar)){_values[scalarSlot]=scalar;return;}
            }
            if(_shader.VectorIndexes.TryGetValue(parameter,out int slot))
            {
                var v=(_shader.VectorKinds[slot],value.VariantType) switch
                {
                    ("float",Variant.Type.Float or Variant.Type.Int)=>new Vector4((float)value.AsDouble(),0,0,0),
                    ("int",Variant.Type.Int) when value.AsInt64() is >=int.MinValue and <=int.MaxValue=>IntParts(value.AsInt32()),
                    ("bool",Variant.Type.Bool)=>new Vector4(value.AsBool()?1:0,0,0,0),
                    ("vec2",Variant.Type.Vector2)=>Expand(value.AsVector2()),
                    ("vec3",Variant.Type.Vector3)=>Expand(value.AsVector3()),
                    ("vec4" or "color",Variant.Type.Vector4)=>value.AsVector4(),
                    ("color",Variant.Type.Color)=>Expand(value.AsColor()),
                    _=>new Vector4(float.NaN,0,0,0)
                };
                if(float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z)&&float.IsFinite(v.W))
                {
                    var dest=_vectorValues.AsSpan(slot*4,4);
                    dest[0]=v.X;dest[1]=v.Y;dest[2]=v.Z;dest[3]=v.W;
                    return;
                }
            }
        }
        throw new ArgumentException($"Shader {_shader?.ResourcePath}: invalid shader parameter {parameter}");
    }
    public Variant GetShaderParameter(string parameter)
    {
        if(_shader is null)return default;
        if(_shader.Indexes.TryGetValue(parameter,out int slot))return _values[slot];
        if(_shader.SamplerIndexes.TryGetValue(parameter,out slot))return _textures[slot];
        if(!_shader.VectorIndexes.TryGetValue(parameter,out slot))return default;
        var a=_vectorValues.AsSpan(slot*4,4);
        return _shader.VectorKinds[slot] switch
        {
            "float"=>(Variant)a[0],
            "int"=>(Variant)(((int)a[0]<<16)|(int)a[1]),
            "bool"=>(Variant)(a[0]!=0),
            "vec2"=>(Variant)new Vector2(a[0],a[1]),
            "vec3"=>(Variant)new Vector3(a[0],a[1],a[2]),
            "color"=>(Variant)new Color(a[0],a[1],a[2],a[3]),
            _=>(Variant)new Vector4(a[0],a[1],a[2],a[3])
        };
    }
    private static Vector4 IntParts(int v)=>new((uint)v>>16,v&65535,0,0);
    private static Vector4 Expand(Vector2 v)=>new(v.X,v.Y,0,0);
    private static Vector4 Expand(Vector3 v)=>new(v.X,v.Y,v.Z,0);
    private static Vector4 Expand(Color v)=>new(v.R,v.G,v.B,v.A);
}
