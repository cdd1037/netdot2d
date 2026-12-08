namespace Godot;

[AttributeUsage(AttributeTargets.Delegate)]
public sealed class SignalAttribute : Attribute;

[AttributeUsage(AttributeTargets.Class)]
public sealed class GlobalClassAttribute : Attribute;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ToolAttribute : Attribute;

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class ExportGroupAttribute(string name,string prefix="") : Attribute
{
    public string Name {get;}=name;
    public string Prefix {get;}=prefix;
}
