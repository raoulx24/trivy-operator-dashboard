using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using TrivyOperator.Dashboard.Infrastructure.WebSecurity;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// the OIDC handler events (resolved from DI through OpenIdConnectOptions.EventsType), in the order of a sign-in:
// redirect to the provider, token validated, remote failure; then the sign-out redirect.
// PublicBaseUrl (when set) fixes the redirect URIs; otherwise the handler builds them from the request (scheme, host
// and path base, after the forwarded headers)
public class OidcEvents(PublicAddress publicAddress, ILogger<OidcEvents> logger) : OpenIdConnectEvents
{
    // API calls and hubs get a 401 (a redirect inside an XHR would fail); pages go to the provider
    public override Task RedirectToIdentityProvider(RedirectContext context)
    {
        if (AuthenticationRequestClassifier.IsNonInteractive(context.HttpContext))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.HandleResponse();
            return Task.CompletedTask;
        }

        if (publicAddress.BaseUrl is not null)
        {
            context.ProtocolMessage.RedirectUri = publicAddress.BaseUrl + context.Options.CallbackPath;
        }

        return Task.CompletedTask;
    }

    // only the id token is kept (SaveTokens = false), in the server-side session: the handler sends it as
    // id_token_hint on sign-out, so the provider ends its session without asking (e.g. Keycloak's "log out?" page)
    public override Task TokenValidated(TokenValidatedContext context)
    {
        string? idToken = context.TokenEndpointResponse?.IdToken ?? context.ProtocolMessage?.IdToken;

        if (!string.IsNullOrEmpty(idToken) && context.Properties is not null)
        {
            context.Properties.StoreTokens(
                [
                    new AuthenticationToken
                    {
                        Name = OpenIdConnectParameterNames.IdToken,
                        Value = idToken,
                    },
                ]
            );
        }

        return Task.CompletedTask;
    }

    // e.g. the user cancelled at the provider, a stale tab (correlation failed), a provider error.
    // Logged, never shown: the details can carry provider internals
    public override async Task RemoteFailure(RemoteFailureContext context)
    {
        logger.LogWarning(context.Failure, "OIDC sign-in failed");

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("Sign-in failed. Open the dashboard again to retry.");
        context.HandleResponse();
    }

    public override Task RedirectToIdentityProviderForSignOut(RedirectContext context)
    {
        // no end_session_endpoint in the discovery document: the local sign-out is all there is
        if (string.IsNullOrEmpty(context.ProtocolMessage.IssuerAddress))
        {
            context.Response.Redirect(
                context.Properties?.RedirectUri ?? context.Request.PathBase.Add(new PathString("/"))
            );
            context.HandleResponse();
            return Task.CompletedTask;
        }

        // for when there is no id_token_hint (no session, e.g. after a restart): client_id lets the provider
        // (e.g. Keycloak) accept the post_logout_redirect_uri
        context.ProtocolMessage.ClientId = context.Options.ClientId;

        if (publicAddress.BaseUrl is not null)
        {
            context.ProtocolMessage.PostLogoutRedirectUri =
                publicAddress.BaseUrl + context.Options.SignedOutCallbackPath;
        }

        return Task.CompletedTask;
    }
}
