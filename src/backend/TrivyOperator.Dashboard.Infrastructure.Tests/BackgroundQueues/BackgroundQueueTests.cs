using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Infrastructure.BackgroundQueues;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.BackgroundQueues;

// the queue holds two entries
public sealed class BackgroundQueueTests
{
    private readonly BackgroundQueue<string> queue = new(
        Options.Create(new BackgroundQueueOptions { Capacity = 2, }),
        NullLogger<BackgroundQueue<string>>.Instance
    );

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    // no event is lost: the watcher waits
    [Fact]
    public async Task Full_queue_makes_the_writer_wait()
    {
        queue.StartQueue();
        await queue.QueueBackgroundWorkItemAsync("one", Ctx);
        await queue.QueueBackgroundWorkItemAsync("two", Ctx);
        Task third = queue.QueueBackgroundWorkItemAsync("three", Ctx).AsTask();
        Assert.False(third.IsCompleted);

        Assert.Equal("one", await queue.DequeueAsync(Ctx));
        await third.WaitAsync(TimeSpan.FromSeconds(30), Ctx);

        Assert.Equal(["two", "three",], [await queue.DequeueAsync(Ctx), await queue.DequeueAsync(Ctx),]);
    }

    [Fact]
    public async Task Cancelled_writer_leaves_nothing_behind()
    {
        using CancellationTokenSource stop = new();
        queue.StartQueue();
        await queue.QueueBackgroundWorkItemAsync("one", Ctx);
        await queue.QueueBackgroundWorkItemAsync("two", Ctx);
        Task stopped = queue.QueueBackgroundWorkItemAsync("stopped", stop.Token).AsTask();

        await stop.CancelAsync();
        await stopped;
        await queue.DequeueAsync(Ctx);
        await queue.QueueBackgroundWorkItemAsync("three", Ctx);

        Assert.Equal(["two", "three",], [await queue.DequeueAsync(Ctx), await queue.DequeueAsync(Ctx),]);
    }

    [Fact]
    public async Task Cancelled_reader_gets_nothing()
    {
        using CancellationTokenSource stop = new();
        queue.StartQueue();
        Task<string?> reader = queue.DequeueAsync(stop.Token).AsTask();
        Assert.False(reader.IsCompleted);

        await stop.CancelAsync();

        Assert.Null(await reader);
    }

    [Fact]
    public async Task Second_start_keeps_the_entries()
    {
        queue.StartQueue();
        await queue.QueueBackgroundWorkItemAsync("one", Ctx);

        queue.StartQueue();

        Assert.Equal("one", await queue.DequeueAsync(Ctx).AsTask().WaitAsync(TimeSpan.FromSeconds(30), Ctx));
    }

    [Fact]
    public async Task Queue_must_be_started_first()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => queue.QueueBackgroundWorkItemAsync("one", Ctx).AsTask());
        await Assert.ThrowsAsync<ArgumentNullException>(() => queue.DequeueAsync(Ctx).AsTask());
    }
}