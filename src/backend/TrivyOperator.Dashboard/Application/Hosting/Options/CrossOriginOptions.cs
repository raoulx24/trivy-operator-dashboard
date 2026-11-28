namespace TrivyOperator.Dashboard.Application.Hosting.Options;

// the Cors section; read at startup for the composition. Applies with authentication on or off: the state-changing
// endpoints (scans, rebuilds, recreate, ...) must not be callable, and the API not readable, from other sites
// AllowedOrigins - origins allowed to call the API from another origin, comma delimited, e.g.
// "https://other.example.com". Production: empty = none (the SPA is served from the same origin). Not production:
// empty = any http(s)://localhost / 127.0.0.1 / [::1] origin (ng serve), never "any origin"
public class CrossOriginOptions
{
    public string AllowedOrigins { get; init; } = string.Empty;
}
