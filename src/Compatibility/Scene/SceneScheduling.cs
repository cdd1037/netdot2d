namespace Godot;

public sealed partial class SceneTree
{
    private readonly List<Tween> _tweens = [];
    private readonly List<SceneTreeTimer> _timers = [];

    public Tween CreateTween()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        var tween = new Tween();
        _tweens.Add(tween);
        return tween;
    }

    public SceneTreeTimer CreateTimer(double timeSec, bool processAlways = true, bool processInPhysics = false, bool ignoreTimeScale = false)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (!double.IsFinite(timeSec) || timeSec < 0) throw new ArgumentOutOfRangeException(nameof(timeSec));
        var timer = new SceneTreeTimer(timeSec, processInPhysics, processAlways, ignoreTimeScale);
        _timers.Add(timer);
        return timer;
    }

    internal void AdvanceScheduled(double delta, double rawDelta, bool physics)
    {
        // Each phase snapshots its own count. New timers wait for a future pass,
        // while a tween created by a timeout is eligible in the ensuing tween pass.
        // Compact once per list, including when a completion callback throws.
        try
        {
            int count = _timers.Count;
            for (int i = 0; i < count && !IsDisposed; i++)
            {
                var timer = _timers[i];
                if (timer.Physics == physics && (!Paused || timer.ProcessAlways))
                    timer.Advance(timer.IgnoreTimeScale ? rawDelta : delta);
            }
        }
        finally
        {
            _timers.RemoveAll(static timer => timer.Finished);
        }

        var mode = physics ? Tween.TweenProcessMode.Physics : Tween.TweenProcessMode.Idle;
        try
        {
            int count = _tweens.Count;
            for (int i = 0; i < count && !IsDisposed; i++)
            {
                var tween = _tweens[i];
                if (tween.ProcessMode == mode) tween.Advance(delta, this);
            }
        }
        finally
        {
            _tweens.RemoveAll(static tween => !tween.IsValid());
        }
    }

    private void ClearScheduled()
    {
        foreach (var tween in _tweens) tween.Kill();
        foreach (var timer in _timers) timer.Discard();
        _tweens.Clear();
        _timers.Clear();
    }

    private readonly HashSet<TaskCompletionSource> _frameWaiters = [];
    private readonly List<TaskCompletionSource> _postDrawWaiters = [];
    internal bool HasPostDrawWaiters => _postDrawWaiters.Count != 0;
    internal Task WaitPostDraw()
    {
        if (IsDisposed) return Task.FromCanceled(new CancellationToken(true));
        var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _postDrawWaiters.Add(waiter); return waiter.Task;
    }
    internal void EmitPostDraw()
    {
        // Complete a snapshot so a continuation waiting for another draw never consumes this one twice.
        if (_postDrawWaiters.Count == 0) return;
        var ready = _postDrawWaiters.ToArray(); _postDrawWaiters.Clear();
        foreach (var waiter in ready) waiter.TrySetResult();
    }
    internal void EmitFrame(bool physics)
    {
        if (physics) PhysicsFrame?.Invoke(); else ProcessFrame?.Invoke();
    }
    internal Task WaitFrame(string signal)
    {
        if (IsDisposed) return Task.FromCanceled(new CancellationToken(true));
        bool physics = signal == SignalName.PhysicsFrame;
        if (!physics && signal != SignalName.ProcessFrame) throw new NotSupportedException($"scene signal {signal}");
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _frameWaiters.Add(result);
        void Resume()
        {
            if (physics) PhysicsFrame -= Resume; else ProcessFrame -= Resume;
            _frameWaiters.Remove(result); result.TrySetResult();
        }
        if (physics) PhysicsFrame += Resume; else ProcessFrame += Resume;
        return result.Task;
    }
}
