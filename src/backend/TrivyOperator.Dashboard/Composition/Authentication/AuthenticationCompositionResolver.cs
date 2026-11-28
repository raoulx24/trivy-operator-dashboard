using TrivyOperator.Dashboard.Application.Authentication.Options;
using TrivyOperator.Dashboard.Composition.Configuration;

namespace TrivyOperator.Dashboard.Composition.Authentication;

internal static class AuthenticationCompositionResolver
{
    // fail closed: enabled but misconfigured throws - the app never falls back to running unauthenticated
    internal static AuthenticationCompositionMode Resolve(IConfiguration configuration)
    {
        if (!configuration.LoadUseAuthentication())
        {
            return AuthenticationCompositionMode.Disabled;
        }

        AuthenticationOptions options =
            configuration.GetSection("Authentication").Get<AuthenticationOptions>() ?? new AuthenticationOptions();
        List<string> errors = Validate(options);

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Authentication is enabled but misconfigured (the app does not start unauthenticated): " +
                string.Join("; ", errors));
        }

        return AuthenticationCompositionMode.Enabled;
    }

    private static List<string> Validate(AuthenticationOptions options)
    {
        List<string> errors = [];

        if (!IsHttpUri(options.Oidc.Authority, out _))
        {
            errors.Add("Authentication:Oidc:Authority must be an absolute http(s) URL");
        }

        if (string.IsNullOrWhiteSpace(options.Oidc.ClientId))
        {
            errors.Add("Authentication:Oidc:ClientId is empty");
        }

        if (string.IsNullOrWhiteSpace(options.Oidc.ClientSecret))
        {
            errors.Add("Authentication:Oidc:ClientSecret is empty");
        }

        if (options.Session.IdleTimeoutMinutes <= 0)
        {
            errors.Add("Authentication:Session:IdleTimeoutMinutes must be positive");
        }

        if (options.Session.AbsoluteTimeoutHours <= 0)
        {
            errors.Add("Authentication:Session:AbsoluteTimeoutHours must be positive");
        }
        else if (options.Session.IdleTimeoutMinutes > options.Session.AbsoluteTimeoutHours * 60)
        {
            errors.Add("Authentication:Session:IdleTimeoutMinutes must not exceed AbsoluteTimeoutHours");
        }

        // PublicBaseUrl is validated with the API services (it is not only about authentication)
        return errors;
    }

    private static bool IsHttpUri(string? value, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Uri? uri) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}

internal enum AuthenticationCompositionMode
{
    Disabled,
    Enabled,
}
