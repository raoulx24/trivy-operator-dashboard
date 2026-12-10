using System.Diagnostics.Metrics;
using TrivyOperator.Dashboard.Application.Metrics;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Metrics;

// the metrics of the image updates, per tag (not per running digest: the digests of one tag share its checks)
// - rebuilds: the tag points to another upstream digest than at the previous check (check A)
// - image updates: a newer tag of a level (patch, minor, major) appeared or moved on for the tag (check B)
// registry: of the tag (a handful of values)
public sealed class ImageUpdatesMetrics
{
    private readonly Counter<long> rebuildsCounter;
    private readonly Counter<long> imageUpdatesCounter;

    public ImageUpdatesMetrics(MetricsMeter metricsMeter)
    {
        rebuildsCounter = metricsMeter.Meter.CreateCounter<long>(
            $"{metricsMeter.Prefix}.image_updates.rebuilds.count",
            "tags",
            "Counts the tags whose upstream digest changed (rebuilt or retagged upstream), by registry."
        );

        imageUpdatesCounter = metricsMeter.Meter.CreateCounter<long>(
            $"{metricsMeter.Prefix}.image_updates.newer_tags.count",
            "tags",
            "Counts the newer tags that appeared for the running tags, by level and registry."
        );
    }

    public void RecordRebuild(ImageTagKey tag) =>
        rebuildsCounter.Add(1, new KeyValuePair<string, object?>("registry", tag.Repository.Registry.Value));

    // kind: patch, minor or major
    public void RecordNewerTag(ImageTagKey tag, string kind) =>
        imageUpdatesCounter.Add(
            1,
            new KeyValuePair<string, object?>("registry", tag.Repository.Registry.Value),
            new KeyValuePair<string, object?>("kind", kind)
        );
}
