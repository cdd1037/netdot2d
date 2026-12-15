using Godot;

internal static partial class UnitChecks
{
    private static void TabPageSnapshots()
    {
        using var scene = new SceneTree(_ => null);
        var tabs = new TabContainer();
        scene.Start(tabs);
        var a = new Control { Name = "A" };
        var b = new Control { Name = "B" };
        var c = new Control { Name = "C" };
        tabs.AddChild(a);
        tabs.AddChild(b);
        tabs.AddChild(c);
        tabs.AddChild(new Control(), @internal: Node.InternalMode.Back);
        tabs.SetTabTitle(1, "Second");
        Check(tabs.GetTabCount() == 3 && tabs.GetTabTitle(1) == "Second", "internal children are not pages");
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1024; i++)
            Check(tabs.GetTabControl(1) == b && tabs.GetTabTitle(1) == "Second" && tabs.CurrentTab == 0,
                "cached tab lookup");
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes == 0, $"tab queries allocated {bytes} B");
        var changes = new List<long>();
        tabs.TabSelected += index => { if (index == 1) tabs.CurrentTab = 2; };
        tabs.TabChanged += changes.Add;
        tabs.CurrentTab = 1;
        Check(changes.SequenceEqual([2L]) && c.Visible && !a.Visible && !b.Visible,
            "a reentrant selection does not emit a stale TabChanged");
        tabs.MoveChild(c, 0);
        Check(tabs.CurrentTab == 0 && tabs.GetTabTitle(2) == "Second", "reordering keeps selection identity");
        tabs.RemoveChild(b);
        tabs.AddChild(b);
        Check(tabs.GetTabTitle(2) == "B", "removing a page clears its metadata");
        Console.WriteLine("PASS cached public tab pages, reentrant selection and metadata cleanup");
    }
}
