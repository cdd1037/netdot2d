namespace Godot;

public static class Geometry2D
{
    public static Vector2 GetClosestPointToSegment(Vector2 point,Vector2 start,Vector2 end)
    {
        var d=end-start;
        float length=d.X*d.X+d.Y*d.Y;
        if(length<=0)return start;
        var relative=point-start;
        return start+d*Math.Clamp((relative.X*d.X+relative.Y*d.Y)/length,0,1);
    }
}
