namespace Godot;

public sealed partial class SceneTree
{
    private readonly Func<string, PackedScene?> _loader;
    private readonly Func<string, Texture2D?>? _loadTexture;
    private readonly Func<string, Shader?>? _loadShader;

    internal PackedScene? GetScene(string path) => _loader(path);
    public Font? ProjectFont { get; private set; }
    internal Func<Font>? GetEngineDefaultFont { get; set; }
    public Theme? ProjectTheme { get; set; }
    private Font? _projectFontResource, _projectFontBase;
    public void BindProjectFont(Font font, Font resource)
    {
        ProjectFont = font; _projectFontResource = resource; _projectFontBase = resource is FontVariation wrapper ? wrapper.BaseFont : resource;
    }
    private readonly Dictionary<string, WeakReference<Resource>> _namedResources = new(StringComparer.Ordinal);
    internal Resource? CachedResource(string path)
    {
        if (!_namedResources.TryGetValue(path, out var reference)) return null;
        if (reference.TryGetTarget(out var item) && GodotObject.IsInstanceValid(item)) return item;
        _namedResources.Remove(path); return null;
    }
    internal void InvalidateCachedResource(string path)
    {
        CachedResource(path)?.Relinquish(path);
        _namedResources.Remove(path);
    }
    internal void ForgetResource(string path, Resource item)
    {
        if (CachedResource(path) == item) _namedResources.Remove(path);
    }
    internal void RememberResource(string path, Resource item, bool replace)
    {
        if (_namedResources.ContainsKey(path))
        {
            var previous = CachedResource(path);
            if (replace || previous is null)
            {
                if (previous != item) previous?.Relinquish(path);
                _namedResources[path] = new(item);
            }
            return;
        }
        if (_namedResources.Count >= 4096)
            foreach (var key in _namedResources.Where(p => !p.Value.TryGetTarget(out var old) || !GodotObject.IsInstanceValid(old)).Select(p => p.Key).ToArray())
                _namedResources.Remove(key);
        if (_namedResources.Count >= 4096)
        {
            if (replace) throw new InvalidOperationException("managed resource path count exceeds profile limit");
            return;
        }
        _namedResources[path] = new(item);
    }
    internal Func<string, VideoStream?>? ResolveVideoStream { get; set; }
    public Func<string, AnimationLibrary?>? ResolveAnimationLibrary { get; set; }
    internal Func<string, bool, bool>? MountAssetPack { get; set; }
    public Func<string, bool>? IsPackResource { get; set; }
    internal bool HasResource(string path)
    {
        if (CachedResource(path) is not null || _projectFontResource?.ResourcePath == path || _projectFontBase?.ResourcePath == path) return true;
        return IsPackResource?.Invoke(path) ?? ResolveResource(path) is not null;
    }
    internal Resource? GetResource(string path)
    {
        if (CachedResource(path) is { } cached) return cached;
        var item = ResolveResource(path);
        if (!GodotObject.IsInstanceValid(item)) return null;
        if (item!.ResourcePath.Length == 0) item.ResourcePath = path;
        RememberResource(path, item, replace: false); return item;
    }
    private Resource? ResolveResource(string path)
    {
        if (_projectFontResource is { } font && font.ResourcePath == path) return font;
        if (_projectFontBase is { } baseFont && baseFont.ResourcePath == path) return baseFont;
        return (Resource?)GetScene(path) ?? (Resource?)_loadTexture?.Invoke(path) ?? (Resource?)_loadShader?.Invoke(path) ?? (Resource?)ResolveAnimationLibrary?.Invoke(path) ?? ResolveVideoStream?.Invoke(path);
    }
}
