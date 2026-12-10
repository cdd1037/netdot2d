using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

/// <summary>Values for a script instance in an exported scene, passed to the generated C# factory.</summary>
public sealed class ScriptBinding
{
    private readonly NodeRecord _record;
    private readonly Assets _assets;

    internal ScriptBinding(NodeRecord record,Assets assets)=>(_record,_assets)=(record,assets);

    public string Script=>_record.Script!;
    public string NodeName=>_record.Name;

    public bool TryGetNumber(string name,out int value)
    {
        if(_record.Fields.TryGetValue(name,out var field)){value=field.Number;return true;}
        value=0;return false;
    }

    public bool TryGetString(string name,out string value)
    {
        if(_record.Fields.TryGetValue(name,out var field)){value=field.Text??string.Empty;return true;}
        value=string.Empty;return false;
    }

    public bool TryGetNodePath(string name,out NodePath value)
    {
        if(TryGetString(name,out var text)){value=new(text);return true;}
        value=default!;return false;
    }

    public bool TryGetTexture(string name,out Texture2D? value)
    {
        if(_record.Fields.TryGetValue(name,out var field)){value=_assets.Load(field.Asset);return true;}
        value=null;return false;
    }

    public bool TryGetScene(string name,out PackedScene? value)
    {
        if(_record.Fields.TryGetValue(name,out var field)){value=field.Text is {} path?GD.Load<PackedScene>(path):null;return true;}
        value=null;return false;
    }
}
