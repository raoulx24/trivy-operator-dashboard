using k8s;
using k8s.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using System.Runtime.CompilerServices;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Options;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Models;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.EventPublishers.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.ResourceWatches.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions.Failures;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions.Failures.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Factories;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.EventPipeline.Services.WatchSessions;

// a scripted API server: each test gives the answers to the lists and the watches, in order; when there is no answer
// left the session waits, and the test compares
// - the calls: "list <continue token>", "watch <resourceVersion>"
// - the published events: "<type> <object>"
public sealed class KubernetesWatchSessionTests
{
    private static readonly Exception Gone = Status(410);
    private static readonly Exception Unavailable = Status(503);

    private readonly FakeApiServer api = new();
    private readonly EventLog events = new();

    [Fact]
    public async Task Watch_starts_where_the_list_ended()
    {
        api.Lists.Enqueue(() => Page("10", null, "a", "b"));

        await RunUntilIdle();

        Assert.Equal(["list", "watch 10",], api.Calls);
        Assert.Equal(["InitialAdded a", "InitialAdded b", "Initialized",], events.Log);
    }

    [Fact]
    public async Task List_is_read_page_by_page()
    {
        api.Lists.Enqueue(() => Page("10", "page2", "a"));
        api.Lists.Enqueue(() => Page("10", null, "b"));

        await RunUntilIdle();

        Assert.Equal(["list", "list page2", "watch 10",], api.Calls);
        Assert.Equal(["InitialAdded a", "InitialAdded b", "Initialized",], events.Log);
    }

    // the server closes each watch after a while
    [Fact]
    public async Task Closed_watch_goes_on_from_the_last_event()
    {
        api.Lists.Enqueue(() => Page("10", null));
        api.Watches.Enqueue([Changed(WatchEventType.Added, "a", "11"), Changed(WatchEventType.Deleted, "a", "12"),]);

        await RunUntilIdle();

        Assert.Equal(["list", "watch 10", "watch 12",], api.Calls);
        Assert.Equal(["Initialized", "Added a", "Deleted a",], events.Log);
    }

    // a bookmark has no object of interest, only a newer version
    [Fact]
    public async Task Bookmark_moves_the_version()
    {
        api.Lists.Enqueue(() => Page("10", null));
        api.Watches.Enqueue([Changed(WatchEventType.Bookmark, null, "50"),]);

        await RunUntilIdle();

        Assert.Equal(["list", "watch 10", "watch 50",], api.Calls);
        Assert.Equal(["Initialized", "Bookmark",], events.Log);
    }

    [Fact]
    public async Task Gone_version_drops_the_data_and_lists_again()
    {
        api.Lists.Enqueue(() => Page("10", null, "a"));
        api.Watches.Enqueue([Gone,]);
        api.Lists.Enqueue(() => Page("90", null, "b"));

        await RunUntilIdle();

        Assert.Equal(["list", "watch 10", "list", "watch 90",], api.Calls);
        Assert.Equal(
            ["InitialAdded a", "Initialized", "Flushed", "Error Gone 1", "InitialAdded b", "Initialized",],
            events.Log
        );
    }

    // the pages stay filled while the API server is away
    [Fact]
    public async Task Broken_watch_keeps_the_data_and_goes_on()
    {
        api.Lists.Enqueue(() => Page("10", null, "a"));
        api.Watches.Enqueue([Changed(WatchEventType.Added, "b", "11"), new IOException("connection reset"),]);

        await RunUntilIdle();

        Assert.Equal(["list", "watch 10", "watch 11",], api.Calls);
        Assert.Equal(["InitialAdded a", "Initialized", "Added b", "Error Transport 1",], events.Log);
    }

    [Fact]
    public async Task Failed_page_is_read_again_without_starting_over()
    {
        api.Lists.Enqueue(() => Page("10", "page2", "a"));
        api.Lists.Enqueue(() => throw Unavailable);
        api.Lists.Enqueue(() => Page("10", null, "b"));

        await RunUntilIdle();

        Assert.Equal(["list", "list page2", "list page2", "watch 10",], api.Calls);
        Assert.Equal(
            ["InitialAdded a", "Error ServerTransient 1", "InitialAdded b", "Initialized",],
            events.Log
        );
    }

    // an object deleted between the two lists would stay forever if the first pages were kept
    [Theory]
    [InlineData(410, "Flushed", "Error Gone 1")]
    [InlineData(403, "Error Forbidden 1", "Flushed")]
    public async Task Incomplete_list_is_dropped_before_the_next_one(int statusCode, string first, string second)
    {
        api.Lists.Enqueue(() => Page("10", "page2", "a"));
        api.Lists.Enqueue(() => throw Status(statusCode));
        api.Lists.Enqueue(() => Page("20", null, "b"));

        await RunUntilIdle();

        Assert.Equal(["list", "list page2", "list", "watch 20",], api.Calls);
        Assert.Equal(["InitialAdded a", first, second, "InitialAdded b", "Initialized",], events.Log);
    }

    [Fact]
    public async Task Failures_in_a_row_are_counted_until_something_works()
    {
        api.Lists.Enqueue(() => throw Unavailable);
        api.Lists.Enqueue(() => throw Unavailable);
        api.Lists.Enqueue(() => Page("10", null));
        api.Watches.Enqueue([Unavailable,]);

        await RunUntilIdle();

        Assert.Equal(
            [
                "Error ServerTransient 1", "Error ServerTransient 2", "Initialized", "Error ServerTransient 1",
            ],
            events.Log
        );
    }

    // the first 410 lists again at once, so only the count makes the next ones wait (WatchRetryPolicy)
    [Fact]
    public async Task List_that_expires_again_and_again_is_counted()
    {
        for (int i = 0; i < 3; i++)
        {
            api.Lists.Enqueue(() => Page("10", "page2"));
            api.Lists.Enqueue(() => throw Gone);
        }

        await RunUntilIdle();

        Assert.Equal(["Error Gone 1", "Error Gone 2", "Error Gone 3",], events.Log.Where(x => x.StartsWith("Error")));
    }

    [Fact]
    public async Task Watch_that_expires_after_each_list_is_counted()
    {
        for (int i = 0; i < 2; i++)
        {
            api.Lists.Enqueue(() => Page("10", null));
            api.Watches.Enqueue([Gone,]);
        }

        await RunUntilIdle();

        Assert.Equal(["Error Gone 1", "Error Gone 2",], events.Log.Where(x => x.StartsWith("Error")));
    }

    [Fact]
    public async Task Working_watch_ends_the_count_of_the_expired_ones()
    {
        api.Lists.Enqueue(() => Page("10", null));
        api.Watches.Enqueue([Gone,]);
        api.Lists.Enqueue(() => Page("20", null));
        api.Watches.Enqueue([Changed(WatchEventType.Added, "a", "21"), Gone,]);

        await RunUntilIdle();

        Assert.Equal(["Error Gone 1", "Error Gone 1",], events.Log.Where(x => x.StartsWith("Error")));
    }

    [Fact]
    public async Task Malformed_object_is_skipped_and_the_others_go_on()
    {
        api.Lists.Enqueue(() => Page("10", null, "a") with { Malformed = [Malformed("bad1", "9"),], });
        api.Watches.Enqueue(
            [
                new WatchEvent<V1Namespace> { Type = WatchEventType.Modified, Malformed = Malformed("bad2", "11"), },
                Changed(WatchEventType.Added, "b", "12"),
            ]
        );

        await RunUntilIdle();

        Assert.Equal(["InitialAdded a", "Skipped bad1", "Initialized", "Skipped bad2", "Added b",], events.Log);
        Assert.Equal("watch 12", api.Calls[^1]);
    }

    // if the watch ends right after it, the malformed object must not come again and again
    [Fact]
    public async Task Malformed_object_moves_the_version()
    {
        api.Lists.Enqueue(() => Page("10", null));
        api.Watches.Enqueue(
            [new WatchEvent<V1Namespace> { Type = WatchEventType.Added, Malformed = Malformed("bad", "11"), },]
        );

        await RunUntilIdle();

        Assert.Equal(["list", "watch 10", "watch 11",], api.Calls);
    }

    [Fact]
    public async Task Stopped_session_drops_its_data()
    {
        api.Lists.Enqueue(() => Page("10", null, "a"));
        using KubernetesWatchSession<V1NamespaceList, V1Namespace> session = Session();
        await StartAndWait(session);
        Assert.True(session.IsRunning);

        await session.Stop(TestContext.Current.CancellationToken);

        Assert.False(session.IsRunning);
        Assert.Equal(["InitialAdded a", "Initialized", "Flushed",], events.Log);
    }

    [Theory]
    [InlineData(null, 100)]
    [InlineData(20, 20)]
    [InlineData(0, 100)]
    public async Task Page_size_can_be_set_per_type(int? configured, int expected)
    {
        api.Lists.Enqueue(() => Page("10", null));
        Dictionary<string, int> sizes = configured is { } size ? new() { ["KUBERNETESNAMESPACE"] = size, } : [];

        await RunUntilIdle(new WatchersOptions { ResourceListPageSize = 100, ResourceListPageSizes = sizes, });

        Assert.Equal(expected, api.PageSize);
    }

    private async Task RunUntilIdle(WatchersOptions? options = null)
    {
        using KubernetesWatchSession<V1NamespaceList, V1Namespace> session = Session(options);
        await StartAndWait(session);
        string[] published = [.. events.Log,];

        await session.Stop(TestContext.Current.CancellationToken);

        // without the events of the stop
        events.Log.Clear();
        events.Log.AddRange(published);
    }

    private async Task StartAndWait(KubernetesWatchSession<V1NamespaceList, V1Namespace> session)
    {
        session.Start(TestContext.Current.CancellationToken);
        await api.Idle.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    private KubernetesWatchSession<V1NamespaceList, V1Namespace> Session(WatchersOptions? options = null)
    {
        // no waiting between the attempts
        IWatchRetryPolicy retryPolicy = Substitute.For<IWatchRetryPolicy>();
        retryPolicy.GetDelay(Arg.Any<WatchFailure>()).Returns(TimeSpan.Zero);

        return new KubernetesWatchSession<V1NamespaceList, V1Namespace>(
            new WatcherScope(),
            api,
            events,
            new NoThrottle(),
            new WatchFailureClassifier(),
            retryPolicy,
            new KnownKubernetesTypeFactory(),
            Options.Create(options ?? new WatchersOptions()),
            NullLogger<KubernetesWatchSession<V1NamespaceList, V1Namespace>>.Instance
        );
    }

    private static KubernetesException Status(int code) => new(new V1Status { Code = code, });

    private static MalformedObject Malformed(string name, string resourceVersion) =>
        new(name, name, null, resourceVersion, new InvalidOperationException());

    private static ResourcePage<V1Namespace> Page(string resourceVersion, string? token, params string[] names) =>
        new([.. names.Select(x => Object(x, "1")),], [], token, resourceVersion);

    private static WatchEvent<V1Namespace> Changed(WatchEventType type, string? name, string resourceVersion) => new()
    {
        Type = type,
        Object = Object(name, resourceVersion),
    };

    private static V1Namespace Object(string? name, string resourceVersion) => new()
    {
        Metadata = new V1ObjectMeta { Name = name, ResourceVersion = resourceVersion, },
    };

    private sealed class FakeApiServer : IKubernetesResourceWatch<V1NamespaceList, V1Namespace>
    {
        private readonly TaskCompletionSource idle = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<string> Calls { get; } = [];
        public Queue<Func<ResourcePage<V1Namespace>>> Lists { get; } = [];

        // each watch: its events, or an exception that breaks it
        public Queue<object[]> Watches { get; } = [];
        public int PageSize { get; private set; }
        public Task Idle => idle.Task;

        public async Task<ResourcePage<V1Namespace>> GetInitialResources(
            WatcherScope scope,
            string? continueToken,
            int pageSize,
            CancellationToken cancellationToken = default
        )
        {
            Calls.Add($"list {continueToken}".TrimEnd());
            PageSize = pageSize;

            if (!Lists.TryDequeue(out Func<ResourcePage<V1Namespace>>? answer))
            {
                await WaitForStop(cancellationToken);
            }

            return answer!();
        }

        public async IAsyncEnumerable<WatchEvent<V1Namespace>> GetWatchList(
            WatcherScope scope,
            string? resourceVersion,
            int timeoutSeconds,
            [EnumeratorCancellation] CancellationToken cancellationToken = default
        )
        {
            Calls.Add($"watch {resourceVersion}");

            if (!Watches.TryDequeue(out object[]? script))
            {
                await WaitForStop(cancellationToken);
            }

            foreach (object item in script ?? [])
            {
                yield return item is Exception exception ? throw exception : (WatchEvent<V1Namespace>)item;
            }
        }

        private Task WaitForStop(CancellationToken ctx)
        {
            idle.TrySetResult();

            return Task.Delay(Timeout.Infinite, ctx);
        }
    }

    private sealed class EventLog : IKubernetesEventPublisher<V1Namespace>
    {
        public List<string> Log { get; } = [];

        public Task Publish(
            WatcherScope scope,
            PipelineEventType eventType,
            CancellationToken ctx,
            V1Namespace? kubernetesObject = null,
            WatchFailure? failure = null,
            MalformedObject? malformed = null
        )
        {
            string detail = failure is null ? kubernetesObject?.Metadata.Name ?? malformed?.Name ?? string.Empty
                : $"{failure.Category} {failure.ConsecutiveFailures}";
            Log.Add($"{eventType} {detail}".TrimEnd());

            return Task.CompletedTask;
        }
    }

    private sealed class NoThrottle : IKubernetesWatchSessionThrottle
    {
        public Task<T> Run<T>(
            Func<CancellationToken, Task<T>> work,
            Func<Task> onThrottled,
            CancellationToken ctx = default
        ) => work(ctx);
    }
}