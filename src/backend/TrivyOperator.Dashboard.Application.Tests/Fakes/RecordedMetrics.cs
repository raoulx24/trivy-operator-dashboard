using System.Diagnostics.Metrics;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

// the measurements of the meters made with it, as "instrument tag=value tag=value +count"
internal sealed class RecordedMetrics : IMeterFactory
{
    private readonly MeterListener listener = new();
    private readonly List<Meter> meters = [];

    public RecordedMetrics()
    {
        listener.InstrumentPublished = (instrument, x) =>
        {
            if (meters.Contains(instrument.Meter))
            {
                x.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            {
                string text = string.Concat(tags.ToArray().Select(x => $" {x.Key}={x.Value}"));
                Values.Add($"{instrument.Name}{text} +{value}");
            }
        );
        listener.Start();
    }

    public List<string> Values { get; } = [];

    public Meter Create(MeterOptions options)
    {
        Meter meter = new(options);
        meters.Add(meter);

        return meter;
    }

    public void Dispose()
    {
        listener.Dispose();
        meters.ForEach(x => x.Dispose());
    }
}