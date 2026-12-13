namespace Godot;

/// <summary>A visual 2D layer whose contents scroll at a fraction of the view's movement.</summary>
public class Parallax2D : Node2D
{
    private Vector2 _scrollScale=Vector2.One,_scrollOffset,_repeatSize;
    private int _repeatTimes=1;

    public Vector2 ScrollScale {get=>_scrollScale;set=>_scrollScale=Finite(value);}
    public Vector2 ScrollOffset {get=>_scrollOffset;set=>_scrollOffset=Finite(value);}
    /// <summary>Repeat period in local pixels. Zero disables repetition on that axis.</summary>
    public Vector2 RepeatSize
    {
        get=>_repeatSize;
        set {value=Finite(value);_repeatSize=new(MathF.Max(0,value.X),MathF.Max(0,value.Y));}
    }

    /// <summary>Extra copies per repeating axis, bounded to 64 per axis.</summary>
    public int RepeatTimes {get=>_repeatTimes;set=>_repeatTimes=Math.Clamp(value,1,64);}
    private static Vector2 Finite(Vector2 value)=>float.IsFinite(value.X)&&float.IsFinite(value.Y)?value:
        throw new ArgumentOutOfRangeException(nameof(value),"Parallax values must be finite.");
}
