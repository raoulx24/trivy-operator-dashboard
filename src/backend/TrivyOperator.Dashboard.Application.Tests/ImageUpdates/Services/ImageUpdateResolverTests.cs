using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Services;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.ImageUpdates.Services;

// the image runs digest "a"
public sealed class ImageUpdateResolverTests
{
    private static readonly Digest Running = TestReports.ImageDigest;
    private static readonly Digest Upstream = new($"sha256:{new string('b', 64)}");
    private static readonly NewerTags Patch = new(new ImageTag("1.0.1"), null, null);

    [Fact]
    public void Nothing_asked_yet_is_pending()
    {
        ImageUpdateInfo info = Resolve();

        Assert.Equal(ImageUpdateStatus.Pending, info.Status);
        Assert.Null(info.CheckedAt);
        Assert.Null(info.ErrorMessage);
    }

    [Fact]
    public void Same_digest_is_current()
    {
        ImageUpdateInfo info = Resolve(TagDigest(Running), newerTags: Newer(NewerTagState.None, NewerTags.None));

        Assert.Equal(
            (ImageUpdateStatus.Checked, TagDigestState.Current, NewerTagState.None),
            (info.Status, info.TagState, info.NewerTagState)
        );
    }

    [Fact]
    public void Other_digest_is_a_moved_tag()
    {
        ImageUpdateInfo info = Resolve(TagDigest(Upstream));

        Assert.Equal((TagDigestState.Moved, Upstream), (info.TagState, info.UpstreamDigest!.Value));
    }

    [Fact]
    public void Moved_tag_and_newer_tag_are_both_reported()
    {
        ImageUpdateInfo info = Resolve(TagDigest(Upstream), newerTags: Newer(NewerTagState.Available, Patch));

        Assert.Equal(
            (TagDigestState.Moved, NewerTagState.Available, "1.0.1"),
            (info.TagState, info.NewerTagState, info.NewerTags.Patch?.Value)
        );
    }

    // the registry has the index of all platforms, the cluster reports the image of one of them
    [Fact]
    public void Index_with_the_running_platform_is_current() => Assert.Equal(
        TagDigestState.Current,
        Resolve(TagDigest(Upstream, true), Children(Running)).TagState
    );

    [Fact]
    public void Index_without_the_running_platform_is_a_moved_tag() => Assert.Equal(
        TagDigestState.Moved,
        Resolve(TagDigest(Upstream, true), Children(new Digest("sha256:other"))).TagState
    );

    // "moved" would be a guess
    [Fact]
    public void Index_that_was_not_read_yet_is_pending() =>
        Assert.Equal(TagDigestState.Pending, Resolve(TagDigest(Upstream, true)).TagState);

    [Fact]
    public void Index_that_cannot_be_read_is_an_error()
    {
        ImageUpdateInfo info = Resolve(
            TagDigest(Upstream, true),
            new IndexChildrenFetch(Upstream, null, "index failed", TestReports.Moment)
        );

        Assert.Equal((TagDigestState.Error, "index failed"), (info.TagState, info.ErrorMessage));
    }

    [Fact]
    public void Failed_check_is_an_error()
    {
        ImageUpdateInfo info = Resolve(
            Failed(null),
            tagList: TagList(RegistryResultStatus.Unauthorized, "no access to the list")
        );

        Assert.Equal(ImageUpdateStatus.Error, info.Status);
        Assert.Equal("head failed | no access to the list", info.ErrorMessage);
        Assert.Null(info.TagCheckedAt);
    }

    // the last known digest is still shown, but the digest history must not take it as seen now
    [Fact]
    public void Failed_check_keeps_the_last_known_digest()
    {
        ImageUpdateInfo info = Resolve(Failed(Upstream));

        Assert.Equal((TagDigestState.Moved, "head failed"), (info.TagState, info.ErrorMessage));
        Assert.Null(info.TagCheckedAt);
        Assert.NotNull(info.CheckedAt);
    }

    [Fact]
    public void Tag_that_is_no_version_has_no_newer_tags()
    {
        ImageUpdateInfo info = Resolve(TagDigest(Running), tag: "latest");

        Assert.Equal(
            (ImageUpdateStatus.Checked, TagDigestState.Current, NewerTagState.NotComparable),
            (info.Status, info.TagState, info.NewerTagState)
        );
    }

    [Fact]
    public void Image_without_a_tag_cannot_be_compared()
    {
        ImageUpdateInfo info = Resolve(tag: null);

        Assert.Equal(
            (TagDigestState.NotComparable, NewerTagState.NotComparable),
            (info.TagState, info.NewerTagState)
        );
    }

    [Fact]
    public void Cut_tag_list_is_said()
    {
        ImageUpdateInfo info = Resolve(
            TagDigest(Running),
            newerTags: Newer(NewerTagState.Available, Patch),
            tagList: TagList(RegistryResultStatus.Ok, null, true)
        );

        Assert.Equal(NewerTagState.Available, info.NewerTagState);
        Assert.Contains("not complete", info.ErrorMessage);
    }

    // the oldest of the two checks: the row is only as fresh as that
    [Fact]
    public void Checked_moment_is_the_oldest_one() => Assert.Equal(
        TestSnapshots.Day(1),
        Resolve(TagDigest(Running), newerTags: Newer(NewerTagState.None, NewerTags.None)).CheckedAt
    );

    private static ImageUpdateInfo Resolve(
        TagDigestFetch? tagDigest = null,
        IndexChildrenFetch? children = null,
        NewerTagsFetch? newerTags = null,
        TagListFetch? tagList = null,
        string? tag = "1.0.0"
    ) => ImageUpdateResolver.Resolve(
        new ImageUpdateSubject(Repository, tag is null ? null : new ImageTag(tag), Running),
        tagDigest,
        children,
        newerTags,
        tagList
    );

    private static ImageRepositoryKey Repository =>
        new(new ImageRegistry("registry.example.com"), new ImageRepository("team/app"));

    private static ImageTagKey TagKey => new(Repository, new ImageTag("1.0.0"));

    private static TagDigestFetch TagDigest(Digest digest, bool isIndex = false) =>
        new(TagKey, RegistryResultStatus.Ok, digest, isIndex, null, TestSnapshots.Day(2), TestSnapshots.Day(3));

    private static TagDigestFetch Failed(Digest? lastKnown) => new(
        TagKey,
        RegistryResultStatus.Error,
        lastKnown,
        false,
        "head failed",
        TestSnapshots.Day(2),
        TestSnapshots.Day(3)
    );

    private static IndexChildrenFetch Children(params Digest[] digests) =>
        new(Upstream, digests.ToHashSet(), null, TestReports.Moment);

    private static NewerTagsFetch Newer(NewerTagState state, NewerTags tags) =>
        new(TagKey, state, tags, TestSnapshots.Day(1));

    private static TagListFetch TagList(RegistryResultStatus status, string? error, bool isTruncated = false) =>
        new(Repository, status, isTruncated, error, TestSnapshots.Day(1), TestSnapshots.Day(3));
}