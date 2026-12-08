using Microsoft.Extensions.Options;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Models;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Options;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Services.Abstractions;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Services;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.DigestLifetimes.Services;

public sealed class TagTimelineReader(IDigestLifetimeStore store, IOptionsMonitor<DigestLifetimeOptions> options)
    : ITagTimelineReader
{
    public bool IsEnabled => store.IsEnabled;

    public async Task<TagTimelines> Read(IReadOnlySet<Digest> running, CancellationToken ctx = default)
    {
        if (!store.IsEnabled)
        {
            return TagTimelines.None;
        }

        IReadOnlyDictionary<Digest, DigestLifetime> lifetimes = await store.GetAllAsync(ctx);

        // the range: from the later of the recording start and today minus the retention (0: no removal) to today
        Timestamp? recordingStartedAt = null;

        foreach (DigestLifetime lifetime in lifetimes.Values)
        {
            if (lifetime.ClusterFirstSeenAt is { } first &&
                (recordingStartedAt is not { } earliest || first < earliest))
            {
                recordingStartedAt = first;
            }
        }

        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        int retentionInDays = options.CurrentValue.RetentionInDays;
        DateOnly recordingStart = recordingStartedAt is { } started ? DateOnly.FromDateTime(started.Value) : today;
        DateOnly from = retentionInDays > 0 && today.AddDays(-retentionInDays) > recordingStart
            ? today.AddDays(-retentionInDays) : recordingStart;

        return new TagTimelines(
            from,
            recordingStartedAt,
            TagTimelineBuilder.Build(lifetimes, running).ToDictionary(static x => x.Tag)
        );
    }
}
