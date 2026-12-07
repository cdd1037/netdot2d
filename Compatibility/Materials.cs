namespace Godot;

// Material state is CPU-side. GPU pipelines are shared and owned by the player.
public abstract class Material:GodotObject,IDisposable
{
    public void Dispose()=>GC.SuppressFinalize(this);
}

public sealed class CanvasItemMaterial:Material
{
    public enum BlendModeEnum { Mix,Add,Sub,Mul,PremultAlpha }
    public BlendModeEnum BlendMode {get;set;}
}

public sealed class Shader:GodotObject
{
    public string ResourcePath {get;}
    public string ProgramId {get;}
    internal readonly Dictionary<string,int> Indexes;
    internal readonly float[] Defaults;
    public Shader(string path,string id,string[] names,float[] defaults)
    {
        if(names.Length>4||defaults.Length!=names.Length||defaults.Any(v=>!float.IsFinite(v)))
            throw new InvalidDataException("Invalid shader ABI");
        ResourcePath=path;ProgramId=id;
        Indexes=names.Select((n,i)=>(n,i)).ToDictionary(x=>x.n,x=>x.i,StringComparer.Ordinal);
        Defaults=(float[])defaults.Clone();
    }
}

public sealed class ShaderMaterial:Material
{
    private Shader? _shader;
    private readonly float[] _values=new float[4];
    public ReadOnlySpan<float> Values=>_values;
    public Shader? Shader
    {
        get=>_shader;
        set
        {
            if(value==_shader)return;
            _shader=value;Array.Clear(_values);
            value?.Defaults.CopyTo(_values,0);
        }
    }
    public void SetShaderParameter(string parameter,Variant value)
    {
        float scalar=value.VariantType is Variant.Type.Float or Variant.Type.Int?(float)value.AsDouble():float.NaN;
        if(!float.IsFinite(scalar)||_shader is null||!_shader.Indexes.TryGetValue(parameter,out int slot))
            throw new ArgumentException($"Shader {_shader?.ResourcePath}: invalid shader parameter {parameter}");
        _values[slot]=scalar;
    }
    public Variant GetShaderParameter(string parameter)=>
        _shader is not null&&_shader.Indexes.TryGetValue(parameter,out int slot)?(Variant)_values[slot]:default;
}
