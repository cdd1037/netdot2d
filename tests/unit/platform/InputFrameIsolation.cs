using Godot;

internal static partial class UnitChecks
{
    private static void InputFrameIsolation()
    {
        var previous = Input.State;
        var input = TestActions();
        var probe = new Probe();
        var loop = new FrameLoop(60);
        input.Key(68, 68, true);
        loop.Tick(probe, input, 1d / 60);
        Check(probe.FixedDown == 1 && probe.ProcessDown == 1 && ReferenceEquals(previous, Input.State),
            "frame callbacks use and restore the supplied input state");

        ActionBinding[] bindings = [new(0, 10), new(0, 10, 1), new(1, 20, 1), new(2, 1)];
        var mixed = new ActionState([new("match", .5f, bindings), new("shift", .5f, [new(0, 10, 1)])]);
        bindings[0] = new(0, 50);
        mixed.Key(10, 20, true);
        Check(mixed.Edge("match", true) && !mixed.Edge("shift", true), "stable key map across binding edits");
        mixed.Enter(false);
        mixed.Leave();
        mixed.SetModifiers(1);
        mixed.Mouse(1, true);
        mixed.Key(10, 20, false);
        Check(mixed.Strength("match") == 1 && !mixed.Edge("match", false), "mouse keeps shared binding pressed");
        Check(mixed.Edge("shift", true) && mixed.Edge("shift", false), "modifier-only activation keeps both edges");
        mixed.Enter(true);
        Check(mixed.Edge("match", true), "physics keeps its own edge until a fixed step");
        mixed.Leave();
        mixed.Reset();
        Check(mixed.Edge("match", false), "focus reset releases a mixed binding");
        Console.WriteLine("PASS frame input isolation and indexed modifier, physical, logical and mouse actions");
    }
}
