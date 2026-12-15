using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

/// <summary>Values for a script instance in an exported scene, passed to the generated C# factory.</summary>
public sealed class ScriptBinding
{
    private readonly NodeRecord _record;
    private readonly Assets _assets;

    internal ScriptBinding(NodeRecord record, Assets assets) => (_record, _assets) = (record, assets);

    public string Script => _record.Script!;
    public string NodeName => _record.Name;

    private ExportField? Find(string name, ExportFieldKind expected)
    {
        if (!_record.Fields.TryGetValue(name, out var field)) return null;
        if (field.Kind != expected)
            throw new InvalidDataException($"{NodeName}.{name}: expected {expected} but the scene contains {field.Kind}");
        return field;
    }

    public bool TryGetNumber(string name, out int value)
    {
        var field = Find(name, ExportFieldKind.Number);
        value = field?.Number ?? 0;
        return field is not null;
    }

    public bool TryGetString(string name, out string value)
    {
        var field = Find(name, ExportFieldKind.String);
        value = field?.Text ?? string.Empty;
        return field is not null;
    }

    public bool TryGetNodePath(string name, out NodePath value)
    {
        var field = Find(name, ExportFieldKind.NodePath);
        value = field is null ? default! : new NodePath(field.Text ?? string.Empty);
        return field is not null;
    }

    public bool TryGetTexture(string name, out Texture2D? value)
    {
        var field = Find(name, ExportFieldKind.Texture);
        value = field?.Asset is { } asset ? _assets.Load(asset) : null;
        return field is not null;
    }

    public bool TryGetScene(string name, out PackedScene? value)
    {
        var field = Find(name, ExportFieldKind.Scene);
        value = field?.Text is { } path ? GD.Load<PackedScene>(path) : null;
        return field is not null;
    }
}
