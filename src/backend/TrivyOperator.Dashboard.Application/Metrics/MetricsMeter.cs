using System.Diagnostics.Metrics;

namespace TrivyOperator.Dashboard.Application.Metrics;

// the one meter of the app ("{prefix}.metrics", the name the OpenTelemetry metrics listen to), created through the
// IMeterFactory of the host; the metrics classes of the features create their instruments on it
// - always registered: without a listener (OpenTelemetry disabled) the instruments record nothing
public sealed class MetricsMeter
{
    public MetricsMeter(IMeterFactory meterFactory, string prefix)
    {
        Prefix = prefix;
        Meter = meterFactory.Create($"{prefix}.metrics");
    }

    public Meter Meter { get; }

    // the start of the instrument names: "{prefix}.{feature}.{name}"
    public string Prefix { get; }
}
