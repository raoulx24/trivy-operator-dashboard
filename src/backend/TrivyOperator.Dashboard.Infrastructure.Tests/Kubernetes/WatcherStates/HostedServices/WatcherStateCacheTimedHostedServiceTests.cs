using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherRegistries.Abstractions;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Options;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.WatcherStates.HostedServices;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Factories;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ClusterComplianceReports;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.VulnerabilityReports.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.WatcherStates.HostedServices;

// a watcher that says nothing for 610 seconds (the watch timeout of 500, plus 10%, plus a minute) is started again
public sealed class WatcherStateCacheTimedHostedServiceTests
{
    private readonly ICache<WatcherId, WatcherStateInfo> cache =
        Substitute.For<ICache<WatcherId, WatcherStateInfo>>();

    private readonly TaskCompletionSource last = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<string> started = [];
    private readonly Dictionary<WatcherId, WatcherStateInfo> states = [];

    // the states are read in their order: the "last" one tells that the run is over
    public WatcherStateCacheTimedHostedServiceTests()
    {
        cache.GetEnumerator().Returns(_ => states.GetEnumerator());
    }

    [Fact]
    public async Task Only_a_green_watcher_that_is_silent_is_started_again()
    {
        State<VulnerabilityReport>("silent", WatcherStateStatus.Green, 700);
        State<VulnerabilityReport>("active", WatcherStateStatus.Green, 500);
        // a red one tries again by itself, a yellow one waits for its turn
        State<VulnerabilityReport>("red", WatcherStateStatus.Red, 700);
        State<VulnerabilityReport>("yellow", WatcherStateStatus.Yellow, 700);
        State<ClusterComplianceReport>("last", WatcherStateStatus.Green, 700);

        await Run();

        Assert.Equal(["VulnerabilityReportCr silent", "ClusterComplianceReportCr last",], started);
    }

    // its reports are switched off
    [Fact]
    public async Task State_without_a_watcher_is_skipped()
    {
        State<SbomReport>("unknown", WatcherStateStatus.Green, 700);
        State<ClusterComplianceReport>("last", WatcherStateStatus.Green, 700);

        await Run();

        Assert.Equal(["ClusterComplianceReportCr last",], started);
    }

    private void State<TReport>(string namespaceName, WatcherStateStatus status, int secondsAgo)
    {
        WatcherId id = new(typeof(TReport), new WatcherScope(new ContextName(), new NamespaceName(namespaceName)));
        states[id] = new WatcherStateInfo(id, status, null, DateTime.UtcNow.AddSeconds(-secondsAgo), null);
    }

    private TRegistry Registry<TRegistry>(Type type)
        where TRegistry : class, IKubernetesWatcherRegistry
    {
        TRegistry registry = Substitute.For<TRegistry>();
        registry.WatchedKubernetesObjectType.Returns(type);
        registry.RecreateWatcher(default, TestContext.Current.CancellationToken)
            .ReturnsForAnyArgs(x =>
                {
                    string name = x.Arg<WatcherScope>().NamespaceName.Value;
                    started.Add($"{type.Name} {name}");
                    if (name == "last")
                    {
                        last.SetResult();
                    }

                    return Task.CompletedTask;
                }
            );

        return registry;
    }

    private async Task Run()
    {
        using WatcherStateCacheTimedHostedService service = new(
            cache,
            [Registry<IClusterScopedWatcherRegistry>(typeof(ClusterComplianceReportCr)),],
            [Registry<INamespacedWatcherRegistry>(typeof(VulnerabilityReportCr)),],
            new KnownKubernetesTypeFactory(),
            Options.Create(new WatchersOptions { WatchTimeoutInSeconds = 500, }),
            NullLogger<WatcherStateCacheTimedHostedService>.Instance
        );
        await service.StartAsync(TestContext.Current.CancellationToken);
        await last.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await service.StopAsync(CancellationToken.None);
    }
}