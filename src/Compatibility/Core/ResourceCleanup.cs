using System.Runtime.ExceptionServices;

namespace NetDot2D;

// Carry the first error through a teardown traversal. Secondary exceptions
// remain available for diagnostics without replacing its original stack.
internal struct ResourceCleanup
{
    internal const string FailuresKey = "NetDot2D.CleanupFailures";
    private Exception? _first;

    internal void Attempt<T>(T target, Action<T> step)
    {
        try { step(target); }
        catch (Exception failure)
        {
            if (_first is null) _first = failure;
            else Record(_first, failure);
        }
    }

    internal readonly void ThrowIfFailed()
    {
        if (_first is not null) ExceptionDispatchInfo.Throw(_first);
    }

    internal static void RunAll(params Action[] steps)
    {
        var cleanup = new ResourceCleanup();
        foreach (var step in steps) cleanup.Attempt(step, static action => action());
        cleanup.ThrowIfFailed();
    }

    internal static void Dispose(IDisposable resource, Exception? primary)
    {
        if (primary is null)
        {
            resource.Dispose();
            return;
        }
        try { resource.Dispose(); }
        catch (Exception secondary) { Record(primary, secondary); }
    }

    internal static void Record(Exception primary, Exception secondary)
    {
        if (ReferenceEquals(primary, secondary)) return;
        if (primary.Data[FailuresKey] is not List<Exception> failures)
            primary.Data[FailuresKey] = failures = [];
        failures.Add(secondary);
    }
}
