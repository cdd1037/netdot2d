using Godot;

internal static partial class UnitChecks
{
    private static void ScheduledCallbacks()
    {
        using var tree = new SceneTree(_ => null);
        var log = new List<int>();
        tree.CreateTimer(0).Timeout += () =>
        {
            log.Add(1);
            tree.CreateTimer(0).Timeout += () => log.Add(4);
            tree.CreateTween().TweenCallback(Callable.From(() =>
            {
                log.Add(3);
                tree.CreateTween().TweenCallback(Callable.From(() => log.Add(5)));
            }));
        };
        tree.CreateTimer(0, processInPhysics: true).Timeout += () => log.Add(6);
        tree.CreateTimer(0).Timeout += () => log.Add(2);
        tree.AdvanceScheduled(0, 0, false);
        Check(log.SequenceEqual([1, 2, 3]), "new scheduled work starts at its next phase boundary");
        tree.AdvanceScheduled(0, 0, false);
        tree.AdvanceScheduled(0, 0, true);
        Check(log.SequenceEqual([1, 2, 3, 4, 5, 6]), "compaction preserves order across phases");

        var failure = new InvalidOperationException("timeout callback");
        tree.CreateTimer(0).Timeout += () => throw failure;
        tree.CreateTimer(0).Timeout += () => log.Add(7);
        try { tree.AdvanceScheduled(0, 0, false); throw new Exception("missing timer failure"); }
        catch (InvalidOperationException e) when (e == failure) { }
        tree.AdvanceScheduled(0, 0, false);
        Check(log.Count == 7 && log[^1] == 7, "failed callback is not emitted twice and pending work survives");

        int fired = 0;
        Action fire = () => fired++;
        for (int i = 0; i < 16384; i++) tree.CreateTimer(0).Timeout += fire;
        long start = GC.GetAllocatedBytesForCurrentThread();
        tree.AdvanceScheduled(0, 0, false);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(fired == 16384 && bytes == 0, $"mass timer completion allocated {bytes} B");
        tree.CreateTimer(0).Timeout += tree.Dispose;
        tree.CreateTimer(0).Timeout += fire;
        tree.AdvanceScheduled(0, 0, false);
        Check(tree.IsDisposed && fired == 16384, "disposing in a timeout ends the pass");
        Console.WriteLine("PASS stable timer and tween callbacks, exceptional completion and allocation-free batches");
    }
}
