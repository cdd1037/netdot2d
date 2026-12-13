namespace Godot;

public sealed class RenderingServer : GodotObject
{
    private RenderingServer(){}
    public static RenderingServer Singleton {get;}=new();
    public static void CanvasItemAddRect(Rid item,Rect2 rect,Color color)=>item.AddRect(rect,color);
    public enum CanvasItemTextureRepeat { Default,Disabled,Enabled,Mirror }
    public static void CanvasItemSetDefaultTextureRepeat(Rid item,CanvasItemTextureRepeat repeat)=>
        item.SetRepeat(repeat switch
        {
            CanvasItemTextureRepeat.Default=>CanvasItem.TextureRepeatEnum.ParentNode,
            CanvasItemTextureRepeat.Disabled=>CanvasItem.TextureRepeatEnum.Disabled,
            CanvasItemTextureRepeat.Enabled=>CanvasItem.TextureRepeatEnum.Enabled,
            CanvasItemTextureRepeat.Mirror=>CanvasItem.TextureRepeatEnum.Mirror,
            _=>throw new ArgumentOutOfRangeException(nameof(repeat))
        });
    public static event Action? FramePostDraw;
    internal static bool HasPostDrawListeners=>FramePostDraw is not null;
    internal static void EmitFramePostDraw()=>FramePostDraw?.Invoke();
    public static class SignalName
    {
        public const string FramePostDraw="frame_post_draw";
    }
}
