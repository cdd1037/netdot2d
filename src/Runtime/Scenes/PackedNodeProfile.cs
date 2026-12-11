using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

public sealed record PackedNodeProfile(Func<string,string,Node> Create,Action<PackedNodeBinding> Bind);

/// <summary>Dispatches optional packed state to a node after common scene properties are applied.</summary>
public readonly struct PackedNodeBinding
{
    private readonly SceneBinder _binder;
    private readonly NodeRecord _record;
    internal PackedNodeBinding(SceneBinder binder,Node node,NodeRecord record)
        =>(_binder,Node,_record)=(binder,node,record);

    public Node Node {get;}
    public string Kind=>_record.Kind;
    public void BindFileDialog(FileDialog node)=>_binder.BindFileDialog(node,_record);
    public void BindOptionButton(OptionButton node)=>_binder.BindOptionButton(node,_record);
    public void BindLineEdit(LineEdit node)=>_binder.BindLineEdit(node,_record);
    public void BindSpinBox(SpinBox node)=>_binder.BindSpinBox(node,_record);
    public void BindRichTextLabel(RichTextLabel node)=>_binder.BindRichTextLabel(node,_record);
    public void BindTree(Tree node)=>_binder.BindTree(node,_record);
}
