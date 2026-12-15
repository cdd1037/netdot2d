using System.Diagnostics;
using Godot;

// A local comparison harness. The timings include only the indicated loop,
// excluding fixture construction and the preparation of each timer batch.
using var tree = new SceneTree(_ => null);
tree.Start(new Node());
var loop = new FrameLoop(60);
var idle = new ActionState([]);
Input.UseState(idle);

foreach (var count in new[] { 64, 4096 })
{
    var actions = new ActionState(Enumerable.Range(1, count)
        .Select(x => new InputAction("test" + x, .3f, [new(0, 10000 + x)])));
    Measure($"idle, {count} actions, 2000 frames", () =>
    {
        for (int n = 0; n < 2000; n++) loop.Tick(tree.Root, actions, 1d / 60);
    });
    Measure($"change one key, {count} actions, 2000 events", () =>
    {
        for (int n = 0; n < 2000; n++) actions.Key(10002, 0, n % 2 == 0);
    });
}

Measure("complete 16384 timers", () => loop.Tick(tree.Root, idle, 0), prepare: () =>
{
    for (int i = 0; i < 16384; i++) tree.CreateTimer(0);
});
Measure("check 100000 paths", () =>
{
    for (int i = 0; i < 100000; i++) ResourceLoader.HasCached("res://scenes/entry.tscn");
});

static void Measure(string name, Action action, Action? prepare = null)
{
    var times = new double[9];
    long bytes = 0;
    for (int i = 0; i < times.Length; i++)
    {
        prepare?.Invoke();
        var start = Stopwatch.GetTimestamp();
        long before = GC.GetAllocatedBytesForCurrentThread();
        action();
        bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
    Array.Sort(times);
    Console.WriteLine($"{name}: {times[times.Length / 2]:F3} ms median, {bytes} B on last iteration");
}
