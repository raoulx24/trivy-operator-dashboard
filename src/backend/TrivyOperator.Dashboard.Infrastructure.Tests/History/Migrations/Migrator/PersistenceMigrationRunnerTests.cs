using Microsoft.Extensions.Logging.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.History.Migrations.Migrator;

public sealed class PersistenceMigrationRunnerTests
{
    private readonly HistoryStore history = new();
    private readonly List<string> ran = [];

    [Fact]
    public async Task Migrations_run_in_their_order()
    {
        await Run(Migration("third", 30), Migration("first", 10), Migration("second", 20));

        Assert.Equal(["first", "second", "third",], ran);
        Assert.All(history.Records.Values, x => Assert.Equal(Status.Finished, x.Status));
    }

    [Fact]
    public async Task Finished_migration_does_not_run_again()
    {
        IPersistenceMigration migration = Migration("one", 1);

        await Run(migration);
        await Run(migration);

        Assert.Equal(["one",], ran);
    }

    // the app was stopped in the middle, or the migration failed
    [Theory]
    [InlineData(Status.Started)]
    [InlineData(Status.Error)]
    public async Task Unfinished_migration_runs_again(Status status)
    {
        history.Records["one"] = new PersistenceMigrationHistoryDto(status, DateTimeOffset.UnixEpoch, null, null);

        await Run(Migration("one", 1));

        Assert.Equal(["one",], ran);
        Assert.Equal(Status.Finished, history.Records["one"].Status);
    }

    // the app must not start with half of the data moved, and the next start tries again
    [Fact]
    public async Task Failed_migration_stops_the_start_and_is_not_recorded_as_done()
    {
        InvalidOperationException failure = new("failed");

        Exception thrown = await Assert.ThrowsAnyAsync<Exception>(() =>
            Run(Migration("one", 1), Migration("two", 2, failure), Migration("three", 3))
        );

        Assert.Same(failure, thrown);
        Assert.Equal(["one", "two",], ran);
        Assert.Equal((Status.Error, "failed"), (history.Records["two"].Status, history.Records["two"].Error));
        Assert.False(history.Records.ContainsKey("three"));
    }

    [Fact]
    public async Task Failure_that_cannot_be_recorded_is_still_the_one_reported()
    {
        InvalidOperationException failure = new("failed");
        history.FailsOn = Status.Error;

        Assert.Same(
            failure,
            await Assert.ThrowsAnyAsync<Exception>(() => Run(Migration("one", 1, failure)))
        );
    }

    // two with the same name: the second would never run
    [Theory]
    [InlineData("one", "one")]
    [InlineData("one", "")]
    public async Task Ambiguous_names_are_refused_before_anything_runs(string first, string second)
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Run(Migration(first, 1), Migration(second, 2)));

        Assert.Empty(ran);
        Assert.Empty(history.Records);
    }

    private Task Run(params IPersistenceMigration[] migrations) => new PersistenceMigrationRunner(
        migrations,
        history,
        NullLogger<PersistenceMigrationRunner>.Instance
    ).RunMigrationsAsync(TestContext.Current.CancellationToken);

    private FakeMigration Migration(string name, uint order, Exception? failure = null) =>
        new(name, order, ran, failure);

    private sealed class FakeMigration(string name, uint order, List<string> ran, Exception? failure)
        : IPersistenceMigration
    {
        public string Name => name;
        public uint Order => order;

        public Task RunAsync(CancellationToken ctx = default)
        {
            ran.Add(name);

            return failure is null ? Task.CompletedTask : Task.FromException(failure);
        }
    }

    private sealed class HistoryStore : IPersistenceMigrationHistoryStore
    {
        public Status? FailsOn { get; set; }
        public Dictionary<string, PersistenceMigrationHistoryDto> Records { get; } = [];

        public Task<PersistenceMigrationHistoryDto?> GetAsync(string name, CancellationToken ct = default) =>
            Task.FromResult(Records.GetValueOrDefault(name));

        public Task SetAsync(string name, PersistenceMigrationHistoryDto historyDto, CancellationToken ct = default)
        {
            if (historyDto.Status == FailsOn)
            {
                throw new IOException("no connection");
            }

            Records[name] = historyDto;

            return Task.CompletedTask;
        }
    }
}