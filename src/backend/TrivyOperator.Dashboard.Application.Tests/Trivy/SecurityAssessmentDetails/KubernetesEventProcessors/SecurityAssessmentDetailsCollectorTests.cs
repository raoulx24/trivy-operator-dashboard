using Microsoft.Extensions.Logging.Abstractions;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Application.Trivy.SecurityAssessmentDetails.KubernetesEventProcessors;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Trivy.SecurityAssessmentDetails.KubernetesEventProcessors;

public sealed class SecurityAssessmentDetailsCollectorTests
{
    private readonly SecurityAssessmentDetailsCollector<ConfigAuditReport, Uid> collector;
    private readonly RecordedDetailStore<Check, CheckId> store = new();

    public SecurityAssessmentDetailsCollectorTests()
    {
        collector = new SecurityAssessmentDetailsCollector<ConfigAuditReport, Uid>(
            store,
            NullLogger<SecurityAssessmentDetailsCollector<ConfigAuditReport, Uid>>.Instance
        );
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    // a check that fails for several containers is in the report several times
    [Fact]
    public async Task Check_is_stored_once_per_report()
    {
        Check first = TestReports.Check("KSV001");
        Check second = TestReports.Check("KSV002");

        await collector.ProcessEvent(Event(PipelineEventType.Added, first, second, first), Ctx);

        Assert.Equal([first, second,], store.Stored);
        Assert.Equal([TestReports.Moment, TestReports.Moment,], store.Moments);
    }

    // the clean-up job removes what is not used any more
    [Theory]
    [InlineData(PipelineEventType.InitialAdded, 1)]
    [InlineData(PipelineEventType.Modified, 1)]
    [InlineData(PipelineEventType.Deleted, 0)]
    [InlineData(PipelineEventType.Flushed, 0)]
    public async Task Only_a_report_that_comes_is_collected(PipelineEventType eventType, int stored)
    {
        await collector.ProcessEvent(Event(eventType, TestReports.Check("KSV001")), Ctx);

        Assert.Equal(stored, store.Stored.Count);
    }

    private static KubernetesEvent<ConfigAuditReport, Uid> Event(PipelineEventType eventType, params Check[] checks) =>
        TestEvents.Event<ConfigAuditReport, Uid>(
            TestReports.Assessment<ConfigAuditReport>("team-a", checks: checks),
            eventType
        );
}