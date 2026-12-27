using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Models;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Options;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Services;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.DigestLifetimes.Services;

public sealed class TagTimelineReaderTests
{
    private static readonly ImageTagKey Tag = new(
        new ImageRepositoryKey(new ImageRegistry("registry.example.com"), new ImageRepository("team/app")),
        new ImageTag("1.0.0")
    );

    // the rebuilds before the first record are not known
    [Fact]
    public async Task Range_starts_with_the_first_record()
    {
        InMemoryDigestLifetimeStore store = await Store();

        TagTimelines timelines = await Reader(store, 0).Read(new HashSet<Digest> { TestReports.ImageDigest, }, Ctx);

        Assert.Equal(TestSnapshots.Day(0), timelines.RecordingStartedAt);
        Assert.Equal(DateOnly.FromDateTime(TestReports.Moment.Value), timelines.From);
        Assert.Equal([Tag,], timelines.ByTag.Keys);
    }

    // the older digests are removed
    [Fact]
    public async Task Range_is_not_longer_than_the_retention()
    {
        InMemoryDigestLifetimeStore store = await Store(-1000);

        DateOnly before = DateOnly.FromDateTime(DateTime.UtcNow);
        TagTimelines timelines = await Reader(store, 60).Read(new HashSet<Digest>(), Ctx);
        DateOnly after = DateOnly.FromDateTime(DateTime.UtcNow);

        Assert.InRange(timelines.From, before.AddDays(-60), after.AddDays(-60));
        Assert.Empty(timelines.ByTag);
    }

    [Fact]
    public async Task Without_a_store_nothing_is_read()
    {
        ITagTimelineReader reader = Reader(new InMemoryDigestLifetimeStore { IsEnabled = false, }, 60);

        Assert.False(reader.IsEnabled);
        Assert.Same(TagTimelines.None, await reader.Read(new HashSet<Digest>(), Ctx));
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    private static async Task<InMemoryDigestLifetimeStore> Store(int firstDay = 0)
    {
        InMemoryDigestLifetimeStore store = new();
        await store.MergeAsync([Lifetime('a', firstDay), Lifetime('b', firstDay + 1),]);

        return store;
    }

    private static DigestLifetime Lifetime(char letter, int day) => new(
        new Digest($"sha256:{new string(letter, 64)}"),
        TestSnapshots.Day(day),
        TestSnapshots.Day(day),
        new Dictionary<ImageTagKey, TagSighting>
        {
            [Tag] = TagSighting.SeenInCluster(TestSnapshots.Day(day), TestSnapshots.Day(day)),
        },
        DigestLifetime.NoManifests
    );

    private static TagTimelineReader Reader(InMemoryDigestLifetimeStore store, int retentionInDays)
    {
        IOptionsMonitor<DigestLifetimeOptions> options = Substitute.For<IOptionsMonitor<DigestLifetimeOptions>>();
        options.CurrentValue.Returns(new DigestLifetimeOptions { RetentionInDays = retentionInDays, });

        return new TagTimelineReader(store, options);
    }
}