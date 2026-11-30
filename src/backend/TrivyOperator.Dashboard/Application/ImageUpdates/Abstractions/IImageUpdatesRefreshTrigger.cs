namespace TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;

// lets the API wake up the hosted service and force a recheck of all images, ignoring their TTLs
public interface IImageUpdatesRefreshTrigger
{
    void RequestRebuild();

    // waits until either the timeout elapses or a rebuild is requested
    // returns true if a rebuild was requested (and consumes the request)
    Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ctx = default);
}
