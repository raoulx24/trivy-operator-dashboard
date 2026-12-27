using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.DigestLifetimes.KubernetesEventProcessors;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.DigestLifetimes.KubernetesEventProcessors;

public sealed class DigestLifetimeCollectorTests
{
    private readonly DigestLifetimeCollector collector;
    private readonly InMemoryDigestLifetimeStore store = new();

    public DigestLifetimeCollectorTests()
    {
        collector = new DigestLifetimeCollector(store, NullLogger<DigestLifetimeCollector>.Instance);
    }

    [Fact]
    public async Task Image_is_seen_from_its_first_to_its_last_scan()
    {
        await Process(Report(1));
        await Process(Report(3));

        DigestLifetime lifetime = store[TestReports.ImageDigest];
        Assert.Equal(TestSnapshots.Day(1), lifetime.ClusterFirstSeenAt);
        Assert.Equal(TestSnapshots.Day(3), lifetime.ClusterLastSeenAt);
        Assert.Equal(
            TagSighting.SeenInCluster(TestSnapshots.Day(1), TestSnapshots.Day(3)),
            Assert.Single(lifetime.Tags).Value
        );
    }

    // another workload with the same image
    [Fact]
    public async Task Older_report_that_arrives_later_moves_the_first_moment_back()
    {
        await Process(Report(3));
        await Process(Report(1));
        // between the two: nothing new
        await Process(Report(2));

        DigestLifetime lifetime = store[TestReports.ImageDigest];
        Assert.Equal(TestSnapshots.Day(1), lifetime.ClusterFirstSeenAt);
        Assert.Equal(TestSnapshots.Day(3), lifetime.ClusterLastSeenAt);
        Assert.Equal(2, store.Writes.Count);
    }

    // after a restart every report comes again
    [Fact]
    public async Task Same_report_again_is_not_written()
    {
        await Process(Report(1));
        await Process(Report(1), PipelineEventType.Modified);

        Assert.Single(store.Writes);
    }

    [Fact]
    public async Task New_tag_of_the_same_image_is_recorded()
    {
        await Process(Report(1));
        await Process(Report(1, "2.0.0"));

        Assert.Equal(
            ["1.0.0", "2.0.0",],
            store[TestReports.ImageDigest].Tags.Keys.Select(x => x.Tag.Value).Order()
        );
    }

    // a stand-in id says nothing about the build
    [Fact]
    public async Task Report_without_a_digest_is_skipped()
    {
        await Process(Report(1) with { ImageDigest = Digest.StandInFor(TestReports.Image()), });
        await Process(Report(1) with { ImageDigest = new Digest(null), });

        Assert.Empty(store.Writes);
    }

    [Fact]
    public async Task Failed_write_is_tried_again_with_the_next_event()
    {
        store.FailNextWrite = true;
        await Assert.ThrowsAsync<IOException>(() => Process(Report(1)));

        await Process(Report(1));

        Assert.Equal(TestSnapshots.Day(1), store[TestReports.ImageDigest].ClusterFirstSeenAt);
    }

    [Theory]
    [InlineData(PipelineEventType.Deleted)]
    [InlineData(PipelineEventType.Flushed)]
    [InlineData(PipelineEventType.Initialized)]
    public async Task Other_events_change_nothing(PipelineEventType eventType)
    {
        await Process(Report(1), eventType);

        Assert.Empty(store.Writes);
    }

    private Task Process(VulnerabilityReport report, PipelineEventType eventType = PipelineEventType.Added) =>
        collector.ProcessEvent(
            TestEvents.Event<VulnerabilityReport, Digest>(report, eventType),
            TestContext.Current.CancellationToken
        );

    private static VulnerabilityReport Report(int day, string tag = "1.0.0") => TestReports.VulnerabilityReport(
        occurrences: [TestReports.Occurrence(TestReports.Image(tag: tag)),],
        lastSeenAt: TestSnapshots.Day(day)
    );
}