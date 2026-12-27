namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

// stands in for the wait of a background loop: a test runs the loop step by step, without waiting for time to pass
internal sealed class LoopGate
{
    // only for a loop that never comes back: the test fails instead of hanging
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim waiting = new(0);
    private TaskCompletionSource<bool> next = NewSignal();

    // called by the loop
    public async Task<bool> Wait(CancellationToken ctx)
    {
        Task<bool> signal = next.Task;
        waiting.Release();

        return await signal.WaitAsync(ctx);
    }

    // until the loop waits
    public async Task UntilWaiting()
    {
        if (!await waiting.WaitAsync(Limit))
        {
            throw new TimeoutException("The loop does not wait.");
        }
    }

    // one step: the wait of the loop ends with the given result, until the loop waits again
    public async Task Step(bool result = false)
    {
        TaskCompletionSource<bool> current = next;
        next = NewSignal();
        current.SetResult(result);
        await UntilWaiting();
    }

    private static TaskCompletionSource<bool> NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}