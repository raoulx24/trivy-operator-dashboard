namespace TrivyOperator.Dashboard.Application.Shared.EventPipeline.EventProcessors.Abstractions;

// the stages of the event processing: the lower runs first, the processors of a stage run in parallel
// - the composition sets the priority of a processor, not the processor itself
public static class EventProcessorPriorities
{
    // the in-memory detail repositories, filled before the reports that reference them
    public const int Details = 10;

    // everything else: the report stores, the history, the watcher states, the metrics...; the default
    public const int Store = 50;
}
