namespace NetDot2D.Runtime;

internal static class ResourceCleanup
{
    internal const string FailuresKey="NetDot2D.CleanupFailures";

    internal static void Dispose(IDisposable resource,Exception? primary)
    {
        if(primary is null)
        {
            resource.Dispose();
            return;
        }
        try { resource.Dispose(); }
        catch(Exception secondary)
        {
            if(ReferenceEquals(primary,secondary))return;
            if(primary.Data[FailuresKey] is not List<Exception> failures)
                primary.Data[FailuresKey]=failures=[];
            failures.Add(secondary);
        }
    }
}
