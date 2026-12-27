using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Services;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.DigestLifetimes.Services;

public sealed class DigestLifetimeRegistryProcessorTests
{
    private static readonly Digest Upstream = new($"sha256:{new string('b', 64)}");
    private static readonly ImageUpdateSubject Subject = SubjectOf("1.0.0");

    private readonly DigestLifetimeRegistryProcessor processor;
    private readonly InMemoryDigestLifetimeStore store = new();

    public DigestLifetimeRegistryProcessorTests()
    {
        processor = new DigestLifetimeRegistryProcessor(store, NullLogger<DigestLifetimeRegistryProcessor>.Instance);
    }

    [Fact]
    public async Task Upstream_digest_is_seen_from_the_first_to_the_last_check()
    {
        await Process(Checked(Subject, 1));
        await Process(Checked(Subject, 2));

        DigestLifetime lifetime = store[Upstream];
        Assert.False(lifetime.IsSeenInCluster);
        Assert.Equal(
            TagSighting.SeenInRegistry(TestSnapshots.Day(1), TestSnapshots.Day(2)),
            lifetime.Tags[Subject.TagKey!.Value]
        );
    }

    // the results are published on every run, also when the registry was not asked
    [Fact]
    public async Task Same_check_again_is_not_written()
    {
        await Process(Checked(Subject, 1));
        await Process(Checked(Subject, 1));

        Assert.Single(store.Writes);
    }

    [Fact]
    public async Task Image_that_was_not_checked_is_skipped()
    {
        await Process(ImageUpdateInfo.Pending(Subject));
        await Process(ImageUpdateInfo.Excluded(Subject, ImageExclusionReason.RegistryDenied));
        // the last check failed; the digest is of an older one
        await Process(Checked(Subject, 1) with { TagCheckedAt = null, });

        Assert.Empty(store.Writes);
    }

    // the cluster reports the digest of one platform, the registry the one of the index
    [Fact]
    public async Task Platforms_of_an_index_are_kept_with_it()
    {
        await Process(
            Checked(Subject, 1),
            new Dictionary<Digest, IReadOnlySet<Digest>>
            {
                [Upstream] = new HashSet<Digest> { TestReports.ImageDigest, },
            }
        );

        Assert.Equal([TestReports.ImageDigest,], store[Upstream].Manifests);
    }

    [Fact]
    public async Task Failed_write_is_tried_again_with_the_next_results()
    {
        store.FailNextWrite = true;
        await Assert.ThrowsAsync<IOException>(() => Process(Checked(Subject, 1)));

        await Process(Checked(Subject, 1));

        Assert.Single(store.Writes);
    }

    // its data may be deleted meanwhile
    [Fact]
    public async Task Image_that_left_and_came_back_is_written_again()
    {
        await Process(Checked(Subject, 1));
        await Process(ImageUpdateInfo.Pending(SubjectOf("2.0.0")));

        await Process(Checked(Subject, 1));

        Assert.Equal(2, store.Writes.Count);
    }

    private Task Process(ImageUpdateInfo info, IReadOnlyDictionary<Digest, IReadOnlySet<Digest>>? children = null) =>
        processor.Process(
            new ImageUpdateTickResults(
                TestReports.Moment,
                new Dictionary<ImageUpdateSubject, ImageUpdateInfo> { [info.Subject] = info, },
                children ?? new Dictionary<Digest, IReadOnlySet<Digest>>()
            ),
            TestContext.Current.CancellationToken
        );

    private static ImageUpdateInfo Checked(ImageUpdateSubject subject, int day) => ImageUpdateInfo.FromChecks(
        subject,
        TagDigestState.Moved,
        Upstream,
        TestSnapshots.Day(day),
        NewerTagState.None,
        NewerTags.None,
        TestSnapshots.Day(day),
        null
    );

    private static ImageUpdateSubject SubjectOf(string tag)
    {
        Assert.True(
            ImageUpdateSubject.TryFrom(
                TestReports.Image(tag: tag),
                TestReports.ImageDigest,
                out ImageUpdateSubject subject
            )
        );

        return subject;
    }
}