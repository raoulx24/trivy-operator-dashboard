using System.Net;
using System.Net.Http.Headers;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Http;

// stands in for a web site: no request leaves the test
internal sealed class FakeWebServer : HttpMessageHandler, IHttpClientFactory
{
    // the addresses of the requests, with the header that a test asks for
    public List<string> Requests { get; } = [];

    public string? ShownHeader { get; init; }

    public Func<HttpRequestMessage, HttpResponseMessage> Answer { get; set; } = _ => Json("{}");

    public HttpClient CreateClient(string name) => new(this, false);

    public static HttpResponseMessage Json(string content) => new() { Content = new StringContent(content), };

    // retryAfter: in seconds
    public static HttpResponseMessage Status(HttpStatusCode status, int? retryAfter = null)
    {
        HttpResponseMessage response = new(status);
        if (retryAfter is { } seconds)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        }

        return response;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ctx)
    {
        ctx.ThrowIfCancellationRequested();
        string header = ShownHeader is not null && request.Headers.TryGetValues(ShownHeader, out IEnumerable<string>? x)
            ? $" [{string.Join(", ", x)}]" : string.Empty;
        Requests.Add($"{request.RequestUri!.AbsoluteUri}{header}");

        return Task.FromResult(Answer(request));
    }
}