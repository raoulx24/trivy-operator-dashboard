using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using TrivyOperator.Dashboard.Application.Authentication.Abstractions;
using TrivyOperator.Dashboard.Application.Authentication.Queries.Services;
using TrivyOperator.Dashboard.Application.Authentication.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Composition.Shared;
using TrivyOperator.Dashboard.Infrastructure.Authentication;
using AuthenticationOptions = TrivyOperator.Dashboard.Application.Authentication.Options.AuthenticationOptions;
using DataProtectionOptions = TrivyOperator.Dashboard.Application.Authentication.Options.DataProtectionOptions;
using SessionOptions = TrivyOperator.Dashboard.Application.Authentication.Options.SessionOptions;

namespace TrivyOperator.Dashboard.Composition.Authentication;

public static class AuthenticationServiceRegistrationExtensions
{
    private const string DataProtectionApplicationName = "TrivyOperator.Dashboard";

    // production: behind an ingress that terminates TLS - the browser always talks HTTPS, so the cookies are always
    // Secure, whatever the request scheme. Not production (dev): plain HTTP end to end
    public static void AddAuthenticationServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddOptions<AuthenticationOptions>().Bind(configuration.GetSection("Authentication"));
        // who am I (GET /api/auth/me), with authentication on or off
        services.AddScoped<ICurrentUserService, CurrentUserService>();

        AuthenticationCompositionMode mode = AuthenticationCompositionResolver.Resolve(configuration);

        if (mode == AuthenticationCompositionMode.Disabled)
        {
            CompositionLogger.Logger?.LogInformation("Authentication is disabled - all endpoints are anonymous");
            services.AddSingleton<ICurrentUser, AnonymousCurrentUser>();
            return;
        }

        AuthenticationOptions options = configuration.GetSection("Authentication").Get<AuthenticationOptions>()!;
        OidcClaimSettings claimSettings = OidcPresetResolver.Resolve(options.Oidc);
        bool isProduction = environment.IsProduction();

        CompositionLogger.Logger?.LogInformation(
            "Adding OIDC authentication - authority {Authority}, preset {Preset}",
            options.Oidc.Authority,
            options.Oidc.Preset);

        services.AddDataProtectionKeys(options.DataProtection);

        // the user of the request, for the future authorization (never raw claims)
        services.AddSingleton(claimSettings);
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

        // server-side sessions, in memory (single instance)
        services.AddSingleton<ITicketStore, InMemoryTicketStore>();
        services.AddSingleton<SessionCookieEvents>();
        // uses PublicAddress, registered with the API services
        services.AddSingleton<OidcEvents>();

        services
            .AddAuthentication(authenticationOptions =>
            {
                authenticationOptions.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                authenticationOptions.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie(cookieOptions => ConfigureCookie(cookieOptions, isProduction, options.Session))
            .AddOpenIdConnect(oidcOptions => ConfigureOidc(oidcOptions, options, claimSettings, isProduction));

        services
            .AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
            .Configure<ITicketStore>((cookieOptions, ticketStore) => cookieOptions.SessionStore = ticketStore);

        // everything needs a signed-in user, unless marked [AllowAnonymous] (health, login/logout). Swagger and
        // metrics are middleware, not endpoints, and run before authorization
        services.AddAuthorization(authorizationOptions =>
            authorizationOptions.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build());
    }

    private static void AddDataProtectionKeys(this IServiceCollection services, DataProtectionOptions options)
    {
        IDataProtectionBuilder builder = services
            .AddDataProtection()
            .SetApplicationName(DataProtectionApplicationName);

        if (string.IsNullOrWhiteSpace(options.KeysPath))
        {
            CompositionLogger.Logger?.LogWarning(
                "Authentication:DataProtection:KeysPath is empty - the cookie encryption keys are kept in the ASP.NET " +
                "default location (in memory in the container): a restart signs everybody out");
            return;
        }

        // fail closed here too: a folder that cannot be created would only show up later, as failed sign-ins
        DirectoryInfo keysDirectory = Directory.CreateDirectory(options.KeysPath.Trim());
        builder.PersistKeysToFileSystem(keysDirectory);
    }

    private static void ConfigureCookie(
        CookieAuthenticationOptions options,
        bool isProduction,
        SessionOptions sessionOptions)
    {
        // __Host-: Secure, Path=/, no Domain - needs HTTPS at the browser, so production only
        options.Cookie.Name = isProduction ? "__Host-tod-auth" : "tod-auth";
        options.Cookie.Path = "/";
        options.Cookie.HttpOnly = true;
        // Lax, not Strict: Strict would drop the cookie on the redirect chain coming back from the identity provider
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = isProduction ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;

        // idle timeout (renewed once more than half of it has passed); InMemoryTicketStore enforces it together with the
        // absolute one, and audits the expiry
        options.ExpireTimeSpan = TimeSpan.FromMinutes(sessionOptions.IdleTimeoutMinutes);
        options.SlidingExpiration = true;

        // audit, sign-in time, absolute timeout, 401/403 instead of pages; SessionStore is set from DI (see above)
        options.EventsType = typeof(SessionCookieEvents);
    }

    private static void ConfigureOidc(
        OpenIdConnectOptions options,
        AuthenticationOptions authenticationOptions,
        OidcClaimSettings claimSettings,
        bool isProduction)
    {
        options.Authority = authenticationOptions.Oidc.Authority.Trim();
        options.ClientId = authenticationOptions.Oidc.ClientId.Trim();
        options.ClientSecret = authenticationOptions.Oidc.ClientSecret;
        options.RequireHttpsMetadata = authenticationOptions.Oidc.RequireHttpsMetadata;

        options.ResponseType = OpenIdConnectResponseType.Code;
        options.UsePkce = true;

        options.Scope.Clear();
        options.Scope.Add("openid");
        IEnumerable<string> scopes = authenticationOptions.Oidc.Scopes
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Concat(OidcPresetResolver.GetPresetScopes(authenticationOptions.Oidc.Preset));

        foreach (string scope in scopes)
        {
            if (!options.Scope.Contains(scope))
            {
                options.Scope.Add(scope);
            }
        }

        // claim names stay as the provider sends them (no mapping to the legacy xmlsoap URIs)
        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = claimSettings.NameClaimType;
        options.TokenValidationParameters.RoleClaimType = claimSettings.RoleClaimType;
        options.GetClaimsFromUserInfoEndpoint = claimSettings.GetClaimsFromUserInfoEndpoint;

        // no downstream API calls: no access/refresh tokens kept; only the id token, in the server-side session (see
        // OnTokenValidated)
        options.SaveTokens = false;
        // fallback only: the logout endpoint always passes its own (path base aware) return URL
        options.SignedOutRedirectUri = "/";

        if (isProduction)
        {
            // default response_mode=form_post (the code stays out of the ingress access logs): the callback is a
            // cross-site POST, so the correlation/nonce cookies must be SameSite=None + Secure
            options.CorrelationCookie.SameSite = SameSiteMode.None;
            options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.Always;
            options.NonceCookie.SameSite = SameSiteMode.None;
            options.NonceCookie.SecurePolicy = CookieSecurePolicy.Always;
        }
        else
        {
            // plain HTTP: SameSite=None without Secure is rejected by the browsers, so query + Lax
            options.ResponseMode = OpenIdConnectResponseMode.Query;
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.NonceCookie.SameSite = SameSiteMode.Lax;
            options.NonceCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        }

        // redirect URIs (PublicBaseUrl), 401 for API calls, id token for the logout, sign-in failures
        options.EventsType = typeof(OidcEvents);
    }
}
