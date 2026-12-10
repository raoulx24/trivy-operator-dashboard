using TrivyOperator.Dashboard.Composition.Configuration;

namespace TrivyOperator.Dashboard.Composition.Observability;

public static class ObservabilityEndpointExtensions
{
    public static void MapObservabilityEndpoints(this WebApplication app, IConfiguration configuration)
    {
        // the Prometheus exporter is registered only when OpenTelemetry is enabled and a port is set (see
        // ObservabilityServiceRegistrationExtensions); without it the scraping endpoint cannot be mapped
        bool isPrometheusExporterEnabled = (configuration.GetValue<bool?>("OpenTelemetry:Enabled") ?? false) &&
                                           configuration["OpenTelemetry:PrometheusExporterPort"] is not null;

        if (app.Environment.IsProduction())
        {
            if (isPrometheusExporterEnabled)
            {
                int metricsPort = configuration.GetPort("OpenTelemetry:PrometheusExporterPort", 8901);

                app.UseOpenTelemetryPrometheusScrapingEndpoint(context =>
                    context.Request.Path == "/metrics" && context.Connection.LocalPort == metricsPort
                );
            }
        }
        else
        {
            app.UseSwagger();
            app.UseSwaggerUI();

            if (isPrometheusExporterEnabled)
            {
                app.UseOpenTelemetryPrometheusScrapingEndpoint();
            }
        }
    }
}
