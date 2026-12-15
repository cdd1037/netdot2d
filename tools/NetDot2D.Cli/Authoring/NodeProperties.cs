namespace NetDot2D.Cli.Authoring;

// Consume properties from a private copy. Script exports see what the built-in
// node did not handle, and any remaining key is reported at its source location.
internal sealed class NodeProperties(AuthoredNode node)
{
    internal Dictionary<string, AuthoredValue> Remaining { get; } = new(node.Properties, StringComparer.Ordinal);

    internal AuthoredValue? Pop(string key) => Remaining.Remove(key, out var raw) ? raw : null;
    internal Value? Read(string key) => Pop(key)?.Value;
    internal double Number(string key, double fallback = 0) => Read(key)?.Number() ?? fallback;
    internal float Float(string key, float fallback = 0) => Read(key)?.Float() ?? fallback;
    internal bool Bool(string key, bool fallback = false) => Read(key)?.Bool() ?? fallback;
    internal string Text(string key, string fallback = "") => Read(key)?.Text() ?? fallback;

    internal int Int(string key, int fallback = 0, int min = int.MinValue, int max = int.MaxValue)
    {
        if (Read(key) is not { } raw) return fallback;
        int value = raw.Int();
        if (value < min || value > max) throw raw.Error($"{node.Name}: invalid {key} value {value}");
        return value;
    }

    internal float[] Vector(string key, float x = 0, float y = 0)
    {
        if (Read(key) is not { } raw) return [x, y];
        var args = raw.AsCall("Vector2", 2).Args;
        return [args[0].Float(), args[1].Float()];
    }
}
