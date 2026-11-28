using TrivyOperator.Dashboard.Api.Alerts.Hubs;
using TrivyOperator.Dashboard.Api.ScanOnDemand.Hubs;

namespace TrivyOperator.Dashboard.Composition.Api;

public static class ApiEndpointExtensions
{
    public static void MapApiEndpoints(this WebApplication app)
    {
        app.MapControllers();
        // CloseOnAuthenticationExpiration: SignalR checks the user only at connect; this closes the connection when the
        // session's expiry (as known at connect) passes, the client reconnects with the renewed cookie or gets a 401.
        // No effect with authentication off
        app.MapHub<AlertsHub>("/alerts-hub", options => options.CloseOnAuthenticationExpiration = true);
        // mapped also when scan on demand is off: it has no server methods, and the frontend connects only when enabled
        app.MapHub<ScanOnDemandHub>(
            "/scan-on-demand-hub",
            options => options.CloseOnAuthenticationExpiration = true);
        // the only way index.html is served (see UseApiPipeline): needs a signed-in user when authentication is on
        app.MapFallbackToFile("index.html", ApiPipelineExtensions.CreateStaticFileOptions());
    }
}
