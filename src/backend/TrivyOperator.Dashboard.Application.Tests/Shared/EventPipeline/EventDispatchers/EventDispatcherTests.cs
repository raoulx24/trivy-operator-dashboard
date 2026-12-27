using Microsoft.Extensions.Logging;
using NSubstitute;
using System.Collections.Concurrent;
using TrivyOperator.Dashboard.Application.Shared.BackgroundQueues.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.EventPipeline.EventDispatchers;
using TrivyOperator.Dashboard.Application.Shared.EventPipeline.EventProcessors.Abstractions;

namespace TrivyOperator.Dashboard.Application.Tests.Shared.EventPipeline.EventDispatchers;

// each processor writes "name:event" to the log when it is done
public sealed class EventDispatcherTests : IDisposable
{
    private readonly ConcurrentQueue<string> log = [];

    private readonly ILogger<EventDispatcher<object, string>> logger =
        Substitute.For<ILogger<EventDispatcher<object, string>>>();

    private readonly EventQueue queue = new("1", "2");
    private readonly CancellationTokenSource stopping = new();

    public void Dispose() => stopping.Dispose();

    // the reports need the details, so the details are stored first, whatever the order of registration
    [Fact]
    public async Task Stages_run_one_after_the_other()
    {
        await Run(
            Processor("store", 50),
            Processor("details", 10, async _ => await Task.Yield())
        );

        Assert.Equal(["details:1", "store:1", "details:2", "store:2",], log);
    }

    [Fact]
    public async Task Processors_of_a_stage_run_at_the_same_time()
    {
        TaskCompletionSource secondStarted = new();

        await Run(
            Processor("waits for the second", 50, _ => secondStarted.Task),
            Processor(
                "second",
                50,
                _ =>
                {
                    secondStarted.TrySetResult();
                    return Task.CompletedTask;
                }
            )
        );

        Assert.Equal(4, log.Count);
    }

    // true: it throws before it returns a task
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Failing_processor_does_not_stop_the_others(bool failsToStart)
    {
        Exception failure = new InvalidOperationException("failed");

        await Run(
            Processor("failing", 10, _ => failsToStart ? throw failure : Task.FromException(failure)),
            Processor("same stage", 10),
            Processor("next stage", 50)
        );

        Assert.Equal(["same stage:1", "next stage:1", "same stage:2", "next stage:2",], log);
        Assert.Equal(2, Logged(LogLevel.Error));
    }

    [Fact]
    public async Task Every_failure_of_a_stage_is_logged()
    {
        await Run(
            Processor("one", 50, _ => Task.FromException(new InvalidOperationException("one"))),
            Processor("two", 50, _ => Task.FromException(new InvalidOperationException("two")))
        );

        Assert.Equal(4, Logged(LogLevel.Error));
    }

    // two loops would process the events of one object out of order
    [Fact]
    public async Task Second_start_is_ignored()
    {
        EventDispatcher<object, string> dispatcher = new([Processor("store", 50),], queue, logger);

        dispatcher.StartEventsProcessing(stopping.Token);
        await queue.Drained.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        dispatcher.StartEventsProcessing(stopping.Token);

        Assert.Equal(1, queue.Waiting);
        Assert.Equal(["store:1", "store:2",], log);
    }

    // without this line, the events of a type would stop without a trace
    [Fact]
    public async Task Broken_queue_is_logged_as_critical()
    {
        TaskCompletionSource logged = new();
        logger.When(x => x.Log(
                    LogLevel.Critical,
                    Arg.Any<EventId>(),
                    Arg.Any<Arg.AnyType>(),
                    Arg.Any<Exception?>(),
                    Arg.Any<Func<Arg.AnyType, Exception?, string>>()
                )
            )
            .Do(_ => logged.TrySetResult());
        IBackgroundQueue<string> broken = Substitute.For<IBackgroundQueue<string>>();
        broken.DequeueAsync(Arg.Any<CancellationToken>()).Returns(new ValueTask<string?>((string?)null));

        new EventDispatcher<object, string>([], broken, logger).StartEventsProcessing(stopping.Token);

        await logged.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    private async Task Run(params IEventProcessor<string>[] processors)
    {
        new EventDispatcher<object, string>(processors, queue, logger).StartEventsProcessing(stopping.Token);

        await queue.Drained.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await stopping.CancelAsync();
    }

    private IEventProcessor<string> Processor(string name, int priority, Func<string, Task>? work = null)
    {
        IEventProcessor<string> processor = Substitute.For<IEventProcessor<string>>();
        processor.Priority.Returns(priority);
        processor.ProcessEvent(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                {
                    string pipeEvent = call.Arg<string>();
                    Task task = work?.Invoke(pipeEvent) ?? Task.CompletedTask;

                    return Finish(task, $"{name}:{pipeEvent}");
                }
            );

        return processor;
    }

    private async Task Finish(Task work, string entry)
    {
        await work;
        log.Enqueue(entry);
    }

    private int Logged(LogLevel level) => logger.ReceivedCalls()
        .Count(x => x.GetMethodInfo().Name == nameof(ILogger.Log) && Equals(x.GetArguments()[0], level));

    // gives the events, then waits until the app stops
    private sealed class EventQueue(params string[] events) : IBackgroundQueue<string>
    {
        private readonly TaskCompletionSource drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Queue<string> remaining = new(events);

        public Task Drained => drained.Task;

        public int Waiting { get; private set; }

        public void StartQueue()
        {
        }

        public async ValueTask<string?> DequeueAsync(CancellationToken ctx = default)
        {
            if (remaining.TryDequeue(out string? next))
            {
                return next;
            }

            Waiting++;
            drained.TrySetResult();
            await Task.Delay(Timeout.Infinite, ctx).ContinueWith(_ => { }, TaskScheduler.Default);

            return null;
        }

        public ValueTask QueueBackgroundWorkItemAsync(string enqueuedObject, CancellationToken ctx = default) =>
            throw new NotSupportedException();
    }
}