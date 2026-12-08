using StackExchange.Redis;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Entities;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Infrastructure.History.Stores;

public static class DistributedCacheKeyExtensions
{
    public const string SnapshotKeyPrefix = "vr";

    // Digests History
    // same key as VulnerabilityReportsHistoryV2Migration.DigestsKey ("vr:namespaces" is the pre-2.0 namespace index)
    public const string DigestsKey = "vr:digests";

    // VR History
    private static string GetKey(this Snapshot s) => s.Key.GetKey();

    // change DistributedCacheVulnerabilityReportsHistoryStore.ParseSnapshotKey if this two changes
    private static string GetKey(this SnapshotKey sk) =>
        $"{SnapshotKeyPrefix}:{{{DistributedCacheDigestCodec.Encode(sk.Digest)}}}:{sk.CvesHash.Value}";

    public static RedisKey ToRedisKey(this Snapshot s) => (RedisKey)s.GetKey();

    extension(SnapshotKey sk)
    {
        public RedisKey ToRedisKey() => (RedisKey)sk.GetKey();
    }

    public static string GetSnapshotKeyPattern(Digest digest) =>
        $"{SnapshotKeyPrefix}:{{{DistributedCacheDigestCodec.Encode(digest)}}}:*";

    public static string GetAllSnapshotsKeyPattern() =>
        $"{SnapshotKeyPrefix}:{{*}}:*";

    public static RedisKey ToDigestsRedisKey() => (RedisKey)DigestsKey;
}

internal static class DistributedCacheDigestCodec
{
    public static string Encode(Digest digest) => digest.Value.Replace(':', '_');

    public static Digest Decode(string value) => new(value.Replace('_', ':'));
}
