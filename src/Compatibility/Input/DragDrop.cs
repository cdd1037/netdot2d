namespace Godot;

public partial class Control
{
    public const int NotificationDragBegin=21,NotificationDragEnd=22;
    public void ForceDrag(Variant data,Control? preview=null)
    {
        var view=GetViewport()??throw new InvalidOperationException("drag requires a viewport");
        if(data.VariantType==Variant.Type.Nil)throw new ArgumentException("drag data cannot be nil",nameof(data));
        if(preview is not null&&(preview.GetParent() is not null||preview.IsInsideTree()||preview.IsFreed))
            throw new ArgumentException("drag preview must be detached",nameof(preview));
        view.ForceDragRequested?.Invoke(this,data,preview);
    }
    public virtual Variant _GetDragData(Vector2 atPosition)=>default;
    public virtual bool _CanDropData(Vector2 atPosition,Variant data)=>false;
    public virtual void _DropData(Vector2 atPosition,Variant data){}
    public void SetDragPreview(Control preview)=>
        (GetViewport()??throw new InvalidOperationException("drag preview requires a viewport")).SetGuiDragPreview(preview);
}
