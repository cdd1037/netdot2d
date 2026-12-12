using Godot;

internal static partial class UnitChecks
{
    private class RawInputNode:Node
    {
        public override void _Input(InputEvent input){}
    }

    private sealed class MixedInputNode:RawInputNode
    {
        public override void _UnhandledKeyInput(InputEvent input){}
    }

    private static void SceneInputSubscriptions()
    {
        using var tree=new SceneTree(_=>null);
        var scene=new Node();
        var ordinary=new Node();
        var raw=new RawInputNode();
        var mixed=new MixedInputNode();
        scene.AddChild(ordinary);scene.AddChild(raw);scene.AddChild(mixed);tree.Start(scene);
        Check(!ordinary.IsProcessingInput()&&!ordinary.IsProcessingUnhandledInput()&&
            raw.IsProcessingInput()&&!raw.IsProcessingShortcutInput()&&mixed.IsProcessingUnhandledKeyInput(),
            "only the overridden input phases are enabled by default");
        var rawSnapshot=tree.InputUpdates.Snapshot(InputWork.Raw);
        Check(rawSnapshot.Select(x=>x.Node).SequenceEqual([mixed,raw])&&
            tree.InputUpdates.Snapshot(InputWork.UnhandledKey).Single().Node==mixed&&
            tree.InputUpdates.Snapshot(InputWork.Shortcut).Length==0,
            "snapshots contain only callbacks for that phase in reverse tree order");
        Check(ReferenceEquals(tree.InputUpdates.Snapshot(InputWork.Raw),rawSnapshot),"stable dispatch does not rebuild its snapshot");
        raw.SetProcessInput(false);
        Check((rawSnapshot[1].Work&InputWork.Raw)==0&&tree.InputUpdates.Snapshot(InputWork.Raw).Length==1,
            "a callback disabled mid-dispatch can be skipped in the old snapshot");
        raw.SetProcessInput(true);
        Check((rawSnapshot[1].Work&InputWork.Raw)==0,"a new attachment to a phase cannot revive the old removed registration");
        scene.MoveChild(raw,-1);
        Check(tree.InputUpdates.Snapshot(InputWork.Raw).Select(x=>x.Node).SequenceEqual([raw,mixed]),
            "moving a sibling changes input order without rebuilding the scene render caches");
        mixed.Reparent(raw);
        Check(tree.InputUpdates.Snapshot(InputWork.Raw).Select(x=>x.Node).SequenceEqual([mixed,raw]),"reparenting keeps input membership and order");
        mixed.Free();
        Check(tree.InputUpdates.Snapshot(InputWork.UnhandledKey).Length==0,"freeing removes the remaining specialized callback");
        ordinary.SetProcessShortcutInput(true);
        Check(tree.InputUpdates.Snapshot(InputWork.Shortcut).Single().Node==ordinary,"explicitly enabled callbacks are still honored");
        Console.WriteLine("PASS input phase subscription, stable snapshots and ordered changes during dispatch");
    }
}
