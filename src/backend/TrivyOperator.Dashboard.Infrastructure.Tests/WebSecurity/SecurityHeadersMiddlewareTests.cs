using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using TrivyOperator.Dashboard.Infrastructure.WebSecurity;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.WebSecurity;

public sealed class SecurityHeadersMiddlewareTests
{
    [Theory]
    [InlineData(StatusCodes.Status200OK)]
    [InlineData(StatusCodes.Status403Forbidden)]
    [InlineData(StatusCodes.Status500InternalServerError)]
    public async Task Every_response_has_the_headers(int statusCode)
    {
        IHeaderDictionary headers = await Respond(response => response.StatusCode = statusCode);

        Assert.Equal("nosniff", headers.XContentTypeOptions);
        Assert.Equal("DENY", headers.XFrameOptions);
        Assert.Equal("frame-ancestors 'none'", headers.ContentSecurityPolicy);
        Assert.Equal("no-referrer", headers["Referrer-Policy"]);
    }

    [Fact]
    public async Task Header_set_by_the_page_is_kept()
    {
        IHeaderDictionary headers = await Respond(response => response.Headers.ContentSecurityPolicy = "own");

        Assert.Equal("own", headers.ContentSecurityPolicy);
        Assert.Equal("DENY", headers.XFrameOptions);
    }

    private static async Task<IHeaderDictionary> Respond(Action<HttpResponse> page)
    {
        StartingResponse feature = new();
        DefaultHttpContext context = new();
        context.Features.Set<IHttpResponseFeature>(feature);

        await new SecurityHeadersMiddleware().InvokeAsync(
            context,
            x =>
            {
                page(x.Response);
                return Task.CompletedTask;
            }
        );
        await feature.Start();

        return context.Response.Headers;
    }

    // the default one ignores OnStarting
    private sealed class StartingResponse : HttpResponseFeature
    {
        private readonly List<Func<Task>> callbacks = [];

        public override void OnStarting(Func<object, Task> callback, object state) =>
            callbacks.Add(() => callback(state));

        public async Task Start()
        {
            foreach (Func<Task> callback in callbacks)
            {
                await callback();
            }
        }
    }
}