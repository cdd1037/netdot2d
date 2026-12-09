namespace Godot;

public static partial class Mathf
{
    public const float Pi=MathF.PI,Tau=MathF.Tau;
    public static float Lerp(float from,float to,float weight)=>from+(to-from)*weight;
    public static double Clamp(double value,double min,double max)=>Math.Clamp(value,min,max);
    public static float Max(float a,float b)=>MathF.Max(a,b);
    public static double Max(double a,double b)=>Math.Max(a,b);
    public static int Max(int a,int b)=>Math.Max(a,b);
    public static int Min(int a,int b)=>Math.Min(a,b);
    public static float Min(float a,float b)=>MathF.Min(a,b);
    public static double Min(double a,double b)=>Math.Min(a,b);
    public static float Abs(float value)=>MathF.Abs(value);
    public static double Abs(double value)=>Math.Abs(value);
    public static int Abs(int value)=>Math.Abs(value);
    public static float Floor(float value)=>MathF.Floor(value);
    public static double Floor(double value)=>Math.Floor(value);
    public static float Ceil(float value)=>MathF.Ceiling(value);
    public static double Ceil(double value)=>Math.Ceiling(value);
    // GodotSharp rounds midpoint values to the nearest even integer.
    public static float Round(float value)=>MathF.Round(value);
    public static double Round(double value)=>Math.Round(value);
    public static int RoundToInt(float value)=>(int)Round(value);
    public static int RoundToInt(double value)=>(int)Round(value);
    public static bool IsZeroApprox(float value)=>MathF.Abs(value)<1e-5f;
    public static bool IsEqualApprox(float a,float b)=>a==b||MathF.Abs(a-b)<MathF.Max(1e-5f,MathF.Abs(a)*1e-5f);
    public static float LinearToDb(float linear)=>20*MathF.Log10(linear);
    public static float DbToLinear(float db)=>MathF.Pow(10,db/20);
    public static float DegToRad(float degrees)=>degrees*(MathF.PI/180);
    public static int CeilToInt(float value)=>(int)MathF.Ceiling(value);
    public static int FloorToInt(float value)=>(int)MathF.Floor(value);
}
