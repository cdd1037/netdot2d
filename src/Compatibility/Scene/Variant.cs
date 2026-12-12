using System.Globalization;
namespace Godot;

/// <summary>Managed metadata shared by the UI controls.</summary>
public readonly record struct Variant
{
    public enum Type { Nil=0,Bool=1,Int=2,Float=3,String=4,Vector2=5,Vector2I=6,Rect2=7,Vector3=9,Vector4=12,Color=20,Object=24,Dictionary=27,PackedInt32Array=30 }
    private readonly object? _value;
    private Variant(object? value)=>_value=value;
    public static Variant CreateFrom<T>(T value)=>value switch
    {
        null=>default,Variant v=>v,string s=>s,StringName n=>n.Value,bool b=>b,
        byte v=>(int)v,sbyte v=>(int)v,short v=>(int)v,ushort v=>(int)v,int v=>v,uint v=>(long)v,long v=>v,
        float v=>v,double v=>v,Vector2 v=>v,Vector2I v=>v,Rect2 v=>v,Vector3 v=>v,Vector4 v=>v,Color v=>v,GodotObject v=>v,
        Collections.Dictionary v=>v,int[] v=>v,_=>throw new NotSupportedException($"Variant value type {typeof(T).Name}")
    };
    public Type VariantType=>_value switch
    {
        bool=>Type.Bool,long=>Type.Int,double=>Type.Float,string=>Type.String,Vector2=>Type.Vector2,Vector2I=>Type.Vector2I,Rect2=>Type.Rect2,Vector3=>Type.Vector3,Vector4=>Type.Vector4,Color=>Type.Color,GodotObject=>Type.Object,Collections.Dictionary=>Type.Dictionary,int[]=>Type.PackedInt32Array,_=>Type.Nil
    };
    public static implicit operator Variant(string? value)=>new(value);
    public static implicit operator Variant(bool value)=>new(value);
    public static implicit operator Variant(int value)=>new((long)value);
    public static implicit operator Variant(long value)=>new(value);
    public static implicit operator Variant(float value)=>new((double)value);
    public static implicit operator Variant(double value)=>new(value);
    public static implicit operator Variant(GodotObject? value)=>new(value);
    public static implicit operator Variant(Collections.Dictionary? value)=>new(value);
    public static implicit operator Variant(Vector2 value)=>new(value);
    public static implicit operator Variant(Vector2I value)=>new(value);
    public static implicit operator Variant(Rect2 value)=>new(value);
    public static implicit operator Variant(Vector3 value)=>new(value);
    public static implicit operator Variant(Vector4 value)=>new(value);
    public static implicit operator Variant(Color value)=>new(value);
    public Vector2 AsVector2()=>_value is Vector2 value?value:default;
    public Vector2I AsVector2I()=>_value switch{Vector2I value=>value,Vector2 value=>(Vector2I)value,_=>default};
    public Vector3 AsVector3()=>_value is Vector3 value?value:default;
    public Vector4 AsVector4()=>_value is Vector4 value?value:default;
    public Color AsColor()=>_value is Color value?value:default;
    public string AsString()=>_value is IFormattable f?f.ToString(null,CultureInfo.InvariantCulture):_value?.ToString()??"";
    public long AsInt64()=>_value switch
    {
        long i=>i,bool b=>b?1:0,double f when double.IsFinite(f)=>(long)f,
        string s when long.TryParse(s,NumberStyles.Integer,CultureInfo.InvariantCulture,out long i)=>i,_=>0
    };
    public static implicit operator Variant(int[]? value)=>new(value?.ToArray());
    public int[] AsInt32Array()=>_value is int[] values?values.ToArray():[];
    public int AsInt32()=>unchecked((int)AsInt64());
    public double AsDouble()=>_value is double number?number:
        _value is string s&&double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double parsed)?parsed:AsInt64();
    public bool AsBool()=>_value switch{bool b=>b,long i=>i!=0,double d=>d!=0,string s=>s.Length!=0,GodotObject=>true,_=>false};
    public T As<T>()=>_value is T value?value:default!;
    internal bool TryGetExact<T>([System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)]out T value)
    {
        if(_value is T result){value=result;return true;}
        value=default;return false;
    }
    public GodotObject? AsGodotObject()=>_value as GodotObject;
    public Collections.Dictionary AsGodotDictionary()=>_value as Collections.Dictionary??new();
}
