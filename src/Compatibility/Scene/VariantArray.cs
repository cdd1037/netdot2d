namespace Godot.Collections;

/// <summary>A managed typed array for compatibility APIs that return node collections.</summary>
public sealed class Array<T>:List<T>
{
    public Array(){}
    public Array(IEnumerable<T> values):base(values){}
}
