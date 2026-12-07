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

public sealed class ShaderMaterial:Material
{
    private readonly Dictionary<string,int> _indexes;
    public string ShaderId { get; }
    public float[] Values { get; }=new float[4];
    public ShaderMaterial(string id,string[] names,float[] defaults)
    {
        ShaderId=id;
        if(names.Length>4||defaults.Length!=names.Length) throw new InvalidDataException("Invalid shader ABI");
        _indexes=names.Select((n,i)=>(n,i)).ToDictionary(x=>x.n,x=>x.i,StringComparer.Ordinal);
        defaults.CopyTo(Values,0);
    }
    public void SetShaderParameter(string parameter,float value)
    {
        if(!float.IsFinite(value) || !_indexes.TryGetValue(parameter,out int slot))
            throw new ArgumentException($"Shader {ShaderId}: invalid shader parameter {parameter}");
        Values[slot]=value;
    }
}
