using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;

namespace TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Services;

// a parsed WWW-Authenticate challenge of a 401: Bearer realm="…",service="…",scope="…" or Basic realm="…"
public sealed record WwwAuthenticateChallenge(string Scheme, string? Realm, string? Service, string? Scope)
{
    public bool IsBearer => Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase);
    public bool IsBasic => Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase);

    // the first Bearer or Basic challenge (Bearer preferred)
    public static bool TryParse(
        HttpResponseMessage response,
        [NotNullWhen(true)] out WwwAuthenticateChallenge? challenge
    )
    {
        challenge = null;

        foreach (AuthenticationHeaderValue header in response.Headers.WwwAuthenticate.OrderBy(static x =>
                     x.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) ? 0 : 1
                 ))
        {
            if (!header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) &&
                !header.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Dictionary<string, string> parameters = ParseParameters(header.Parameter);

            challenge = new WwwAuthenticateChallenge(
                header.Scheme,
                parameters.GetValueOrDefault("realm"),
                parameters.GetValueOrDefault("service"),
                parameters.GetValueOrDefault("scope")
            );

            return true;
        }

        return false;
    }

    // key="value" pairs separated by commas; commas inside quotes (a scope with several actions) are kept
    private static Dictionary<string, string> ParseParameters(string? value)
    {
        Dictionary<string, string> result = new(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(value))
        {
            return result;
        }

        int i = 0;

        while (i < value.Length)
        {
            while (i < value.Length && (value[i] == ',' || char.IsWhiteSpace(value[i])))
            {
                i++;
            }

            int equals = value.IndexOf('=', i);

            if (equals < 0)
            {
                break;
            }

            string key = value[i..equals].Trim();
            i = equals + 1;
            string parameter;

            if (i < value.Length && value[i] == '"')
            {
                int end = value.IndexOf('"', i + 1);
                end = end < 0 ? value.Length : end;
                parameter = value[(i + 1)..end];
                i = end + 1;
            }
            else
            {
                int end = value.IndexOf(',', i);
                end = end < 0 ? value.Length : end;
                parameter = value[i..end].Trim();
                i = end;
            }

            if (key.Length > 0)
            {
                result[key] = parameter;
            }
        }

        return result;
    }
}
