using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private string? ReadCanvasTexture(AuthoredValue? reference, out AuthoredNode? viewport)
    {
        viewport = null;
        if (reference is not { Value.Data: not null }) return null;
        Section resource;
        if (reference.Value.Data is Call { Name: "ExtResource" })
        {
            var path = External(reference);
            if (!path.EndsWith(".tres", StringComparison.OrdinalIgnoreCase)) return Texture(path);
            var (body, _, type) = ReadTextResource(path, reference.Value);
            if (type != "ViewportTexture")
                throw reference.Value.Error($"expected a ViewportTexture resource, got {type}");
            resource = body;
        }
        else (resource, _) = Resource(reference, "ViewportTexture");
        if (resource.Properties.GetValueOrDefault("resource_local_to_scene") is { } local && !local.Bool())
            throw local.Error("ViewportTexture must be local to its scene");
        foreach (var (key, value) in resource.Properties)
            if (key is not ("resource_local_to_scene" or "resource_name" or "viewport_path"))
                throw value.Error($"unsupported ViewportTexture property {key}");
        var at = resource.Properties.GetValueOrDefault("viewport_path")
            ?? throw reference.Value.Error("ViewportTexture requires viewport_path");
        var pathValue = at.AsCall("NodePath", 1).Args[0];
        string target = pathValue.Text();
        if (target.Length == 0 || target != "." &&
            target.Split('/').Any(part => part is "" or "." or ".." || part.Contains(':') || part.StartsWith('%')))
            throw pathValue.Error("ViewportTexture requires a node path relative to its scene root");
        var root = reference.SceneRoot ?? throw reference.Value.Error("ViewportTexture requires a scene root");
        viewport = root.Find(target, pathValue);
        if (viewport.Kind != "SubViewport")
            throw pathValue.Error($"ViewportTexture target is not a SubViewport: {target}");
        return null;
    }

    private static SubViewportRecord ReadSubViewport(Value? size, bool transparent, int mode, bool disableInput, string location)
    {
        var dimensions = size?.AsCall("Vector2i", 2).Args;
        int width = dimensions?[0].Int() ?? 512, height = dimensions?[1].Int() ?? 512;
        if (width is <2 or >4096 || height is <2 or >4096)
            throw new InvalidDataException($"{location}: SubViewport size must be 2–4096 pixels per axis");
        if (mode is <0 or >4)
            throw new InvalidDataException($"{location}: invalid SubViewport render_target_update_mode {mode}");
        return new(width, height, transparent, mode, disableInput);
    }

    private static SubViewportContainerRecord ReadViewportDisplay(AuthoredNode node, bool stretch, int shrink, string location)
    {
        if (shrink < 1)
            throw new InvalidDataException($"{location}: SubViewportContainer stretch_shrink must be positive");
        if (node.Children.Where(child => child.Kind == "SubViewport").Skip(1).Any())
            throw new InvalidDataException($"{location}: only one SubViewport per container is supported");
        return new(stretch, shrink);
    }
}
