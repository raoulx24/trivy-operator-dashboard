namespace TrivyOperator.Dashboard.Application.Shared.EventPipeline.EventProcessors.Abstractions;

public interface IEventProcessor<in TEvent>
{
    // the stage of the processor (see EventProcessorPriorities); read once, when the dispatcher is created
    int Priority => EventProcessorPriorities.Store;

    Task ProcessEvent(TEvent pipeEvent, CancellationToken ctx = default);
}
