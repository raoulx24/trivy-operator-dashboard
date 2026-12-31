using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.History.Stores;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.History.Stores;

public sealed class DistributedCacheKeyExtensionsTests
{
    // these stay in the store after the migration, and must not be taken for damaged snapshots (a warning each)
    [Theory]
    [InlineData("vr:{team-a}:sha256_abc:def")]
    [InlineData("vr:{team-a}::def")]
    public void Key_of_the_layout_before_2_0_is_recognized(string key) =>
        Assert.True(DistributedCacheKeyExtensions.IsPreV2SnapshotKey(key));

    [Theory]
    [InlineData("sha256:abc")]
    [InlineData(null)]
    public void Key_of_today_is_not_taken_for_an_old_one(string? digest)
    {
        string key = new SnapshotKey(new Digest(digest), new CvesHash("def")).ToRedisKey().ToString();

        Assert.False(DistributedCacheKeyExtensions.IsPreV2SnapshotKey(key));
    }
}
