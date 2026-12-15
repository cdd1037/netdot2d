namespace NetDot2D.Pack;

public static class PackResourcePath
{
    public static bool IsVideo(string path) =>
        Canonical(path) && path.EndsWith(".ogv", StringComparison.OrdinalIgnoreCase);

    public static bool IsTexture(string path) =>
        Canonical(path) && IsTextureExtension(Path.GetExtension(path.AsSpan()));

    public static bool IsTextureExtension(ReadOnlySpan<char> extension) =>
        extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".svg", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".webp", StringComparison.OrdinalIgnoreCase);

    public static bool IsAnimationLibrary(string path) =>
        Canonical(path) && (path.EndsWith(".tres", StringComparison.Ordinal) || path.EndsWith(".res", StringComparison.Ordinal));

    public static bool IsShader(string path) =>
        Canonical(path) && path.EndsWith(".gdshader", StringComparison.Ordinal);

    internal static bool Canonical(string path) =>
        path.StartsWith("res://", StringComparison.Ordinal) && IsRelative(path.AsSpan(6));

    // Archive keys and res:// paths both use nonempty, forward-slash-delimited segments.
    internal static bool IsRelative(ReadOnlySpan<char> path)
    {
        foreach (char c in path)
            if (c is '\\' or ':' || char.IsControl(c)) return false;
        foreach (var range in path.Split('/'))
        {
            var part = path[range];
            if (part.IsEmpty || part is "." or "..") return false;
        }
        return true;
    }
}
