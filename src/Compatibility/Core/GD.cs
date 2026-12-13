namespace Godot;

public static class GD
{
    public static void Print(string message)=>Console.WriteLine(message);
    public static void PrintErr(params object?[] values)=>Console.Error.WriteLine(string.Concat(values));
    public static void PushWarning(string message)=>Console.Error.WriteLine("WARNING: "+message);
    public static void PushError(string message)=>Console.Error.WriteLine(message);
    public static T? Load<T>(string path) where T:class=>ResourceLoader.Load<T>(path);
    public static WeakRef? WeakRef(GodotObject? item)=>GodotObject.WeakRef(item);
    public static double RandRange(double from,double to)=>from+(to-from)*Random.Shared.NextDouble();
    public static float Randf()=>Random.Shared.NextSingle();
}
