using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.Authentication.Options;
using TrivyOperator.Dashboard.Infrastructure.WebSecurity;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.WebSecurity;

// the app runs at https://trivy.example.com and also allows https://portal.example.com
public sealed class SameOriginRequestMiddlewareTests
{
    private const string Own = "https://trivy.example.com";
    private const string Foreign = "https://evil.example.com";

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    [InlineData("delete")]
    public async Task Change_from_another_origin_is_refused(string method)
    {
        Assert.False(await IsPassed(method, Foreign));
        Assert.True(await IsPassed(method, Own));
    }

    // a WebSocket starts with a GET, which CORS does not check
    [Fact]
    public async Task Hub_connection_from_another_origin_is_refused()
    {
        Assert.False(await IsPassed("GET", Foreign, isWebSocket: true));
        Assert.True(await IsPassed("GET", Own, isWebSocket: true));
    }

    [Fact]
    public async Task Reading_is_not_checked() => Assert.True(await IsPassed("GET", Foreign));

    [Theory]
    [InlineData("https://portal.example.com", null, true)]
    // the browser itself says it is the same origin
    [InlineData(null, "same-origin", true)]
    // not a browser
    [InlineData(null, null, true)]
    [InlineData(null, "cross-site", false)]
    [InlineData(Foreign, "same-site", false)]
    [InlineData("null", null, false)]
    [InlineData("http://trivy.example.com", null, false)]
    [InlineData("https://trivy.example.com:8443", null, false)]
    public async Task Origin_is_checked(string? origin, string? fetchSite, bool isPassed) =>
        Assert.Equal(isPassed, await IsPassed("POST", origin, fetchSite));

    // behind a proxy the app can see another host than the browser: the configured address decides, not the request
    [Theory]
    [InlineData(Own, true)]
    [InlineData("http://internal:8080", false)]
    public async Task Public_address_wins_over_the_host_of_the_request(string origin, bool isPassed) => Assert.Equal(
        isPassed,
        await IsPassed("POST", origin, host: "internal:8080", scheme: "http", publicBaseUrl: $"{Own}/my-path")
    );

    // in production the identity provider sends the sign-in as a form from its own site
    [Theory]
    [InlineData(true, "POST", "/signin-oidc", true)]
    [InlineData(true, "POST", "/signin-oidc/other", false)]
    [InlineData(true, "POST", "/api/other", false)]
    [InlineData(true, "PUT", "/signin-oidc", false)]
    [InlineData(false, "POST", "/signin-oidc", false)]
    public async Task Only_the_sign_in_callback_is_open_to_other_origins(
        bool isAuthenticationOn,
        string method,
        string path,
        bool isPassed
    ) => Assert.Equal(
        isPassed,
        await IsPassed(method, Foreign, path: path, isAuthenticationOn: isAuthenticationOn)
    );

    private static async Task<bool> IsPassed(
        string method,
        string? origin,
        string? fetchSite = null,
        bool isWebSocket = false,
        string path = "/api/scans",
        string scheme = "https",
        string host = "trivy.example.com",
        string? publicBaseUrl = null,
        bool isAuthenticationOn = false
    )
    {
        DefaultHttpContext context = new();
        context.Request.Method = method;
        context.Request.Scheme = scheme;
        context.Request.Host = new HostString(host);
        context.Request.Path = path;

        if (origin is not null)
        {
            context.Request.Headers.Origin = origin;
        }

        if (fetchSite is not null)
        {
            context.Request.Headers["Sec-Fetch-Site"] = fetchSite;
        }

        IHttpWebSocketFeature webSocket = Substitute.For<IHttpWebSocketFeature>();
        webSocket.IsWebSocketRequest.Returns(isWebSocket);
        context.Features.Set(webSocket);

        IOptionsMonitor<OpenIdConnectOptions> oidcOptions = Substitute.For<IOptionsMonitor<OpenIdConnectOptions>>();
        oidcOptions.Get(OpenIdConnectDefaults.AuthenticationScheme)
            .Returns(new OpenIdConnectOptions { CallbackPath = "/signin-oidc", });

        bool isPassed = false;
        await new SameOriginRequestMiddleware(
            new AllowedOriginsPolicy(["https://portal.example.com",]),
            PublicAddress.Parse(publicBaseUrl, true),
            Options.Create(new AuthenticationOptions { Enabled = isAuthenticationOn, }),
            oidcOptions,
            NullLogger<SameOriginRequestMiddleware>.Instance
        ).InvokeAsync(
            context,
            _ =>
            {
                isPassed = true;
                return Task.CompletedTask;
            }
        );

        Assert.Equal(isPassed ? StatusCodes.Status200OK : StatusCodes.Status403Forbidden, context.Response.StatusCode);

        return isPassed;
    }
}