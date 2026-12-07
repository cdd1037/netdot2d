using System.Globalization;
namespace Godot;

/// <summary>Managed scalar metadata shared by the UI controls.</summary>
public readonly record struct Variant
{
    public enum Type { Nil=0,Bool=1,Int=2,Float=3,String=4,Object=24,Dictionary=27 }
    private readonly object? _value;
    private Variant(object? value)=>_value=value;
    public Type VariantType=>_value switch
    {
        bool=>Type.Bool,long=>Type.Int,double=>Type.Float,string=>Type.String,GodotObject=>Type.Object,Collections.Dictionary=>Type.Dictionary,_=>Type.Nil
    };
    public static implicit operator Variant(string? value)=>new(value);
    public static implicit operator Variant(bool value)=>new(value);
    public static implicit operator Variant(int value)=>new((long)value);
    public static implicit operator Variant(long value)=>new(value);
    public static implicit operator Variant(float value)=>new((double)value);
    public static implicit operator Variant(double value)=>new(value);
    public static implicit operator Variant(GodotObject? value)=>new(value);
    public static implicit operator Variant(Collections.Dictionary? value)=>new(value);
    public string AsString()=>_value is IFormattable f?f.ToString(null,CultureInfo.InvariantCulture):_value?.ToString()??"";
    public long AsInt64()=>_value switch
    {
        long i=>i,bool b=>b?1:0,double f when double.IsFinite(f)=>(long)f,
        string s when long.TryParse(s,NumberStyles.Integer,CultureInfo.InvariantCulture,out long i)=>i,_=>0
    };
    public int AsInt32()=>unchecked((int)AsInt64());
    public double AsDouble()=>_value is double number?number:
        _value is string s&&double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double parsed)?parsed:AsInt64();
    public bool AsBool()=>_value switch{bool b=>b,long i=>i!=0,double d=>d!=0,string s=>s.Length!=0,GodotObject=>true,_=>false};
    public GodotObject? AsGodotObject()=>_value as GodotObject;
    public Collections.Dictionary AsGodotDictionary()=>_value as Collections.Dictionary??new();
}
