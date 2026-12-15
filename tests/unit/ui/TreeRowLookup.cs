using Godot;

internal static partial class UnitChecks
{
    private static void TreeRowLookup()
    {
        using var scene = new SceneTree(_ => null);
        var tree = new Tree { Size = new(200, 120), HideRoot = true, Columns = 3, SelectMode = Tree.SelectModeEnum.Multi };
        scene.Start(tree);
        var root = tree.CreateItem();
        var parent = root.CreateChild();
        var child = parent.CreateChild();
        var last = root.CreateChild();
        child.Select(1);
        last.Select(2);
        var area = tree.GetItemAreaRect(child);
        Check(area.HasArea() && tree.GetNextSelected(null) == child && tree.GetNextSelected(child) == last,
            "depth-first selected cells");
        parent.Collapsed = true;
        Check(tree.GetItemAreaRect(child) == default && tree.GetItemAreaRect(last).Position == area.Position,
            "collapsed items cannot reuse the next row's slot");
        parent.Collapsed = false;
        parent.Visible = false;
        Check(tree.GetItemAreaRect(child) == default, "row hidden by parent");
        parent.Visible = true;
        last.MoveBefore(parent);
        Check(tree.GetItemAreaRect(child).Position.Y > area.Position.Y && tree.GetNextSelected(null) == last,
            "sibling move updates row and selection order");
        last.SetSelectable(2, false);
        Check(tree.GetNextSelected(null) == child, "a non-selectable cell is not reported as selected");
        tree.Clear();
        root = tree.CreateItem();
        for (int i = 0; i < 10000; i++) last = root.CreateChild();
        last.Select(0);
        var final = tree.GetItemAreaRect(last);
        Check(final.HasArea() && tree.GetItemAreaRect(child) == default, "cleared items cannot alias the new generation");
        tree.GetNextSelected(null);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1024; i++)
            Check(tree.GetItemAreaRect(last) == final, "cached row area");
        Check(tree.GetNextSelected(null) == last, "selection at the end of a large tree");
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes == 0, $"row and selection lookups allocated {bytes} bytes");
        Console.WriteLine("PASS tree row indices, invalidation and allocation-free area and selection queries");
    }
}
