using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;
using TrivyOperator.Dashboard.Infrastructure.Caching.Distributed;
using TrivyOperator.Dashboard.Infrastructure.Caching.Distributed.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Redis;

// one collection: the tests share a database, so they run one after the other
[CollectionDefinition(Name)]
public sealed class RedisCollection : ICollectionFixture<RedisFixture>
{
    public const string Name = "Redis";
}

// the base of the tests that need Redis; each test starts with an empty database
[Collection(RedisCollection.Name)]
public abstract class RedisTest(RedisFixture redis) : IAsyncLifetime
{
    protected static CancellationToken Ctx => TestContext.Current.CancellationToken;

    protected IDatabase Db => redis.Database!;

    // called before each command of the code under test, with the name of the method of IDatabase; a throw is a failure of
    // that command
    protected Action<string>? BeforeCommand { get; set; }

    protected IDistributedCacheExecutor Executor => new DistributedCacheExecutor(
        new ClientFactory(ObservedDatabase.Create(Db, x => BeforeCommand?.Invoke(x))),
        Microsoft.Extensions.Options.Options.Create(new DistributedCacheRetryOptions()),
        NullLogger<DistributedCacheExecutor>.Instance
    );

    public async ValueTask InitializeAsync()
    {
        Assert.SkipWhen(redis.Database is null, "TOD_TESTS_REDIS is not set (see DEV_NOTES.md)");
        await redis.Clear();
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);

        return ValueTask.CompletedTask;
    }

    protected Task ClearRedis() => redis.Clear();

    protected Task<IReadOnlyList<string>> Dump() => redis.Dump();

    // stops the work before its first command, then before its second one and so on, as if the app was killed there, and
    // runs it again: the end must be the same as without the interruption
    protected async Task AssertCanBeInterrupted(Func<Task> prepare, Func<Task> work)
    {
        await prepare();
        await work();
        IReadOnlyList<string> expected = await Dump();

        int commands = 0;
        await ClearRedis();
        await prepare();
        BeforeCommand = _ => commands++;
        await work();
        Assert.True(commands > 5, "nothing to interrupt");

        for (int i = 1; i <= commands; i++)
        {
            await ClearRedis();
            BeforeCommand = null;
            await prepare();

            int left = i;
            BeforeCommand = _ =>
            {
                if (--left <= 0)
                {
                    throw new IOException("killed");
                }
            };
            await Assert.ThrowsAsync<IOException>(work);

            BeforeCommand = null;
            await work();

            Assert.Equal(expected, await Dump());
        }
    }

    private sealed class ClientFactory(IDatabase database) : IDistributedCacheClientFactory
    {
        public Task<IDatabase> GetDatabase(CancellationToken ct = default) => Task.FromResult(database);

        public Task<ISubscriber> GetSubscriber(CancellationToken ct = default) => throw new NotSupportedException();
    }
}