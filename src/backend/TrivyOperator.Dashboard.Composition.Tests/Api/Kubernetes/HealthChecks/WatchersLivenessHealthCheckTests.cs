using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Api.Kubernetes.HealthChecks;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Options;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;

namespace TrivyOperator.Dashboard.Composition.Tests.Api.Kubernetes.HealthChecks;

// a watcher that says nothing for 670 seconds (the watch timeout of 500, plus 10%, plus two minutes) is stuck; it is
// started again a minute earlier, so the pod is restarted only when that did not help
public sealed class WatchersLivenessHealthCheckTests
{
    [Theory]
    [InlineData(WatcherStateStatus.Green, 800, HealthStatus.Unhealthy)]
    [InlineData(WatcherStateStatus.Green, 640, HealthStatus.Healthy)]
    // a restart does not bring the cluster back
    [InlineData(WatcherStateStatus.Red, 800, HealthStatus.Healthy)]
    [InlineData(WatcherStateStatus.Yellow, 800, HealthStatus.Healthy)]
    public async Task Only_a_stuck_watcher_restarts_the_app(
        WatcherStateStatus status,
        int secondsAgo,
        HealthStatus expected
    )
    {
        WatcherId active = Id("active");
        WatcherId other = Id("other");
        ICache<WatcherId, WatcherStateInfo> cache = Substitute.For<ICache<WatcherId, WatcherStateInfo>>();
        Dictionary<WatcherId, WatcherStateInfo> states = new()
        {
            [active] = new WatcherStateInfo(active, WatcherStateStatus.Green, null, DateTime.UtcNow, null),
            [other] = new WatcherStateInfo(other, status, null, DateTime.UtcNow.AddSeconds(-secondsAgo), null),
        };
        cache.GetEnumerator().Returns(_ => states.GetEnumerator());
        WatchersLivenessHealthCheck check = new(
            cache,
            Options.Create(new WatchersOptions { WatchTimeoutInSeconds = 500, }),
            NullLogger<WatchersLivenessHealthCheck>.Instance
        );

        HealthCheckResult result =
            await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(expected, result.Status);
    }

    private static WatcherId Id(string namespaceName) => new(
        typeof(VulnerabilityReport),
        new WatcherScope(new ContextName(), new NamespaceName(namespaceName))
    );
}