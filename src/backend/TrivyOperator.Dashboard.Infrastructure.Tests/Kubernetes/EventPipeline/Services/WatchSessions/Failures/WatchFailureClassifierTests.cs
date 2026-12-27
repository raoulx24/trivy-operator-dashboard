using k8s;
using k8s.Autorest;
using k8s.Models;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions.Failures;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.EventPipeline.Services.WatchSessions.Failures;

public sealed class WatchFailureClassifierTests
{
    // each code as a failed call, as an error inside a watch, and as a plain HTTP failure
    [Theory]
    [InlineData(401, WatchFailureCategory.Unauthorized)]
    [InlineData(403, WatchFailureCategory.Forbidden)]
    [InlineData(404, WatchFailureCategory.NotFound)]
    [InlineData(408, WatchFailureCategory.ServerTransient)]
    [InlineData(410, WatchFailureCategory.Gone)]
    [InlineData(429, WatchFailureCategory.Throttled)]
    [InlineData(500, WatchFailureCategory.ServerTransient)]
    [InlineData(503, WatchFailureCategory.ServerTransient)]
    [InlineData(400, WatchFailureCategory.Unknown)]
    public void Status_code_gives_the_category(int statusCode, WatchFailureCategory expected)
    {
        Exception[] exceptions =
        [
            FailedCall(statusCode),
            new KubernetesException(new V1Status { Code = statusCode, }),
            new HttpRequestException("failed", null, (HttpStatusCode)statusCode),
        ];

        Assert.All(
            exceptions,
            x =>
            {
                WatchFailure failure = Classify(x);

                Assert.Equal(expected, failure.Category);
                Assert.Equal(statusCode, failure.StatusCode);
            }
        );
    }

    [Fact]
    public void Broken_connection_and_timeout_are_transport_failures() => Assert.All(
        new Exception[]
        {
            new HttpRequestException(), new IOException(), new SocketException(), new TimeoutException(),
            new TaskCanceledException(),
        },
        x => Assert.Equal(WatchFailureCategory.Transport, Classify(x).Category)
    );

    [Fact]
    public void Anything_else_is_unknown() =>
        Assert.Equal(WatchFailureCategory.Unknown, Classify(new InvalidOperationException()).Category);

    [Fact]
    public void Too_old_version_without_a_code_is_gone()
    {
        WatchFailure failure = Classify(
            new KubernetesException(new V1Status { Message = "Too old resource version: 1 (2)", })
        );

        Assert.Equal(WatchFailureCategory.Gone, failure.Category);
    }

    [Theory]
    [InlineData("30", 30)]
    [InlineData("0", null)]
    [InlineData("-5", null)]
    [InlineData("soon", null)]
    [InlineData(null, null)]
    public void Wait_asked_by_the_server_is_read(string? header, int? seconds)
    {
        TimeSpan? expected = seconds is { } value ? TimeSpan.FromSeconds(value) : null;

        Assert.Equal(expected, Classify(FailedCall(429, header)).RetryAfter);
    }

    [Fact]
    public void Wait_can_be_given_as_a_date()
    {
        TimeSpan? future = Classify(FailedCall(429, HttpDate(TimeSpan.FromHours(1)))).RetryAfter;

        Assert.NotNull(future);
        // the date has no fractions of a second, and the test itself takes some time
        Assert.InRange(future.Value, TimeSpan.FromMinutes(59), TimeSpan.FromHours(1));
        Assert.Null(Classify(FailedCall(429, HttpDate(TimeSpan.FromHours(-1)))).RetryAfter);
    }

    [Fact]
    public void Wait_inside_a_watch_is_read() => Assert.Equal(
        TimeSpan.FromSeconds(7),
        Classify(
            new KubernetesException(
                new V1Status
                {
                    Code = 429,
                    Details = new V1StatusDetails { RetryAfterSeconds = 7, },
                }
            )
        ).RetryAfter
    );

    private static WatchFailure Classify(Exception exception) =>
        new WatchFailureClassifier().Classify(exception, WatchPhase.InitialList, 1, DateTime.UnixEpoch);

    private static string HttpDate(TimeSpan fromNow) =>
        DateTimeOffset.UtcNow.Add(fromNow).ToString("r", CultureInfo.InvariantCulture);

    private static HttpOperationException FailedCall(int statusCode, string? retryAfter = null)
    {
        HttpResponseMessage response = new((HttpStatusCode)statusCode);

        if (retryAfter is not null)
        {
            response.Headers.TryAddWithoutValidation("retry-after", retryAfter);
        }

        return new HttpOperationException
        {
            Response = new HttpResponseMessageWrapper(response, string.Empty),
        };
    }
}