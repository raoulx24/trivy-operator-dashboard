using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using StackExchange.Redis;
using TrivyOperator.Dashboard.Infrastructure.Caching.Distributed;
using TrivyOperator.Dashboard.Infrastructure.Caching.Distributed.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Caching.Distributed;

public sealed class DistributedCacheExecutorTests
{
    private readonly IDistributedCacheClientFactory factory = Substitute.For<IDistributedCacheClientFactory>();
    private int attempts;

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Short_failure_is_tried_again()
    {
        string result = await Executor()
            .ExecuteAsync(
                _ => ++attempts switch
                {
                    1 => throw new RedisConnectionException(
                        ConnectionFailureType.SocketFailure,
                        CommandFlags.None,
                        "made-up failure"
                    ),
                    2 => throw new RedisTimeoutException(CommandFlags.None, "made-up timeout", CommandStatus.Unknown),
                    _ => Task.FromResult("ok"),
                },
                Ctx
            );

        Assert.Equal(("ok", 3), (result, attempts));
    }

    // the connection is asked again too
    [Fact]
    public async Task Missing_connection_is_tried_again()
    {
        factory.GetDatabase(Ctx)
            .ReturnsForAnyArgs(
                _ => throw new RedisConnectionException(
                    ConnectionFailureType.UnableToConnect,
                    CommandFlags.None,
                    "made-up failure"
                ),
                _ => Substitute.For<IDatabase>()
            );

        Assert.Equal("ok", await Executor().ExecuteAsync(_ => Task.FromResult("ok"), Ctx));
    }

    [Fact]
    public async Task Failure_that_lasts_is_given_to_the_caller()
    {
        await Assert.ThrowsAsync<RedisConnectionException>(() => Executor().ExecuteAsync(Fail, Ctx));

        // the first one and three more
        Assert.Equal(4, attempts);
    }

    // it would fail again, or do its work twice
    [Fact]
    public async Task Other_failure_is_not_tried_again()
    {
        await Assert.ThrowsAsync<RedisServerException>(() => Executor()
            .ExecuteAsync(
                Task (_) =>
                {
                    attempts++;

                    throw new RedisServerException(RedisErrorKind.WrongType, CommandFlags.None, "WRONGTYPE made-up");
                },
                Ctx
            )
        );

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task Cancel_ends_the_wait_for_the_next_try()
    {
        using CancellationTokenSource stop = new();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Executor(TimeSpan.FromHours(1))
            .ExecuteAsync(
                _ =>
                {
                    stop.Cancel();

                    return Fail(_);
                },
                stop.Token
            )
        );

        Assert.Equal(1, attempts);
    }

    private Task Fail(IDatabase database)
    {
        attempts++;

        throw new RedisConnectionException(
            ConnectionFailureType.SocketFailure,
            CommandFlags.None,
            "made-up failure"
        );
    }

    private DistributedCacheExecutor Executor(TimeSpan delay = default) => new(
        factory,
        Options.Create(
            new DistributedCacheRetryOptions { MaxRetries = 3, InitialDelay = delay, MaxDelay = delay, }
        ),
        NullLogger<DistributedCacheExecutor>.Instance
    );
}