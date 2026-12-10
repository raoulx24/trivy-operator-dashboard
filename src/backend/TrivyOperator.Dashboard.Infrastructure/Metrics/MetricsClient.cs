using System.Diagnostics.Metrics;
using TrivyOperator.Dashboard.Application.Metrics;
using TrivyOperator.Dashboard.Application.Metrics.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.Metrics;

public class MetricsClient : IMetricsClient
{
    private readonly Meter meter;

    public MetricsClient(MetricsMeter metricsMeter)
    {
        meter = metricsMeter.Meter;
        AppName = metricsMeter.Prefix;

        WatcherProcessedMessagesCounter = meter.CreateCounter<long>(
            $"{AppName}.watcher.processed_messages.count",
            "events",
            "Counts the total number of processed messages in watcher."
        );
    }

    public string AppName { get; }

    public Counter<long> WatcherProcessedMessagesCounter { get; }

    public void CreateObservableGauge(
        string name,
        Func<IEnumerable<Measurement<long>>> observeValues,
        string? unit,
        string? description
    ) => meter.CreateObservableGauge(name, observeValues, unit, description);
}
