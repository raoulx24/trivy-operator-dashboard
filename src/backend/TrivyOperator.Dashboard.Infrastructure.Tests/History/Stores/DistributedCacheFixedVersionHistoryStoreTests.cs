using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;
using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.History.Stores;
using TrivyOperator.Dashboard.Infrastructure.Tests.Redis;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.History.Stores;

public sealed class DistributedCacheFixedVersionHistoryStoreTests(RedisFixture redis) : RedisTest(redis)
{
    private static readonly PackageVulnerabilityKey One = Key("CVE-1", "pkg:deb/debian/openssl?distro=debian-12");

    // the key of a package without a purl has the separator of the Redis keys
    private static readonly PackageVulnerabilityKey Two = Key("CVE-2", "openssl|debian 12");

    private DistributedCacheFixedVersionHistoryStore Store =>
        new(Executor, NullLogger<DistributedCacheFixedVersionHistoryStore>.Instance);

    [Fact]
    public async Task Baseline_and_changes_are_kept_in_order()
    {
        await Store.ApplyAsync([Baseline(One, null, 1), Baseline(Two, "1.0", 1),], Ctx);
        await Store.ApplyAsync([Change(One, "3.0.1", 2),], Ctx);
        await Store.ApplyAsync([Change(One, "3.0.2", 4),], Ctx);

        Assert.Equal(["-@1", "3.0.1@2", "3.0.2@4",], await Entries(One));
        Assert.Equal(["1.0@1",], await Entries(Two));

        FixedVersionTimeline timeline = (await Store.GetTimelinesAsync([One,], Ctx))[One];
        Assert.Equal("3.0.2", timeline.Latest.FixedVersion?.Value);
        Assert.Equal((TestSnapshots.Day(1), TestSnapshots.Day(2)), (timeline.FirstAt, timeline.FixSince));
    }

    // the executor runs the work again when the connection is lost, also if the write did arrive
    [Fact]
    public async Task Change_that_is_written_twice_is_kept_once()
    {
        await Store.ApplyAsync([Baseline(One, null, 1),], Ctx);
        await Store.ApplyAsync([Change(One, "3.0.1", 2),], Ctx);
        IReadOnlyList<string> before = await Dump();

        await Store.ApplyAsync([Change(One, "3.0.1", 2),], Ctx);

        Assert.Equal(before, await Dump());

        // the same version again, but at another moment, is a change
        await Store.ApplyAsync([Change(One, "3.0.1", 3),], Ctx);
        Assert.Equal(["-@1", "3.0.1@2", "3.0.1@3",], await Entries(One));
    }

    [Fact]
    public async Task State_is_the_last_entry_and_the_last_touch()
    {
        await Store.ApplyAsync([Baseline(One, "3.0.1", 1), Baseline(Two, null, 1),], Ctx);
        await Store.ApplyAsync([Change(One, null, 2), Touch(Two, 8),], Ctx);

        IReadOnlyDictionary<PackageVulnerabilityKey, FixedVersionState> states =
            await Store.GetStatesAsync([One, Two, Key("CVE-3", "unknown"),], Ctx);

        Assert.Equal(2, states.Count);
        Assert.Equal(
            new FixedVersionState(One, new FixedVersionEntry(null, TestSnapshots.Day(2)), TestSnapshots.Day(2)),
            states[One]
        );
        Assert.Equal(
            new FixedVersionState(Two, new FixedVersionEntry(null, TestSnapshots.Day(1)), TestSnapshots.Day(8)),
            states[Two]
        );
        Assert.Equal(
            states.Values.OrderBy(x => x.Key.ToString()),
            (await Store.GetAllStatesAsync(Ctx)).OrderBy(x => x.Key.ToString())
        );
    }

    [Fact]
    public async Task Changes_are_listed_from_a_moment_on_without_the_baselines()
    {
        await Store.ApplyAsync([Baseline(One, null, 1), Baseline(Two, null, 3),], Ctx);
        await Store.ApplyAsync([Change(One, "3.0.1", 4), Change(Two, "1.0", 3.5),], Ctx);
        await Store.ApplyAsync([Change(One, "3.0.2", 5),], Ctx);

        IReadOnlyList<FixedVersionChange> changes = await Store.GetChangesAsync(TestSnapshots.Day(3.5), Ctx);

        Assert.Equal(
            [
                new FixedVersionChange(Two, TestSnapshots.Day(3.5)), new FixedVersionChange(One, TestSnapshots.Day(4)),
                new FixedVersionChange(One, TestSnapshots.Day(5)),
            ],
            changes
        );
        Assert.Equal(2, (await Store.GetChangesAsync(TestSnapshots.Day(3.6), Ctx)).Count);
    }

    [Fact]
    public async Task Start_of_the_recording_is_set_once()
    {
        Assert.Null(await Store.GetTrackingStartedAtAsync(Ctx));

        await Store.ApplyAsync([Baseline(One, null, 1),], Ctx);
        Timestamp? startedAt = await Store.GetTrackingStartedAtAsync(Ctx);
        await Store.ApplyAsync([Baseline(Two, null, 2),], Ctx);

        Assert.NotNull(startedAt);
        Assert.Equal(startedAt, await Store.GetTrackingStartedAtAsync(Ctx));
    }

    [Fact]
    public async Task Nothing_to_do_writes_nothing()
    {
        await Store.ApplyAsync([], Ctx);

        Assert.Empty(await Store.GetStatesAsync([], Ctx));
        Assert.Empty(await Store.GetTimelinesAsync([One,], Ctx));
        Assert.Empty(await Dump());
    }

    [Fact]
    public async Task Unused_pair_is_deleted_with_its_changes()
    {
        await Store.ApplyAsync([Baseline(One, null, 1), Baseline(Two, null, 1),], Ctx);
        await Store.ApplyAsync([Change(One, "3.0.1", 2), Change(Two, "1.0", 2),], Ctx);

        Assert.True(await Store.DeleteIfUntouchedAsync(await State(One), Ctx));

        Assert.Equal(Two, Assert.Single(await Store.GetAllStatesAsync(Ctx)).Key);
        Assert.Equal(Two, Assert.Single(await Store.GetChangesAsync(TestSnapshots.Day(0), Ctx)).Key);
    }

    // a report shows the pair again while the housekeeping runs
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pair_that_is_used_again_is_kept(bool betweenReadAndDelete)
    {
        await Store.ApplyAsync([Baseline(One, null, 1),], Ctx);
        FixedVersionState state = await State(One);

        if (betweenReadAndDelete)
        {
            BeforeCommand = x =>
            {
                if (x == nameof(IDatabase.CreateTransaction))
                {
                    Db.HashSet($"fv:{{{One.VulnerabilityId.Value}|{One.PackageKey.Value}}}", "touchedAt", $"{TestSnapshots.Day(9)}");
                }
            };
        }
        else
        {
            await Store.ApplyAsync([Touch(One, 9),], Ctx);
        }

        Assert.False(await Store.DeleteIfUntouchedAsync(state, Ctx));

        BeforeCommand = null;
        Assert.Equal(TestSnapshots.Day(9), (await State(One)).TouchedAt);
    }

    [Fact]
    public async Task Unreadable_data_does_not_hide_the_rest()
    {
        await Store.ApplyAsync([Baseline(One, null, 1),], Ctx);
        await Store.ApplyAsync([Change(One, "3.0.1", 2),], Ctx);
        await Db.HashSetAsync("fv:{no separator}", "at", $"{TestSnapshots.Day(1)}");
        await Db.HashSetAsync("fv:{CVE-2|openssl|debian 12}", [new HashEntry("at", "?"), new HashEntry("entries", "{"),]);
        await Db.SortedSetAddAsync("fv:changes", "not a change", double.MaxValue);

        Assert.Equal(One, Assert.Single(await Store.GetAllStatesAsync(Ctx)).Key);
        Assert.Equal(One, Assert.Single(await Store.GetTimelinesAsync([One, Two,], Ctx)).Key);
        Assert.Equal(One, Assert.Single(await Store.GetChangesAsync(TestSnapshots.Day(0), Ctx)).Key);
    }

    private async Task<FixedVersionState> State(PackageVulnerabilityKey key) =>
        (await Store.GetStatesAsync([key,], Ctx))[key];

    // "<fixed version>@<day>"
    private async Task<IEnumerable<string>> Entries(PackageVulnerabilityKey key) =>
        (await Store.GetEntriesAsync(key, Ctx)).Select(x =>
            $"{x.FixedVersion?.Value ?? "-"}@{(x.At.Value - TestReports.Moment.Value).TotalDays}"
        );

    private static PackageVulnerabilityKey Key(string id, string package) =>
        new(new VulnerabilityId(id), new PackageKey(package));

    private static FixedVersionWrite Baseline(PackageVulnerabilityKey key, string? version, double day) =>
        Write(FixedVersionWriteKind.Baseline, key, version, day);

    private static FixedVersionWrite Change(PackageVulnerabilityKey key, string? version, double day) =>
        Write(FixedVersionWriteKind.Change, key, version, day);

    private static FixedVersionWrite Touch(PackageVulnerabilityKey key, double day) =>
        new(FixedVersionWriteKind.Touch, key, null, TestSnapshots.Day(day));

    private static FixedVersionWrite Write(
        FixedVersionWriteKind kind,
        PackageVulnerabilityKey key,
        string? version,
        double day
    ) => new(
        kind,
        key,
        new FixedVersionEntry(version is null ? null : new PackageVersion(version), TestSnapshots.Day(day)),
        TestSnapshots.Day(day)
    );
}