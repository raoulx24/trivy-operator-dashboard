using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using TrivyOperator.Dashboard.Infrastructure.Authentication;
using TrivyOperator.Dashboard.Infrastructure.WebSecurity;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Authentication;

public sealed class OidcEventsTests
{
    private static readonly PublicAddress Public = PublicAddress.Parse("https://tod.example.com/trivy", true);
    private static readonly AuthenticationScheme Scheme = new("oidc", null, typeof(OpenIdConnectHandler));

    private readonly DefaultHttpContext http = new() { Response = { Body = new MemoryStream(), }, };

    private readonly OpenIdConnectOptions options = new()
    {
        ClientId = "dashboard",
        CallbackPath = "/signin-oidc",
        SignedOutCallbackPath = "/signout-callback-oidc",
    };

    [Fact]
    public async Task Api_call_gets_a_401_and_not_a_redirect()
    {
        http.Request.Path = "/api/alerts";
        RedirectContext context = Redirect();

        await Events(Public).RedirectToIdentityProvider(context);

        Assert.True(context.Handled);
        Assert.Equal(StatusCodes.Status401Unauthorized, http.Response.StatusCode);
    }

    // behind an ingress the app sees another host and scheme than the browser
    [Fact]
    public async Task Page_goes_to_the_sign_in_and_comes_back_to_the_public_address()
    {
        RedirectContext context = Redirect();

        await Events(Public).RedirectToIdentityProvider(context);

        Assert.False(context.Handled);
        Assert.Equal("https://tod.example.com/trivy/signin-oidc", context.ProtocolMessage.RedirectUri);
    }

    [Fact]
    public async Task Address_of_the_request_is_kept_without_a_public_address()
    {
        RedirectContext signIn = Redirect();
        signIn.ProtocolMessage.RedirectUri = "http://localhost/signin-oidc";
        RedirectContext signOut = Redirect();
        signOut.ProtocolMessage.PostLogoutRedirectUri = "http://localhost/signout-callback-oidc";

        await Events(PublicAddress.None).RedirectToIdentityProvider(signIn);
        await Events(PublicAddress.None).RedirectToIdentityProviderForSignOut(signOut);

        Assert.Equal("http://localhost/signin-oidc", signIn.ProtocolMessage.RedirectUri);
        Assert.Equal("http://localhost/signout-callback-oidc", signOut.ProtocolMessage.PostLogoutRedirectUri);
    }

    // the sign-out needs the id token; the other tokens would only be a risk
    [Fact]
    public async Task Only_the_id_token_is_kept()
    {
        AuthenticationProperties properties = new();
        TokenValidatedContext context = new(http, Scheme, options, new ClaimsPrincipal(), properties)
        {
            TokenEndpointResponse = new OpenIdConnectMessage
            {
                IdToken = "id",
                AccessToken = "access",
                RefreshToken = "refresh",
            },
        };

        await Events(Public).TokenValidated(context);

        AuthenticationToken token = Assert.Single(properties.GetTokens());
        Assert.Equal(("id_token", "id"), (token.Name, token.Value));
    }

    // the details are in the log only: they can tell an attacker about the setup
    [Fact]
    public async Task Failed_sign_in_shows_a_message_without_the_details()
    {
        RemoteFailureContext context = new(http, Scheme, options, new InvalidOperationException("made-up secret"));

        await Events(Public).RemoteFailure(context);

        Assert.True(context.Result?.Handled);
        Assert.Equal(StatusCodes.Status401Unauthorized, http.Response.StatusCode);
        http.Response.Body.Position = 0;
        using StreamReader reader = new(http.Response.Body);
        string body = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.StartsWith("Sign-in failed.", body);
        Assert.DoesNotContain("made-up secret", body);
    }

    [Fact]
    public async Task Sign_out_goes_to_the_provider_and_comes_back_to_the_public_address()
    {
        RedirectContext context = Redirect();

        await Events(Public).RedirectToIdentityProviderForSignOut(context);

        Assert.False(context.Handled);
        Assert.Equal("dashboard", context.ProtocolMessage.ClientId);
        Assert.Equal(
            "https://tod.example.com/trivy/signout-callback-oidc",
            context.ProtocolMessage.PostLogoutRedirectUri
        );
    }

    [Theory]
    [InlineData("/signed-out", "/signed-out")]
    [InlineData(null, "/trivy/")]
    public async Task Provider_without_a_sign_out_page_signs_out_only_here(string? returnTo, string expected)
    {
        http.Request.PathBase = "/trivy";
        RedirectContext context = Redirect(new AuthenticationProperties { RedirectUri = returnTo, });
        context.ProtocolMessage.IssuerAddress = string.Empty;

        await Events(Public).RedirectToIdentityProviderForSignOut(context);

        Assert.True(context.Handled);
        Assert.Equal(expected, http.Response.Headers.Location);
    }

    private static OidcEvents Events(PublicAddress address) => new(address, NullLogger<OidcEvents>.Instance);

    private RedirectContext Redirect(AuthenticationProperties? properties = null) =>
        new(http, Scheme, options, properties ?? new AuthenticationProperties())
        {
            ProtocolMessage = new OpenIdConnectMessage { IssuerAddress = "https://id.example.com/authorize", },
        };
}