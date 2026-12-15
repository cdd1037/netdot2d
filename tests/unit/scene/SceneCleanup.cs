using Godot;
using NetDot2D;

internal static partial class UnitChecks
{
    private static void SceneCleanup()
    {
        var tree = new SceneTree(_ => null);
        var root = new Node();
        var first = new ExitLifecycleProbe();
        var failing = new ExitLifecycleProbe();
        root.AddChild(first);
        root.AddChild(failing);
        failing.AddToGroup("cleanup");
        try { tree.Start(first); throw new Exception("tree accepted a parented root"); }
        catch (InvalidOperationException) { }
        Check(tree.CurrentScene == null, "a rejected root must not fill the current scene slot");
        tree.Start(root);

        var primary = new InvalidOperationException("exit");
        var secondary = new IOException("detached");
        failing.AfterExit = () => throw primary;
        bool notified = false;
        failing.TreeExiting += () => notified = true;
        failing.TreeExited += () => throw secondary;
        try { root.RemoveChild(failing); throw new Exception("exit failure was swallowed"); }
        catch (InvalidOperationException error) when (error == primary)
        {
            Check(error.Data[ResourceCleanup.FailuresKey] is List<Exception> errors &&
                  errors.Count == 1 && errors[0] == secondary, "secondary errors are attached to the first");
        }
        Check(notified && !failing.IsInsideTree() && failing.GetParent() == null && !failing.IsFreed &&
              !tree.HasGroup("cleanup") && root.GetChildCount() == 1, "failed exit still detaches the branch");

        root.AddChild(failing);
        var queued = new Node();
        queued.QueueFree();
        var wait = first.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        var tween = tree.CreateTween();
        var timer = tree.CreateTimer(5);
        first.AfterExit = tree.Dispose;
        try { tree.Dispose(); throw new Exception("tree cleanup failure was swallowed"); }
        catch (InvalidOperationException error) when (error == primary) { }
        Check(tree.IsDisposed && SceneTree.Active is null && tree.CurrentScene is null &&
              tree.Root.IsFreed && root.IsFreed && first.IsFreed && failing.IsFreed &&
              queued.IsFreed && first.Exits == 1 && failing.Exits == 2 && !tree.HasGroup("cleanup"),
              "dispose finishes the whole tree after a script throws");
        Check(wait.IsCanceled && !tween.IsValid() && timer.Finished, "dispose cancels pending work");
        tree.Dispose();
        try { tree.Start(new Node()); throw new Exception("disposed tree accepted a scene"); }
        catch (ObjectDisposedException) { }

        using var other = new SceneTree(_ => null);
        var node = new Node();
        other.Start(node);
        node.TreeExited += node.Free;
        node.Free();
        Check(node.IsFreed && other.CurrentScene is null && other.Root.GetChildCount() == 0,
            "Free in TreeExited does not release a node twice");
        Console.WriteLine("PASS failed and reentrant exit callbacks preserve cleanup and the original exception");
    }
}
