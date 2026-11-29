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

    private Task? dispatcherQueueProcessor;
    private bool IsQueueProcessingStarted => !dispatcherQueueProcessor?.IsCanceled ?? false;

    public void StartEventsProcessing(CancellationToken ctx = default)
    {
        if (IsQueueProcessingStarted)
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
        dispatcherQueueProcessor = ProcessChannelMessages(ctx);
    }

    private async Task ProcessChannelMessages(CancellationToken ctx = default)
    {
        while (!ctx.IsCancellationRequested)
        {
            try
            {
                TEvent? pipeEvent = await backgroundQueue.DequeueAsync(ctx);

                if (pipeEvent is null)
                {
                    if (!ctx.IsCancellationRequested)
                    {
                        logger.LogWarning("Received null event. Ignoring...");
                    }

                    continue;
                }

                if (ctx.IsCancellationRequested)
                {
                    break;
                }

                // stage after stage; a failing stage does not stop the next ones
                foreach (IEventProcessor<TEvent>[] stage in stages)
                {
                    await ProcessStage(stage, pipeEvent, ctx);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Error processing event for {resourceType}.",
                    typeof(TResource).Name
                );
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

