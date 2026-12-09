namespace Godot;

public sealed class RenderingServer : GodotObject
{
    private RenderingServer(){}
    public static RenderingServer Singleton {get;}=new();
    public static void CanvasItemAddRect(Rid item,Rect2 rect,Color color)=>item.RequireCanvas().DrawRect(rect,color);
    public static class SignalName
    {
        public const string FramePostDraw="frame_post_draw";
    }
}
