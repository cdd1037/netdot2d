namespace Godot;

/// <summary>Numeric diagnostic counters evaluated on demand on the scene thread.</summary>
public static class Performance
{
    private static readonly Dictionary<string,Callable> Monitors=new(StringComparer.Ordinal);

    public static bool HasCustomMonitor(StringName id)=>Monitors.ContainsKey(id.Value);

    public static void AddCustomMonitor(StringName id,Callable callable)
    {
        if(string.IsNullOrEmpty(id.Value)||callable.Function is null||!Monitors.TryAdd(id.Value,callable))
            throw new ArgumentException("Expected unique monitor name and a value-returning callable",nameof(id));
    }

    public static void RemoveCustomMonitor(StringName id)=>Monitors.Remove(id.Value);
    public static Variant GetCustomMonitor(StringName id)=>Monitors.TryGetValue(id.Value,out var monitor)?monitor.Call():default;
}
