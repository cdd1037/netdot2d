namespace Godot;

/// <summary>Refreshes the shared screen texture at this item's canvas draw order.</summary>
public class BackBufferCopy:Node2D
{
    public enum CopyModeEnum { Disabled,Rect,Viewport }
    public CopyModeEnum CopyMode {get;set;}=CopyModeEnum.Rect;
    public Rect2 Rect {get;set;}=new(-100,-100,200,200);
}
