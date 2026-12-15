using NetDot2D;

internal static class CleanupCheck
{
    internal static void Run()
    {
        var primary = new InvalidDataException("invalid shader");
        var cleanup = new IOException("graphics cleanup failed");
        var resource = new Probe(cleanup);
        try
        {
            try { throw primary; }
            catch (Exception failure) { ResourceCleanup.Dispose(resource, failure); throw; }
        }
        catch (Exception failure) when (ReferenceEquals(failure, primary))
        {
            if (resource.Calls != 1 || failure.Data[ResourceCleanup.FailuresKey] is not List<Exception> { Count: 1 } failures ||
               !ReferenceEquals(failures[0], cleanup))
                throw new InvalidOperationException("cleanup diagnostic missing");
        }

        try
        {
            ResourceCleanup.Dispose(resource, null);
            throw new InvalidOperationException("standalone cleanup error was swallowed");
        }
        catch (IOException failure) when (ReferenceEquals(failure, cleanup)) { }
        var trace = new List<int>();
        try
        {
            ResourceCleanup.RunAll(
                () => { trace.Add(1); throw cleanup; },
                () => { trace.Add(2); throw primary; },
                () => trace.Add(3));
            throw new InvalidOperationException("first cleanup exception was swallowed");
        }
        catch (IOException failure) when (ReferenceEquals(failure, cleanup))
        {
            if (!trace.SequenceEqual([1, 2, 3]) ||
                failure.Data[ResourceCleanup.FailuresKey] is not List<Exception> secondary || secondary.Single() != primary)
                throw new InvalidOperationException("cleanup did not finish all stages");
        }
        Console.WriteLine("PASS cleanup preserves the original error and keeps secondary diagnostics");
    }

    private sealed class Probe(Exception failure) : IDisposable
    {
        internal int Calls { get; private set; }
        public void Dispose() { Calls++; throw failure; }
    }
}
