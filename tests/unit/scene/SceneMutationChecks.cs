using Godot;

internal static partial class UnitChecks
{
    private static void SceneMutations()
    {
        using var tree = new SceneTree(_ => null);
        var branch = new Node { Name = "Branch" };
        var child = new Node { Name = "Child" };
        child.AddToGroup("members");
        branch.AddChild(child);
        tree.NodeAdded += Detach;
        void Detach(Node node)
        {
            if (node == branch) tree.Root.RemoveChild(node);
        }
        tree.Start(branch);
        Check(tree.CurrentScene is null && branch.Parent is null && !branch.IsInsideTree() &&
              !child.IsInsideTree() && !tree.HasGroup("members"), "removal in NodeAdded cancels descendant registration");
        tree.NodeAdded -= Detach;
        tree.Start(branch);
        Check(tree.GetNodeCountInGroup("members") == 1 && child.IsNodeReady(), "reattaching a cancelled branch");
        branch.Free();
        Check(tree.CurrentScene is null && !tree.HasGroup("members"), "freeing the current scene clears the tree slot");

        var detached = new Node();
        var part = new Node();
        var kept = new Node();
        var external = new Node();
        detached.AddChild(part);
        part.AddChild(kept);
        part.AddChild(external);
        part.Owner = external.Owner = detached;
        kept.Owner = part;
        detached.RemoveChild(part);
        Check(part.Owner is null && external.Owner is null && kept.Owner == part,
            "detaching outside a scene clears external owners only");
        detached.Free();
        try { detached.AddChild(new Node()); throw new Exception("freed parent accepted a child"); }
        catch (InvalidOperationException) { }

        var front = new Node();
        var back = new Node();
        part.AddChild(front, @internal: Node.InternalMode.Front);
        part.AddChild(back, @internal: Node.InternalMode.Back);
        var snapshot = part.GetChildren();
        Check(part.GetChildCount() == 2 && part.GetChildCount(true) == 4 &&
              part.GetChild(0) == kept && part.GetChild(-1) == external &&
              part.GetChild(0, true) == front && part.GetChild(-1, true) == back,
            "direct child queries honor internal boundaries");
        part.MoveChild(kept, 1);
        Check(snapshot[0] == kept && part.GetChild(0) == external, "enumeration uses a stable snapshot");
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1024; ++i)
        {
            part.MoveChild(kept, i % 2);
            Check(part.GetChildCount() == 2 && part.GetChild(i % 2) == kept, "child query after reordering");
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(allocated == 0, $"direct child queries after edits allocated {allocated} B");
        part.Free();
        Console.WriteLine("PASS reentrant branch removal, detached owners, child boundaries and stable snapshots");
    }
}
