using StackExchange.Redis;
using System.Collections.Frozen;
using System.Text.Json;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.Distributed.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Models;
using TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Serializations;

namespace TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Stores;

// Redis layout
// - dl:digests  hash; field = digest, value = DigestLifetimePersistenceModel as JSON
// a merge reads the field, merges in memory and writes it back only if the field is still what was read (a
// conditional transaction), retried a few times on conflict; an unchanged lifetime is not written
public sealed class DistributedCacheDigestLifetimeStore(
    IDistributedCacheExecutor executor,
    ILogger<DistributedCacheDigestLifetimeStore> logger
) : IDigestLifetimeStore
{
    public const string LifetimesKey = "dl:digests";

    private const int MaxMergeAttempts = 5;

    private static readonly RedisKey Key = LifetimesKey;

    public bool IsEnabled => true;

    public async Task<IReadOnlyDictionary<Digest, DigestLifetime>> GetAllAsync(CancellationToken ctx = default) =>
        await executor.ExecuteAsync(
            async db =>
            {
                HashEntry[] entries = await db.HashGetAllAsync(Key);
                Dictionary<Digest, DigestLifetime> result = new(entries.Length);

                foreach (HashEntry entry in entries)
                {
                    Digest digest = new(entry.Name.ToString());

                    if (Deserialize(digest, entry.Value) is { } lifetime)
                    {
                        result[digest] = lifetime;
                    }
                }

                return (IReadOnlyDictionary<Digest, DigestLifetime>)result;
            },
            ctx
        );

    public async Task MergeAsync(IReadOnlyCollection<DigestLifetime> lifetimes, CancellationToken ctx = default)
    {
        if (lifetimes.Count == 0)
        {
            return;
        }

        // one lifetime per digest: several for the same digest are merged first
        DigestLifetime[] merged =
        [
            .. lifetimes.GroupBy(x => x.Digest).Select(g => g.Aggregate((a, b) => a.Merge(b))),
        ];

        await MergeEachAsync(
            [
                .. merged.Select(lifetime => (lifetime.Digest,
                    (Func<DigestLifetime?, DigestLifetime>)(existing =>
                        existing is null ? lifetime : existing.Merge(lifetime)))
                ),
            ],
            ctx
        );
    }

    public async Task<int> DeleteAsync(IReadOnlyCollection<Digest> digests, CancellationToken ctx = default)
    {
        if (digests.Count == 0)
        {
            return 0;
        }

        RedisValue[] fields = [.. digests.Select(static x => (RedisValue)x.Value),];

        // a digest seen again between the caller's read and this delete is removed anyway; it comes back with its next
        // sighting (with that moment as its first seen one: acceptable for a digest not seen for the whole retention)
        return (int)await executor.ExecuteAsync(db => db.HashDeleteAsync(Key, fields), ctx);
    }

    // merge: the stored lifetime (null when the digest is not stored) -> the one to store
    private async Task MergeEachAsync(
        (Digest Digest, Func<DigestLifetime?, DigestLifetime> Merge)[] merges,
        CancellationToken ctx
    ) => await executor.ExecuteAsync(
        async db =>
        {
            // the stored values in one round trip; a conflict re-reads only its own field
            RedisValue[] stored = await db.HashGetAsync(Key, [.. merges.Select(x => (RedisValue)x.Digest.Value),]);

            for (int i = 0; i < merges.Length; i++)
            {
                ctx.ThrowIfCancellationRequested();
                await MergeOneAsync(db, merges[i].Digest, merges[i].Merge, stored[i]);
            }
        },
        ctx
    );

    private async Task MergeOneAsync(
        IDatabase db,
        Digest digest,
        Func<DigestLifetime?, DigestLifetime> merge,
        RedisValue stored
    )
    {
        string field = digest.Value;

        for (int attempt = 1; attempt <= MaxMergeAttempts; attempt++)
        {
            DigestLifetime? existing = stored.IsNullOrEmpty ? null : Deserialize(digest, stored);

            DigestLifetime result = merge(existing);
            string value = Serialize(result);

            if (!stored.IsNullOrEmpty && value == stored.ToString())
            {
                return;
            }

            // conditional on the value read, so a concurrent write is not overwritten blindly
            ITransaction transaction = db.CreateTransaction();
            transaction.AddCondition(
                stored.IsNull ? Condition.HashNotExists(Key, field) : Condition.HashEqual(Key, field, stored)
            );
            _ = transaction.HashSetAsync(Key, field, value);

            if (await transaction.ExecuteAsync())
            {
                return;
            }

            stored = await db.HashGetAsync(Key, field);
        }

        logger.LogWarning(
            "The lifetime of digest {digest} was not merged: it changed concurrently {attempts} times",
            field,
            MaxMergeAttempts
        );
    }

    // ------------------------------------------------------------------------
    // Mapping
    // ------------------------------------------------------------------------

    private DigestLifetime? Deserialize(Digest digest, RedisValue value)
    {
        DigestLifetimePersistenceModel? model;

        try
        {
            model = JsonSerializer.Deserialize(
                value.ToString(),
                DigestLifetimeJsonContext.Default.DigestLifetimePersistenceModel
            );
        }
        catch (JsonException ex)
        {
            logger.LogError(
                ex,
                "The lifetime of digest {digest} in {distributedCacheKey} could not be deserialized",
                digest.Value,
                LifetimesKey
            );
            return null;
        }

        if (model is null)
        {
            return null;
        }

        Dictionary<ImageTagKey, TagSighting> tags = [];

        foreach (TagSightingPersistenceModel tag in model.Tags ?? [])
        {
            ImageTagKey key = new(
                new ImageRepositoryKey(new ImageRegistry(tag.Registry), new ImageRepository(tag.Repository)),
                new ImageTag(tag.Tag)
            );

            tags[key] = new TagSighting(
                ToTimestamp(tag.ClusterFirstSeenAt),
                ToTimestamp(tag.ClusterLastSeenAt),
                ToTimestamp(tag.RegistryFirstSeenAt),
                ToTimestamp(tag.RegistryLastSeenAt)
            );
        }

        return new DigestLifetime(
            digest,
            ToTimestamp(model.ClusterFirstSeenAt),
            ToTimestamp(model.ClusterLastSeenAt),
            tags,
            model.Manifests is { Length: > 0, } manifests ? manifests.Select(static x => new Digest(x)).ToFrozenSet()
                : DigestLifetime.NoManifests
        );
    }

    private static string Serialize(DigestLifetime lifetime)
    {
        DigestLifetimePersistenceModel model = new(
            lifetime.ClusterFirstSeenAt?.Value,
            lifetime.ClusterLastSeenAt?.Value,
            [
                .. lifetime.Tags.OrderBy(x => x.Key.Repository.Registry.Value, StringComparer.Ordinal)
                    .ThenBy(x => x.Key.Repository.Repo.Value, StringComparer.Ordinal)
                    .ThenBy(x => x.Key.Tag.Value, StringComparer.Ordinal)
                    .Select(x => new TagSightingPersistenceModel(
                            x.Key.Repository.Registry.Value,
                            x.Key.Repository.Repo.Value,
                            x.Key.Tag.Value,
                            x.Value.ClusterFirstSeenAt?.Value,
                            x.Value.ClusterLastSeenAt?.Value,
                            x.Value.RegistryFirstSeenAt?.Value,
                            x.Value.RegistryLastSeenAt?.Value
                        )
                    ),
            ],
            lifetime.Manifests.Count == 0 ? null :
            [
                .. lifetime.Manifests.Select(static x => x.Value).Order(StringComparer.Ordinal),
            ]
        );

        return JsonSerializer.Serialize(model, DigestLifetimeJsonContext.Default.DigestLifetimePersistenceModel);
    }

    private static Timestamp? ToTimestamp(DateTime? value) => value is null ? null : new Timestamp(value.Value);
}
