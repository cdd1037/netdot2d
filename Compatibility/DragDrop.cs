namespace Godot;

public partial class Control
{
    public virtual Variant _GetDragData(Vector2 atPosition)=>default;
    public virtual bool _CanDropData(Vector2 atPosition,Variant data)=>false;
    public virtual void _DropData(Vector2 atPosition,Variant data){}
    public void SetDragPreview(Control preview)=>
        (GetViewport()??throw new InvalidOperationException("drag preview requires a viewport")).SetGuiDragPreview(preview);
}
