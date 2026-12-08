using System.Collections.Concurrent;

namespace NetDot2D.Runtime;

/// <summary>Run captured .NET continuations on the SDL/scene owner thread.</summary>
internal sealed class FrameContext:SynchronizationContext,IDisposable
{
    private readonly int _thread=Environment.CurrentManagedThreadId;
    private readonly SynchronizationContext? _previous=Current;
    private readonly ConcurrentQueue<(SendOrPostCallback Callback,object? State)> _queue=new();
    private readonly object _gate=new();
    private bool _closed;
    public FrameContext()=>SetSynchronizationContext(this);
    public override SynchronizationContext CreateCopy()=>this;
    public override void Post(SendOrPostCallback callback,object? state)
    {
        lock(_gate){if(!_closed)_queue.Enqueue((callback,state));}
    }
    public override void Send(SendOrPostCallback callback,object? state)
    {
        if(Environment.CurrentManagedThreadId!=_thread)
            throw new NotSupportedException("use Post or await when crossing to the player thread");
        callback(state);
    }
    public void Drain()
    {
        if(Environment.CurrentManagedThreadId!=_thread)throw new InvalidOperationException("frame context is game-thread owned");
        // Use one bounded snapshot. Work posted by a callback can run at the next pump,
        // so a loop awaiting Task.Yield cannot starve SDL input and rendering.
        int count=Math.Min(_queue.Count,1024);
        for(int i=0;i<count&&_queue.TryDequeue(out var entry);i++)entry.Callback(entry.State);
    }
    public void Dispose()
    {
        lock(_gate){_closed=true;_queue.Clear();}
        SetSynchronizationContext(_previous);
    }
}
