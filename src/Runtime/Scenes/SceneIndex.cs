using Godot;

namespace NetDot2D.Runtime;

// Publish a complete snapshot before rebinding focus. Focus callbacks may query the
// current tree, and the old snapshot may still be in use by an input or render pass.
internal sealed class SceneIndex
{
    private readonly Dictionary<Viewport, List<Control>> _controls = [];
    private readonly List<SubViewport> _viewports = [];
    private readonly List<CanvasItem> _consumers = [];
    private Dictionary<Node2D, Parallax2D>? _parallax;
    private readonly Dictionary<Viewport, CanvasOrder> _paintOrder;

    internal static SceneIndex Empty { get; } = new();
    internal long Revision { get; } = -1;
    internal ReadOnlySpan<SubViewport> Viewports => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_viewports);
    internal ReadOnlySpan<CanvasItem> TextureConsumers => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_consumers);

    private SceneIndex() => _paintOrder = [];

    internal SceneIndex(SceneTree tree)
    {
        Revision = tree.Revision;
        foreach (var child in tree.Root.Children) Collect(child, null);
        _paintOrder = CanvasOrder.Build(tree.Root);
    }

    internal IReadOnlyList<Control> Controls(Viewport view) =>
        _controls.TryGetValue(view, out var controls) ? controls : [];

    internal CanvasItem[] DrawOrder(Viewport view) => _paintOrder.GetValueOrDefault(view)?.Resolve() ?? [];
    internal Parallax2D? Parallax(Node2D node) => _parallax?.GetValueOrDefault(node);

    private void Collect(Node node, Parallax2D? layer)
    {
        if (node is SubViewport viewport) _viewports.Add(viewport);
        if (node is Control control && control.ProspectiveViewport() is { } surface)
        {
            if (!_controls.TryGetValue(surface, out var controls)) _controls.Add(surface, controls = []);
            controls.Add(control);
        }
        if (node is CanvasItem item and (SubViewportContainer or TextureRect or Sprite2D or AnimatedSprite2D))
            _consumers.Add(item);

        // A non-2D parent ends the branch. A nested layer starts a new one.
        if (node is Node2D canvas)
        {
            if (canvas is Parallax2D own) layer = own;
            if (layer is not null && canvas is not BackBufferCopy) (_parallax ??= []).Add(canvas, layer);
        }
        else layer = null;
        foreach (var child in node.Children) Collect(child, layer);
    }
}
