namespace TrivyOperator.Dashboard.Application.Shared.Triggers;

// wakes up a timed hosted service and asks it for a rebuild (e.g. from the API)
// a single pending request is enough - multiple requests before the next wait collapse into one
public abstract class RefreshTrigger : IDisposable
{
    private readonly SemaphoreSlim signal = new(0, 1);

    public void Dispose()
    {
        signal.Dispose();
        GC.SuppressFinalize(this);
    }

    public void RequestRebuild()
    {
        try
        {
            signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // already requested
        }
    }

    // waits until either the timeout elapses or a rebuild is requested
    // returns true if a rebuild was requested (and consumes the request)
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ctx = default) => signal.WaitAsync(timeout, ctx);
}
