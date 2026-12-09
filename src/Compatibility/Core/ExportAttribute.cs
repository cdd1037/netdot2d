namespace Godot;

public enum PropertyHint { None=0,Range=1 }

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class ExportAttribute(PropertyHint hint=PropertyHint.None,string hintString="") : Attribute
{
    public PropertyHint Hint {get;}=hint;
    public string HintString {get;}=hintString;
}
