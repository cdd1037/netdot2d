namespace Godot;

public sealed class PackedScene(Func<Node> instantiate) : Resource
{
    public Node Instantiate() => instantiate();
    public T Instantiate<T>() where T : Node => (T)Instantiate();
}
public static class ResourceLoader
{
    public static T? Load<T>(string path) where T : class => Load<T>(SceneTree.Active, path);
    internal static T? Load<T>(SceneTree? tree, string path) where T : class => TryName(path, out var name) ? tree?.GetResource(name) as T : null;
    public static bool Exists(string path) => TryName(path, out var name) && SceneTree.Active?.HasResource(name) == true;
    public static bool HasCached(string path) => GetCachedRef(path) is not null;
    public static Resource? GetCachedRef(string path) => TryName(path, out var name) ? SceneTree.Active?.CachedResource(name) : null;
    internal static string CanonicalName(string path)
    {
        if (!TryName(path, out var name)) throw new ArgumentException("expected canonical virtual or absolute local resource path", nameof(path));
        return name;
    }
    private static bool TryName(string path, out string name)
    {
        name = path;
        if (string.IsNullOrEmpty(path) || path.Contains('\0')) return false;
        if (path.StartsWith("res://", StringComparison.Ordinal) || path.StartsWith("user://", StringComparison.Ordinal))
        {
            return NetDot2D.Pack.PackResourcePath.IsRelative(path.AsSpan(path[0] == 'r' ? 6 : 7));
        }
        if (!Path.IsPathFullyQualified(path)) return false;
        try { name = Path.GetFullPath(path); return true; }
        catch (ArgumentException) { return false; }
    }
}
