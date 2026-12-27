using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TrivyOperator.Dashboard.Application.Alerts.Abstractions;
using TrivyOperator.Dashboard.Application.Alerts.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Options;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions.Failures;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.WatcherStates.Refresher;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.WatcherStates.Refresher;

public sealed class WatcherStateAlertRefreshTests
{
    // the class remembers its alerts in a static field, so each test has a scope of its own
    private readonly WatcherScope a = NewScope();
    private readonly WatcherScope b = NewScope();
    private readonly AlertLog log = new();
    private readonly WatcherStateAlertRefresh<VulnerabilityReport, Digest> processor;

    public WatcherStateAlertRefreshTests()
    {
        processor = new WatcherStateAlertRefresh<VulnerabilityReport, Digest>(
            log,
            new WatchRetryPolicy(Options.Create(new WatchersOptions { RedAfterConsecutiveFailures = 3, })),
            NullLogger<WatcherStateAlertRefresh<VulnerabilityReport, Digest>>.Instance
        );
    }

    [Fact]
    public async Task Failed_watcher_gives_one_alert_until_it_works_again()
    {
        await Process(WatcherEvents.Forbidden(a), WatcherEvents.Forbidden(a));

        Alert alert = Assert.Single(log.Alerts);
        Assert.Equal((Application.Alerts.Models.Severity.Error, "Watcher Failed"), (alert.Severity, alert.Category));
        Assert.Contains(nameof(VulnerabilityReport), alert.Message);
        Assert.Contains(a.NamespaceName.Value, alert.Message);

        await Process(WatcherEvents.Event(PipelineEventType.Bookmark, a));
        Assert.Empty(log.Alerts);

        await Process(WatcherEvents.Forbidden(a));
        Assert.Single(log.Alerts);
        Assert.Equal(["add", "remove", "add",], log.Calls);
    }

    [Theory]
    [InlineData(PipelineEventType.InitialAdded)]
    [InlineData(PipelineEventType.Initialized)]
    [InlineData(PipelineEventType.Added)]
    [InlineData(PipelineEventType.Flushed)]
    public async Task Working_or_removed_watcher_takes_its_alert_away(PipelineEventType type)
    {
        await Process(WatcherEvents.Forbidden(a), WatcherEvents.Event(type, a));

        Assert.Empty(log.Alerts);
    }

    [Fact]
    public async Task Short_failure_gives_no_alert_and_a_long_one_does()
    {
        await Process(WatcherEvents.Unavailable(a), WatcherEvents.Unavailable(a, 2));
        Assert.Empty(log.Alerts);

        await Process(WatcherEvents.Unavailable(a, 3));
        Assert.Single(log.Alerts);
    }

    // it still waits, or only another object was skipped: nothing says that it works
    [Theory]
    [InlineData(PipelineEventType.Throttled)]
    [InlineData(PipelineEventType.Skipped)]
    public async Task Alert_stays_while_nothing_works(PipelineEventType type)
    {
        await Process(WatcherEvents.Forbidden(a), WatcherEvents.Event(type, a), WatcherEvents.Unavailable(a));

        Assert.Single(log.Alerts);
    }

    [Fact]
    public async Task Each_scope_has_its_own_alert()
    {
        await Process(WatcherEvents.Forbidden(a), WatcherEvents.Forbidden(b));
        Assert.Equal(2, log.Alerts.Count);

        await Process(WatcherEvents.Event(PipelineEventType.Initialized, a));

        Assert.Contains(b.NamespaceName.Value, Assert.Single(log.Alerts).Message);
    }

    [Fact]
    public async Task Watcher_without_an_alert_removes_none()
    {
        await Process(WatcherEvents.Event(PipelineEventType.Initialized, a));

        Assert.Empty(log.Calls);
    }

    private static WatcherScope NewScope() =>
        new(new ContextName("cluster-one"), new NamespaceName($"team-{Guid.NewGuid():N}"));

    private async Task Process(params KubernetesEvent<VulnerabilityReport, Digest>[] events)
    {
        foreach (KubernetesEvent<VulnerabilityReport, Digest> kubernetesEvent in events)
        {
            await processor.ProcessEvent(kubernetesEvent, TestContext.Current.CancellationToken);
        }
    }

    private sealed class AlertLog : IAlertPublisher
    {
        private readonly Dictionary<(string, EmitterKey), Alert> alerts = [];

        public IReadOnlyCollection<Alert> Alerts => alerts.Values;
        public List<string> Calls { get; } = [];

        public Task AddAlert(string emitter, Alert alert, CancellationToken ctx = default)
        {
            Calls.Add("add");
            alerts[(emitter, alert.Key)] = alert;

            return Task.CompletedTask;
        }

        public Task RemoveAlert(string emitter, Alert alert, CancellationToken ctx = default)
        {
            Calls.Add("remove");
            alerts.Remove((emitter, alert.Key));

            return Task.CompletedTask;
        }
    }
}