namespace Godot;

public record struct Vector2(float X, float Y)
{
    public static Vector2 Zero => default;
    public static Vector2 One => new(1,1);
    public static Vector2 Up=>new(0,-1);
    public static Vector2 Down=>new(0,1);
    public static Vector2 Left=>new(-1,0);
    public static Vector2 Right=>new(1,0);
    public static Vector2 operator -(Vector2 a)=>new(-a.X,-a.Y);
    public static explicit operator Vector2I(Vector2 a)=>new((int)a.X,(int)a.Y);
    public readonly Vector2 Max(Vector2 other)=>new(MathF.Max(X,other.X),MathF.Max(Y,other.Y));
    public readonly Vector2 Min(Vector2 other)=>new(MathF.Min(X,other.X),MathF.Min(Y,other.Y));
    public readonly Vector2 Clamp(Vector2 min,Vector2 max)=>new(Math.Clamp(X,min.X,max.X),Math.Clamp(Y,min.Y,max.Y));
    public readonly Vector2 Round()=>new(Mathf.Round(X),Mathf.Round(Y));
    public readonly float Length()=>MathF.Sqrt(X*X+Y*Y);
    public readonly Vector2 Floor()=>new(MathF.Floor(X),MathF.Floor(Y));
    public readonly Vector2 Ceil()=>new(MathF.Ceiling(X),MathF.Ceiling(Y));
    public readonly Vector2 Abs()=>new(MathF.Abs(X),MathF.Abs(Y));
    public static Vector2 operator *(Vector2 a,Vector2 b)=>new(a.X*b.X,a.Y*b.Y);
    public static Vector2 operator /(Vector2 a,Vector2 b)=>new(a.X/b.X,a.Y/b.Y);
    public readonly float DistanceSquaredTo(Vector2 to)
    {
        var d=to-this;
        return d.X*d.X+d.Y*d.Y;
    }
    public readonly float DistanceTo(Vector2 to)=>MathF.Sqrt(DistanceSquaredTo(to));
    public readonly Vector2 Lerp(Vector2 to,float weight)=>this+(to-this)*weight;
    public readonly bool IsEqualApprox(Vector2 other)=>Mathf.IsEqualApprox(X,other.X)&&Mathf.IsEqualApprox(Y,other.Y);
    public static Vector2 operator -(Vector2 a, Vector2 b)=>new(a.X-b.X,a.Y-b.Y);
    public static Vector2 operator *(float a,Vector2 b)=>b*a;
    public static Vector2 operator *(Vector2 a,float b)=>new(a.X*b,a.Y*b);
    public static Vector2 operator /(Vector2 a,float b)=>new(a.X/b,a.Y/b);
    public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.X+b.X,a.Y+b.Y);
}
