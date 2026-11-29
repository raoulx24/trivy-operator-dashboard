namespace TrivyOperator.Dashboard.Application.Hosting.Options;

// the Cors section; read at startup for the composition. Applies with authentication on or off: the state-changing
// endpoints (scans, rebuilds, recreate, ...) must not be callable, and the API not readable, from other sites
// AllowedOrigins - origins allowed to call the API from another origin, comma delimited, e.g.
// "https://other.example.com". Empty = none, in every environment (the SPA is same-origin: served by the backend in
// production, through the ng serve proxy in dev); never "any origin"
public class CrossOriginOptions
{
    public string AllowedOrigins { get; init; } = string.Empty;
}
