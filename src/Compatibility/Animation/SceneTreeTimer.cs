namespace Godot;

internal sealed class SignalWaiters
{
    private List<TaskCompletionSource>? _pending;
    internal Task Wait(bool active)
    {
        var wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (active) (_pending ??= []).Add(wait);
        return wait.Task;
    }
    // An interrupted signal source never emits its success signal. Drop the
    // subscriptions without resuming game code that is awaiting that signal.
    internal void Clear() => _pending = null;
    internal void Emit()
    {
        var ready = _pending; _pending = null;
        if (ready is not null) foreach (var wait in ready) wait.TrySetResult();
    }
}
public sealed class SceneTreeTimer : GodotObject
{
    public static class SignalName { public const string Timeout = "timeout"; }
    private SignalWaiters? _waiters;
    internal bool Finished { get; private set; }
    internal Task WaitTimeout() => (_waiters ??= new()).Wait(!Finished);
    internal void Discard() { Finished = true; _waiters?.Clear(); }
    internal SceneTreeTimer(double time, bool physics, bool processAlways, bool ignoreTimeScale)
    { TimeLeft = time; Physics = physics; ProcessAlways = processAlways; IgnoreTimeScale = ignoreTimeScale; }
    internal bool IgnoreTimeScale { get; }
    internal bool ProcessAlways { get; }
    internal bool Physics { get; }
    public double TimeLeft { get; set; }
    public event Action? Timeout;
    internal void Advance(double delta)
    {
        TimeLeft -= delta;
        if (TimeLeft > 0 || Finished) return;
        Finished = true;
        try { Timeout?.Invoke(); }
        finally { _waiters?.Emit(); }
    }
}
