namespace Godot;

// Vector uniforms are also useful to 2D shaders; they do not introduce a 3D scene API.
public record struct Vector3(float X,float Y,float Z)
{
    public static Vector3 Zero=>default;
    public static Vector3 operator /(Vector3 v,float d)=>new(v.X/d,v.Y/d,v.Z/d);
}
public record struct Vector4(float X,float Y,float Z,float W)
{
    public static Vector4 Zero=>default;
}
