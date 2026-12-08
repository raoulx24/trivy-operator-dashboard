using StackExchange.Redis;
using System.Globalization;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Entities;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.Distributed.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Migrations;

// builds the digest lifetimes from what the vulnerability reports history kept:
// - the digest first seen hash (vr:digests:firstSeenAt, no longer written): the cluster first seen moment
// - the snapshots' index (one image per digest, the first one seen): the tag, the tag's first / last seen moments and
//   the digest's last seen moment
// a digest with no first seen entry takes its snapshots' earliest first seen; one with no snapshot (retention) takes
// its first seen moment as its last seen one
// merged (not overwritten), so a run that failed half way can run again; the old hash is deleted at the end
public sealed class DigestLifetimeV1Migration(
    IDistributedCacheExecutor executor,
    IVulnerabilityReportsHistoryStore historyStore,
    IDigestLifetimeStore lifetimeStore,
    ILogger<DigestLifetimeV1Migration> logger
) : IPersistenceMigration
{
    // the key the history store used (DistributedCacheKeyExtensions.DigestsFirstSeenAtKey, removed)
    private const string DigestsFirstSeenAtKey = "vr:digests:firstSeenAt";

    private const int MergeBatchSize = 500;

    // after VulnerabilityReportsHistoryV2Migration (10), which may write the old hash
    public uint Order => 20;
    public string Name => "DigestLifetimeV1Migration";

    public async Task RunAsync(CancellationToken ctx = default)
    {
        IReadOnlyDictionary<Digest, Timestamp> firstSeen = await GetDigestsFirstSeenAtAsync(ctx);
        HashSet<Digest> digests = [.. firstSeen.Keys, .. await historyStore.GetDigests(ctx),];

        List<DigestLifetime> batch = [];
        int written = 0;

        foreach (Digest digest in digests)
        {
            ctx.ThrowIfCancellationRequested();

            IReadOnlyList<SnapshotIndexEntry> snapshots = await historyStore.GetSnapshotIndexesAsync(digest, ctx);
            DigestLifetime? lifetime = ToLifetime(
                digest,
                firstSeen.TryGetValue(digest, out Timestamp at) ? at : null,
                snapshots
            );

            if (lifetime is null)
            {
                continue;
            }

            batch.Add(lifetime);

            if (batch.Count >= MergeBatchSize)
            {
                await lifetimeStore.MergeAsync(batch, ctx);
                written += batch.Count;
                batch.Clear();
            }
        }

        await lifetimeStore.MergeAsync(batch, ctx);
        written += batch.Count;

        await executor.ExecuteAsync(db => db.KeyDeleteAsync(DigestsFirstSeenAtKey), ctx);

        logger.LogInformation(
            "Digest lifetimes migrated: {written} digests ({firstSeen} with a first seen moment, {digests} in all)",
            written,
            firstSeen.Count,
            digests.Count
        );
    }

    private static DigestLifetime? ToLifetime(
        Digest digest,
        Timestamp? firstSeenAt,
        IReadOnlyList<SnapshotIndexEntry> snapshots
    )
    {
        Timestamp? first = firstSeenAt ?? (snapshots.Count > 0 ? snapshots.Min(x => x.FirstSeenAt) : null);

        if (first is null)
        {
            return null;
        }

        Timestamp last = snapshots.Count > 0 ? snapshots.Max(x => x.LastSeenAt) : first.Value;
        Dictionary<ImageTagKey, TagSighting> tags = [];

        foreach (SnapshotIndexEntry snapshot in snapshots)
        {
            if (!ImageUpdateSubject.TryFrom(
                    snapshot.HistoryMetadata.ImageMeta,
                    digest,
                    out ImageUpdateSubject subject
                ) ||
                subject.TagKey is not { } key)
            {
                continue;
            }

            TagSighting sighting = TagSighting.SeenInCluster(snapshot.FirstSeenAt, snapshot.LastSeenAt);
            tags[key] = tags.TryGetValue(key, out TagSighting? existing) ? existing.Merge(sighting) : sighting;
        }

        return new DigestLifetime(
            digest,
            first.Value,
            last >= first.Value ? last : first.Value,
            tags,
            DigestLifetime.NoManifests
        );
    }

    private async Task<IReadOnlyDictionary<Digest, Timestamp>> GetDigestsFirstSeenAtAsync(CancellationToken ctx) =>
        await executor.ExecuteAsync(
            async db =>
            {
                HashEntry[] entries = await db.HashGetAllAsync(DigestsFirstSeenAtKey);
                Dictionary<Digest, Timestamp> result = new(entries.Length);

                foreach (HashEntry entry in entries)
                {
                    if (entry.Value.IsNullOrEmpty ||
                        !DateTime.TryParse(
                            entry.Value.ToString(),
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.RoundtripKind,
                            out DateTime at
                        ))
                    {
                        logger.LogWarning(
                            "First seen moment of digest {digest} in {distributedCacheKey} is empty or invalid. Skipping",
                            entry.Name.ToString(),
                            DigestsFirstSeenAtKey
                        );
                        continue;
                    }

                    result[new Digest(entry.Name.ToString())] = new Timestamp(at);
                }

                return (IReadOnlyDictionary<Digest, Timestamp>)result;
            },
            ctx
        );
}
