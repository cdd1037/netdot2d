using Godot;
using NetDot2D.Runtime;

internal static partial class UnitChecks
{
    private static void SceneIndexSnapshot()
    {
        using var tree = new SceneTree(_ => null);
        var outer = new Parallax2D();
        var inner = new Parallax2D();
        var first = new Sprite2D();
        var second = new Sprite2D();
        var boundary = new Node();
        var global = new TextureRect();
        var layer = new CanvasLayer { Layer = -8 };
        var viewport = new SubViewport();
        var local = new Control();
        var copy = new BackBufferCopy();
        var afterCopy = new Node2D();
        tree.Start(outer);
        outer.AddChild(first);
        outer.AddChild(inner);
        inner.AddChild(second);
        inner.AddChild(copy);
        copy.AddChild(afterCopy);
        inner.AddChild(boundary);
        boundary.AddChild(layer);
        layer.AddChild(global);
        boundary.AddChild(viewport);
        viewport.AddChild(local);

        var snapshot = new SceneIndex(tree);
        Check(snapshot.Revision == tree.Revision && snapshot.Viewports is [var found] && found == viewport,
            "viewports captured at the tree revision");
        Check(snapshot.Parallax(first) == outer && snapshot.Parallax(second) == inner &&
              snapshot.Parallax(copy) is null && snapshot.Parallax(afterCopy) == inner,
            "nearest parallax layer and non-drawing buffer copy");
        Check(snapshot.Controls(tree.Root).SequenceEqual([global]) && snapshot.Controls(viewport).SequenceEqual([local]),
            "focus order partitioned by surface");
        Check(snapshot.TextureConsumers.SequenceEqual([first, second, global]),
            "viewport texture consumers remain in scene order");
        Check(snapshot.DrawOrder(viewport).SequenceEqual([local]) && snapshot.DrawOrder(tree.Root)[0] == global &&
              CanvasOrder.LayerOf(global) == -8, "picking and rendering inherit the same layer");

        first.Reparent(boundary);
        local.Reparent(outer);
        layer.Layer = 6;
        var changed = new SceneIndex(tree);
        Check(snapshot.Parallax(first) == outer && changed.Parallax(first) is null &&
              changed.Revision != snapshot.Revision, "non-2D parent breaks parallax without mutating the old snapshot");
        Check(changed.Controls(viewport).Count == 0 && changed.Controls(tree.Root).SequenceEqual([global, local]) &&
              changed.DrawOrder(tree.Root)[^1] == global, "layer and viewport changes rebuild input and paint order");
        Console.WriteLine("PASS scene index snapshots, viewport and layer boundaries and nested parallax");
    }
}
