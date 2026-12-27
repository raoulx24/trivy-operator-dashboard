using Microsoft.Extensions.Options;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Options;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions.Failures;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.EventPipeline.Services.WatchSessions.Failures;

// base delay 2 s, at most 60 s, 300 s for permanent failures; red after 5 failures or 300 s
public sealed class WatchRetryPolicyTests
{
    private readonly WatchRetryPolicy policy = new(
        Options.Create(
            new WatchersOptions
            {
                RetryBaseDelaySeconds = 2,
                RetryMaxDelaySeconds = 60,
                PermanentFailureRetrySeconds = 300,
                RedAfterConsecutiveFailures = 5,
                RedAfterSeconds = 300,
            }
        )
    );

    // between half of the step and the whole of it: never (almost) zero, never above the limit
    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(5, 32)]
    [InlineData(6, 60)]
    [InlineData(int.MaxValue, 60)]
    public void Delay_doubles_up_to_the_limit(int consecutiveFailures, int stepSeconds)
    {
        WatchFailure failure = Failure(WatchFailureCategory.Transport, consecutiveFailures);

        // the delay is random inside the limits
        for (int i = 0; i < 200; i++)
        {
            Assert.InRange(policy.GetDelay(failure).TotalSeconds, stepSeconds / 2.0, stepSeconds);
        }
    }

    [Fact]
    public void First_gone_lists_again_at_once_and_the_next_ones_wait()
    {
        Assert.Equal(TimeSpan.Zero, policy.GetDelay(Failure(WatchFailureCategory.Gone, 1)));
        Assert.InRange(policy.GetDelay(Failure(WatchFailureCategory.Gone, 2)).TotalSeconds, 2, 4);
    }

    [Theory]
    [InlineData(WatchFailureCategory.Forbidden)]
    [InlineData(WatchFailureCategory.NotFound)]
    public void Permanent_failures_are_retried_rarely(WatchFailureCategory category) =>
        Assert.Equal(TimeSpan.FromSeconds(300), policy.GetDelay(Failure(category, 1)));

    [Theory]
    [InlineData(WatchFailureCategory.Throttled, 90, 90)]
    [InlineData(WatchFailureCategory.Gone, 90, 90)]
    // the server's wait is the minimum, not a shortcut
    [InlineData(WatchFailureCategory.Forbidden, 10, 300)]
    public void Wait_asked_by_the_server_is_respected(WatchFailureCategory category, int asked, int expected) =>
        Assert.Equal(
            TimeSpan.FromSeconds(expected),
            policy.GetDelay(Failure(category, 1) with { RetryAfter = TimeSpan.FromSeconds(asked), })
        );

    [Theory]
    [InlineData(WatchFailureCategory.Forbidden, 1, 0, true)]
    [InlineData(WatchFailureCategory.NotFound, 1, 0, true)]
    // handled by the watcher itself, or asked by the server: not a problem to show
    [InlineData(WatchFailureCategory.Gone, 100, 1000, false)]
    [InlineData(WatchFailureCategory.Throttled, 100, 1000, false)]
    [InlineData(WatchFailureCategory.Transport, 4, 0, false)]
    [InlineData(WatchFailureCategory.Transport, 5, 0, true)]
    [InlineData(WatchFailureCategory.Unauthorized, 1, 301, true)]
    public void Watcher_turns_red(WatchFailureCategory category, int failures, int failingForSeconds, bool isRed) =>
        Assert.Equal(
            isRed,
            policy.IsRed(
                Failure(category, failures) with { FailingSince = DateTime.UtcNow.AddSeconds(-failingForSeconds), }
            )
        );

    [Fact]
    public void Watcher_without_a_failure_is_not_red() => Assert.False(policy.IsRed(null));

    private static WatchFailure Failure(WatchFailureCategory category, int consecutiveFailures) => new(
        category,
        WatchPhase.WatchStream,
        null,
        null,
        consecutiveFailures,
        DateTime.UtcNow,
        new InvalidOperationException()
    );
}