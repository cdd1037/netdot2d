namespace Godot;

public readonly record struct StringName(string Value)
{
    public static implicit operator StringName(string value)=>new(value);
    public override string ToString()=>Value;
}
