using TrivyOperator.Dashboard.Application.Shared.BackgroundQueues.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.EventPipeline.EventDispatchers.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.EventPipeline.EventProcessors.Abstractions;

namespace TrivyOperator.Dashboard.Application.Shared.EventPipeline.EventDispatchers;

public class EventDispatcher<TResource, TEvent>(
    IEnumerable<IEventProcessor<TEvent>> services,
    IBackgroundQueue<TEvent> backgroundQueue,
    ILogger<EventDispatcher<TResource, TEvent>> logger
) : IEventDispatcher<TResource>
{
    // the stages, by priority (the lower first); the processors of a stage keep their registration order
    private readonly IEventProcessor<TEvent>[][] stages = services
        .GroupBy(service => service.Priority)
        .OrderBy(stage => stage.Key)
        .Select(stage => stage.ToArray())
        .ToArray();

    private readonly Lock startLock = new();

    // started once per process: the loop ends only on the host's stopping token, so no restart is needed
    private bool isQueueProcessingStarted;

    public void StartEventsProcessing(CancellationToken ctx = default)
    {
        // only the start is claimed under the lock: the loop itself starts outside it, as its synchronous part
        // can already process the events waiting in the queue
        // (the channel is SingleReader, so two concurrent starts must never both win)
        bool alreadyStarted;
        lock (startLock)
        {
            alreadyStarted = isQueueProcessingStarted;
            isQueueProcessingStarted = true;
        }

        if (alreadyStarted)
        {
            logger.LogWarning(
                "Event Dispatcher for {resourceType} already started. Ignoring start request...",
                typeof(TResource).Name
            );
            return;
        }

        logger.LogInformation(
            "Event Dispatcher for {resourceType} is starting.",
            typeof(TResource).Name
        );
        Task dispatcherQueueProcessor = ProcessChannelMessages(ctx);

        // nobody awaits the loop: a fault would otherwise be silent, and the events of this type would stop flowing
        dispatcherQueueProcessor.ContinueWith(
            task => logger.LogCritical(
                task.Exception,
                "Event Dispatcher for {resourceType} stopped unexpectedly. Its events are no longer processed.",
                typeof(TResource).Name
            ),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
    }

    private async Task ProcessChannelMessages(CancellationToken ctx = default)
    {
        while (!ctx.IsCancellationRequested)
        {
            // a dequeue failure (queue not started, channel closed) does not go away on retry: it is not caught here,
            // so the loop faults once (logged by the continuation in StartEventsProcessing) instead of spinning
            TEvent? pipeEvent = await backgroundQueue.DequeueAsync(ctx);

            if (ctx.IsCancellationRequested)
            {
                break;
            }

            // the queue returns null on cancellation (handled above) and on a failure it already logged
            if (pipeEvent is null)
            {
                throw new InvalidOperationException(
                    $"The background queue for {typeof(TResource).Name} returned no event without a cancellation."
                );
            }

            // stage after stage; a failing stage does not stop the next ones (ProcessStage logs its own errors)
            foreach (IEventProcessor<TEvent>[] stage in stages)
            {
                await ProcessStage(stage, pipeEvent, ctx);
            }
        }
    }

    private async Task ProcessStage(IEventProcessor<TEvent>[] stage, TEvent pipeEvent, CancellationToken ctx)
    {
        // await rethrows only the first exception: the others are read from the WhenAll task
        Task allProcessors = Task.WhenAll(stage.Select(processor => StartProcessor(processor, pipeEvent, ctx)));
        try
        {
            await allProcessors;
        }
        catch (Exception ex)
        {
            IEnumerable<Exception> exceptions = allProcessors.Exception?.InnerExceptions ?? [ex];
            foreach (Exception exception in exceptions)
            {
                logger.LogError(
                    exception,
                    "An error occurred while processing the event for {resourceType}.",
                    typeof(TResource).Name
                );
            }
        }
    }

    // a processor that throws before returning its task (not async) would stop the Select,
    // so the processors after it would not run: the throw becomes a faulted task instead
    private static Task StartProcessor(IEventProcessor<TEvent> processor, TEvent pipeEvent, CancellationToken ctx)
    {
        try
        {
            return processor.ProcessEvent(pipeEvent, ctx);
        }
        catch (Exception ex)
        {
            return Task.FromException(ex);
        }
    }
}

