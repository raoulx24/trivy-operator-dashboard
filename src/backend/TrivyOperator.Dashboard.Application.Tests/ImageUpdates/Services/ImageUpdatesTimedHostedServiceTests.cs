using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Application.ImageUpdates.Services;
using TrivyOperator.Dashboard.Application.Shared.Details.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Abstractions;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.ImageUpdates.Services;

// each run of the job is one step of the test; every image runs TestReports.ImageDigest
// the job reads the clock itself: the moments that a test needs are written in the caches, far from now
public sealed class ImageUpdatesTimedHostedServiceTests : IAsyncLifetime
{
    private const string OciIndex = "application/vnd.oci.image.index.v1+json";
    private static readonly Digest Upstream = new($"sha256:{new string('b', 64)}");

    private readonly TestCache<ContextName, ImageUpdateContextSubjects> contextSubjects = new();
    private readonly LoopGate gate = new();
    private readonly TestCache<Digest, IndexChildrenFetch> indexChildren = new();
    private readonly IJobStatusRegistry jobs = Substitute.For<IJobStatusRegistry>();
    private readonly TestCache<ImageTagKey, NewerTagsFetch> newerTags = new();
    private readonly IOptionsMonitor<ImageUpdatesOptions> options =
        Substitute.For<IOptionsMonitor<ImageUpdatesOptions>>();

    private readonly List<ImageUpdateTickResults> published = [];
    private readonly FakeRegistries registries = new();
    private readonly ImageUpdatesTimedHostedService service;

    private readonly IDetailReferenceProvider<ImageUpdateSubject> subjects =
        Substitute.For<IDetailReferenceProvider<ImageUpdateSubject>>();

    private readonly TestCache<ImageTagKey, TagDigestFetch> tagDigests = new();
    private readonly TestCache<ImageRepositoryKey, TagListFetch> tagLists = new();

    public ImageUpdatesTimedHostedServiceTests()
    {
        options.CurrentValue.Returns(new ImageUpdatesOptions());
        IImageUpdatesRefreshTrigger trigger = Substitute.For<IImageUpdatesRefreshTrigger>();
        trigger.WaitAsync(default, Ctx).ReturnsForAnyArgs(x => gate.Wait(x.Arg<CancellationToken>()));
        IImageUpdateResultsProcessor broken = Substitute.For<IImageUpdateResultsProcessor>();
        broken.Process(null!, Ctx).ThrowsAsyncForAnyArgs(new IOException("made-up failure"));
        IImageUpdateResultsProcessor processor = Substitute.For<IImageUpdateResultsProcessor>();
        processor.Process(Arg.Do<ImageUpdateTickResults>(published.Add), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        // a processor that always fails is before the one of the tests: it must not stop anything
        service = new ImageUpdatesTimedHostedService(
            registries,
            new RegistryEndpointResolver(options, NullLogger<RegistryEndpointResolver>.Instance),
            trigger,
            subjects,
            options,
            contextSubjects,
            tagDigests,
            indexChildren,
            tagLists,
            newerTags,
            [broken, processor,],
            jobs,
            NullLogger<ImageUpdatesTimedHostedService>.Instance
        );
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await service.StartAsync(Ctx);
        await gate.UntilWaiting();
    }

    public async ValueTask DisposeAsync()
    {
        await service.StopAsync(CancellationToken.None);
        service.Dispose();
    }

    [Fact]
    public async Task New_image_is_checked_and_published()
    {
        Run("a.example.com/app:1.0.0");
        registries.Heads["a.example.com/app:1.0.0"] = ManifestHeadResult.Ok(Upstream, null);
        registries.Tags["a.example.com/app"] = TagListResult.Ok(["1.0.0", "1.0.1",], false, 1);

        await gate.Step();

        Assert.Equal(["HEAD a.example.com/app:1.0.0", "TAGS a.example.com/app",], registries.TakeRequests());
        ImageUpdateInfo info = Published("a.example.com/app:1.0.0");
        Assert.Equal((TagDigestState.Moved, "1.0.1"), (info.TagState, info.NewerTags.Patch?.Value));
    }

    // a list changed to an invalid one: nothing is asked, on every run, and the reason is reported
    [Fact]
    public async Task Nothing_is_asked_with_an_invalid_registry_list()
    {
        options.CurrentValue.Returns(new ImageUpdatesOptions { RegistryDenyList = "https://a.example.com", });
        Run("a.example.com/app:1.0.0");

        await gate.Step();
        await gate.Step();

        Assert.Empty(registries.TakeRequests());
        jobs.Received(2)
            .Failed(
                Arg.Any<string>(),
                Arg.Is<string>(x => x.Contains("ImageUpdates:RegistryDenyList")),
                Arg.Any<DateTime?>()
            );
    }

    // the registries are asked again only when a result expires; the results are published on every run
    [Fact]
    public async Task Fresh_result_is_not_asked_again()
    {
        Run("a.example.com/app:1.0.0");
        await gate.Step();
        registries.TakeRequests();

        await gate.Step();

        Assert.Empty(registries.TakeRequests());
        Assert.Equal(TagDigestState.Current, Published("a.example.com/app:1.0.0").TagState);
    }

    [Fact]
    public async Task Expired_result_is_asked_again()
    {
        Run("a.example.com/app:1.0.0", "a.example.com/other:latest");
        await gate.Step();
        registries.TakeRequests();
        ImageTagKey key = Subject("a.example.com/app:1.0.0").TagKey!.Value;
        tagDigests[key] = tagDigests[key] with { NextFetchAt = HoursAgo(1), };

        await gate.Step();

        Assert.Equal(["HEAD a.example.com/app:1.0.0",], registries.TakeRequests());
    }

    // the user asks for it
    [Fact]
    public async Task Rebuild_asks_everything_again()
    {
        Run("a.example.com/app:1.0.0");
        await gate.Step();
        string[] first = registries.TakeRequests();

        await gate.Step(true);

        Assert.Equal(first, registries.TakeRequests());
    }

    // an index never changes: its digest is made from its content
    [Fact]
    public async Task Index_is_read_once()
    {
        Run("a.example.com/app:latest");
        registries.Heads["a.example.com/app:latest"] = ManifestHeadResult.Ok(Upstream, OciIndex);
        registries.Index = IndexChildrenResult.Ok(new HashSet<Digest> { TestReports.ImageDigest, });

        await gate.Step();
        string[] first = registries.TakeRequests();
        await gate.Step(true);

        Assert.Equal(["HEAD a.example.com/app:latest", $"INDEX {Upstream}",], first);
        Assert.Equal(["HEAD a.example.com/app:latest",], registries.TakeRequests());
        Assert.Equal(TagDigestState.Current, Published("a.example.com/app:latest").TagState);
        Assert.Equal([TestReports.ImageDigest,], published[^1].IndexChildren[Upstream]);
    }

    [Fact]
    public async Task Request_budget_spreads_the_work_over_the_runs()
    {
        Use(new ImageUpdatesOptions { MaxRequestsPerTick = 2, });
        string[] images = [.. Enumerable.Range(1, 5).Select(x => $"a.example.com/app{x}:latest"),];
        Run(images);

        List<int> requests = [];
        for (int i = 0; i < 4; i++)
        {
            await gate.Step();
            requests.Add(registries.TakeRequests().Length);
        }

        Assert.Equal([2, 2, 1, 0,], requests);
        Assert.All(images, x => Assert.Equal(TagDigestState.Current, Published(x).TagState));
        jobs.Received(2).Succeeded(
            Arg.Any<string>(),
            Arg.Is<string>(x => x.Contains("request budget reached")),
            Arg.Any<DateTime?>()
        );
    }

    // a long tag list takes many requests
    [Fact]
    public async Task Every_page_of_a_tag_list_counts_in_the_budget()
    {
        Use(new ImageUpdatesOptions { MaxRequestsPerTick = 5, MaxConcurrentRequests = 1, });
        Run("a.example.com/app1:1.0.0", "a.example.com/app2:1.0.0");
        registries.Tags["a.example.com/app1"] = TagListResult.Ok([], false, 3);
        registries.Tags["a.example.com/app2"] = TagListResult.Ok([], false, 3);

        await gate.Step();

        Assert.Equal(3, registries.TakeRequests().Length);
    }

    [Fact]
    public async Task Host_that_limits_the_requests_is_left_alone_and_the_others_are_asked()
    {
        Use(new ImageUpdatesOptions { MaxConcurrentRequests = 1, });
        Run("a.example.com/app1:latest", "a.example.com/app2:latest", "b.example.com/app:latest");
        ManifestHeadResult limited =
            ManifestHeadResult.Failed(RegistryResultStatus.RateLimited, "slow down", TimeSpan.FromHours(1));
        registries.Heads["a.example.com/app1:latest"] = limited;
        registries.Heads["a.example.com/app2:latest"] = limited;

        await gate.Step();
        string[] first = registries.TakeRequests();
        await gate.Step(true);

        Assert.Equal(2, first.Length);
        Assert.Contains("HEAD b.example.com/app:latest", first);
        Assert.Equal(["HEAD b.example.com/app:latest",], registries.TakeRequests());
    }

    [Fact]
    public async Task Host_is_asked_again_after_the_time_it_gave()
    {
        Run("a.example.com/app:latest");
        registries.Heads["a.example.com/app:latest"] =
            ManifestHeadResult.Failed(RegistryResultStatus.RateLimited, "slow down", TimeSpan.Zero);
        await gate.Step();
        registries.TakeRequests();

        await gate.Step();

        Assert.Equal(["HEAD a.example.com/app:latest",], registries.TakeRequests());
    }

    [Theory]
    [InlineData(RegistryResultStatus.Error, "made-up error")]
    [InlineData(RegistryResultStatus.NotFound, "was not found")]
    public async Task Failed_check_keeps_the_last_digest_and_waits(RegistryResultStatus status, string message)
    {
        Run("a.example.com/app:latest");
        registries.Heads["a.example.com/app:latest"] = ManifestHeadResult.Ok(Upstream, null);
        await gate.Step();
        registries.Heads["a.example.com/app:latest"] = ManifestHeadResult.Failed(status, "made-up error");

        await gate.Step(true);
        registries.TakeRequests();
        await gate.Step();

        ImageUpdateInfo info = Published("a.example.com/app:latest");
        Assert.Equal((TagDigestState.Moved, Upstream), (info.TagState, info.UpstreamDigest!.Value));
        Assert.Contains(message, info.ErrorMessage);
        Assert.Empty(registries.TakeRequests());
    }

    [Theory]
    [InlineData("denied.example.com/app:1.0.0", ImageExclusionReason.RegistryDenied)]
    [InlineData("other.example.org/app:1.0.0", ImageExclusionReason.RegistryNotAllowed)]
    [InlineData("a.example.com/app", ImageExclusionReason.DigestOnly)]
    [InlineData("a.example.com/app:1.0.0-rc.1", ImageExclusionReason.PreRelease)]
    public async Task Excluded_image_is_never_asked(string image, ImageExclusionReason reason)
    {
        Use(
            new ImageUpdatesOptions
            {
                RegistryAllowList = "*.example.com",
                RegistryDenyList = "denied.example.com",
            }
        );
        Run(image);

        await gate.Step();

        Assert.Empty(registries.TakeRequests());
        Assert.Equal((ImageUpdateStatus.Excluded, reason), (Published(image).Status, Published(image).ExclusionReason));
    }

    // a rollout deletes the report of an image for a while; its data must not be fetched again after each one
    [Fact]
    public async Task Removed_image_is_forgotten_after_the_grace_time()
    {
        const string recent = "a.example.com/recent:1.0.0";
        const string old = "a.example.com/old:1.0.0";
        Run(recent, old);
        await gate.Step();
        contextSubjects[new ContextName()] = new ImageUpdateContextSubjects(
            new Dictionary<ImageUpdateSubject, Timestamp>
            {
                [Subject(recent)] = HoursAgo(1), [Subject(old)] = HoursAgo(3),
            }
        );
        Run();

        await gate.Step();

        Assert.Equal([Subject(recent),], published[^1].Results.Keys);
        Assert.Equal([Subject(recent).TagKey!.Value,], tagDigests.Keys);
        Assert.Equal([Subject(recent).TagKey!.Value,], newerTags.Keys);
        Assert.Equal([Subject(recent).Repository,], tagLists.Keys);
    }

    // the digests of the old registry say nothing about the new one
    [Fact]
    public async Task Changed_mappings_drop_the_data_of_the_registries()
    {
        Run("a.example.com/app:latest");
        await gate.Step();
        registries.TakeRequests();
        Use(new ImageUpdatesOptions { RegistryMappings = { ["a.example.com"] = "b.example.com", }, });

        await gate.Step();

        Assert.Equal(["HEAD b.example.com/app:latest",], registries.TakeRequests());
    }

    [Fact]
    public async Task Failed_run_is_reported_and_the_next_one_works()
    {
        subjects.GetReferencedIds(Ctx).ThrowsAsyncForAnyArgs(new IOException("made-up failure"));
        await gate.Step();
        jobs.Received(1).Failed(Arg.Any<string>(), "made-up failure", Arg.Any<DateTime?>());

        Run("a.example.com/app:latest");
        await gate.Step();

        Assert.Equal(TagDigestState.Current, Published("a.example.com/app:latest").TagState);
    }

    private void Use(ImageUpdatesOptions value) => options.CurrentValue.Returns(value);

    // the images that run now
    private void Run(params string[] images) => subjects.GetReferencedIds(Ctx).ReturnsForAnyArgs(
        new Dictionary<ContextName, IReadOnlySet<ImageUpdateSubject>>
        {
            [new ContextName()] = images.Select(Subject).ToHashSet(),
        }
    );

    private ImageUpdateInfo Published(string image) => published[^1].Results[Subject(image)];

    private static ImageUpdateSubject Subject(string image)
    {
        int slash = image.IndexOf('/');
        string[] name = image[(slash + 1)..].Split(':');

        return new ImageUpdateSubject(
            new ImageRepositoryKey(new ImageRegistry(image[..slash]), new ImageRepository(name[0])),
            name.Length == 1 ? null : new ImageTag(name[1]),
            TestReports.ImageDigest
        );
    }

    private static Timestamp HoursAgo(int hours) => new(DateTime.UtcNow.AddHours(-hours));
}