using Godot;
using NetDot2D.Pack;
using System.Security.Cryptography;

public partial class Export
{
    private MaterialRecord? ReadMaterial(CanvasItem s,string here)
    {
        if(s.Material is null)return null;
        if(s.Material is not ShaderMaterial {Shader:{} shader} mat)
            throw new InvalidDataException($"{here}: only external ShaderMaterial on canvas items is supported");
        string path=shader.ResourcePath;
        string key=WriteShader(shader,path,here);
        var values=new Dictionary<string,float>(StringComparer.Ordinal);
        var vectors=new Dictionary<string,float[]>(StringComparer.Ordinal);
        var samplers=new Dictionary<string,string>(StringComparer.Ordinal);
        var ints=new Dictionary<string,int>(StringComparer.Ordinal);
        var bools=new Dictionary<string,bool>(StringComparer.Ordinal);
        foreach(var item in shader.GetShaderUniformList())
        {
            var u=item.AsGodotDictionary();
            var name=u["name"].AsString();
            var value=mat.GetShaderParameter(name);
            switch(value.VariantType)
            {
                case Variant.Type.Nil:break;
                case Variant.Type.Float:values[name]=(float)value.AsDouble();break;
                case Variant.Type.Int:ints[name]=checked((int)value.AsInt64());break;
                case Variant.Type.Bool:bools[name]=value.AsBool();break;
                case Variant.Type.Vector2:var v2=value.AsVector2();vectors[name]=[v2.X,v2.Y];break;
                case Variant.Type.Vector3:var v3=value.AsVector3();vectors[name]=[v3.X,v3.Y,v3.Z];break;
                case Variant.Type.Vector4:var v4=value.AsVector4();vectors[name]=[v4.X,v4.Y,v4.Z,v4.W];break;
                case Variant.Type.Color:var c=value.AsColor();vectors[name]=[c.R,c.G,c.B,c.A];break;
                case Variant.Type.Object when value.AsGodotObject() is Texture2D tex and not AtlasTexture:
                    samplers[name]=Asset(tex,here+":"+name)!;
                    break;
                default:throw new InvalidDataException($"{here}:{path}: unsupported shader uniform {name}");
            }
        }
        return new(key,values,path,vectors.Count==0?null:vectors,samplers.Count==0?null:samplers,ints.Count==0?null:ints,bools.Count==0?null:bools);
    }
    private string WriteShader(Shader shader,string path,string here)
    {
        if(!PackResourcePath.IsShader(path))throw new InvalidDataException($"{here}: shader must be an external .gdshader");
        if(_shaders.TryGetValue(path,out var existing))return existing;
        foreach(var item in shader.GetShaderUniformList())
        {
            var uniform=item.AsGodotDictionary();
            if((Variant.Type)uniform["type"].AsInt64() is not (Variant.Type.Float or Variant.Type.Int or Variant.Type.Bool or Variant.Type.Vector2 or Variant.Type.Vector3 or Variant.Type.Vector4 or Variant.Type.Color or Variant.Type.Object))
                throw new InvalidDataException($"{here}:{path}: unsupported uniform {uniform["name"].AsString()}");
        }
        byte[] src=Godot.FileAccess.GetFileAsBytes(path);
        if(src.Length==0)throw new InvalidDataException($"{here}: empty shader {path}");
        string key=Convert.ToHexString(SHA256.HashData(src)).ToLowerInvariant();
        string dir=Path.Combine(_out,"shader-source");Directory.CreateDirectory(dir);
        if(!File.Exists(Path.Combine(dir,key+".gdshader")))
        {
            File.WriteAllBytes(Path.Combine(dir,key+".gdshader"),src);
            File.WriteAllText(Path.Combine(dir,key+".path"),path);
        }
        _shaders.Add(path,key);
        return key;
    }
}
