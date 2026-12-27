using Microsoft.Extensions.Time.Testing;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

// the clock of a background loop: a test moves the time, and the loop runs once for each wait that ends
internal sealed class LoopClock() : FakeTimeProvider(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero))
{
    // only for a loop that never comes back: the test fails instead of hanging
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim waiting = new(0);

    // the time that the loop waits for
    public TimeSpan LastDelay { get; private set; }

    public Timestamp Now => new(GetUtcNow().UtcDateTime);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ITimer timer = base.CreateTimer(callback, state, dueTime, period);
        LastDelay = dueTime;
        waiting.Release();

        return timer;
    }

    // until the loop waits
    public async Task UntilWaiting()
    {
        if (!await waiting.WaitAsync(Limit))
        {
            throw new TimeoutException("The loop does not wait.");
        }
    }

    // one step: the time that the loop waits for passes, until the loop waits again
    public async Task Step()
    {
        Advance(LastDelay);
        await UntilWaiting();
    }
}