using StackExchange.Redis;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Redis;

// a real Redis or Valkey, given in the environment variable TOD_TESTS_REDIS (see DEV_NOTES.md); without it the tests are
// skipped
// each test starts with an empty database, so only a database that is empty, or was already used by these tests, is
// accepted: the keys of the app are fixed, and a development database would be lost
public sealed class RedisFixture : IAsyncLifetime
{
    private const string VariableName = "TOD_TESTS_REDIS";
    private static readonly RedisKey MarkerKey = "tod:tests";

    private ConnectionMultiplexer? connection;

    public IDatabase? Database { get; private set; }

    private IServer Server => connection!.GetServers()[0];

    public async ValueTask InitializeAsync()
    {
        string? connectionString = Environment.GetEnvironmentVariable(VariableName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        ConfigurationOptions options = ConfigurationOptions.Parse(connectionString);
        // for FLUSHDB
        options.AllowAdmin = true;
        options.AbortOnConnectFail = true;
        connection = await ConnectionMultiplexer.ConnectAsync(options);
        IDatabase database = connection.GetDatabase();

        if (await Server.DatabaseSizeAsync(database.Database) > 0 && !await database.KeyExistsAsync(MarkerKey))
        {
            throw new InvalidOperationException(
                $"The database of {VariableName} has data that these tests did not write. They delete everything in " +
                "it, so they need one of their own."
            );
        }

        Database = database;
        await Clear();
    }

    public async ValueTask DisposeAsync()
    {
        if (Database is not null)
        {
            await Server.FlushDatabaseAsync(Database.Database);
        }

        if (connection is not null)
        {
            await connection.DisposeAsync();
        }
    }

    public async Task Clear()
    {
        await Server.FlushDatabaseAsync(Database!.Database);
        await Database.StringSetAsync(MarkerKey, "written by the tests, can be deleted");
    }

    // everything in the database, as text, in a fixed order
    public async Task<IReadOnlyList<string>> Dump()
    {
        List<string> result = [];

        await foreach (RedisKey key in Server.KeysAsync(Database!.Database))
        {
            if (key == MarkerKey)
            {
                continue;
            }

            switch (await Database.KeyTypeAsync(key))
            {
                case RedisType.Hash:
                    result.AddRange((await Database.HashGetAllAsync(key)).Select(x => $"{key} {x.Name}={Text(x.Value)}"));
                    break;
                case RedisType.Set:
                    result.AddRange((await Database.SetMembersAsync(key)).Select(x => $"{key} {x}"));
                    break;
                case RedisType.SortedSet:
                    result.AddRange((await Database.SortedSetRangeByRankAsync(key)).Select(x => $"{key} {x}"));
                    break;
                default:
                    result.Add($"{key} {await Database.StringGetAsync(key)}");
                    break;
            }
        }

        return [.. result.Order(StringComparer.Ordinal),];
    }

    private static string Text(RedisValue value) => Convert.ToHexString((byte[])value!);
}