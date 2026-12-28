using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using System.Diagnostics.Metrics;
using System.Reflection;
using TrivyOperator.Dashboard.Application.Metrics;
using TrivyOperator.Dashboard.Application.Metrics.Abstractions;
using TrivyOperator.Dashboard.Composition.Configuration;
using TrivyOperator.Dashboard.Infrastructure.Metrics;

namespace TrivyOperator.Dashboard.Composition.Observability;

public static class ObservabilityServiceRegistrationExtensions
{
    public static void AddObservabilityServices(
        this IServiceCollection services,
        IConfiguration configuration,
        string applicationName
    )
    {
        string metricsPrefix = applicationName.Replace(".", string.Empty).ToLowerInvariant();

        // always registered (the metrics classes depend on them): without OpenTelemetry nothing listens to the meter
        services.AddMetrics();
        services.AddSingleton(sp => new MetricsMeter(sp.GetRequiredService<IMeterFactory>(), metricsPrefix));
        services.AddSingleton<IMetricsClient, MetricsClient>();

        services.AddOpenTelemetry(
            configuration.GetSection("OpenTelemetry"),
            metricsPrefix,
            configuration.LoadUsePrometheusExporter()
        );
    }

    private static void AddOpenTelemetry(
        this IServiceCollection services,
        IConfiguration configuration,
        string applicationName,
        bool isPrometheusExporterEnabled
    )
    {
        if (configuration.GetValue<bool?>("Enabled") ?? false)
        {
            // string fileVersion =
            //     Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version ?? "0.0";
            // this is AOT friendly
            // TODO: verify build in github
            string fileVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0";

            string? otelEndpoint = configuration.GetValue<string>("OtelEndpoint");
            bool? isConsoleEnabled = configuration.GetValue<bool?>("ConsoleEnabled");
            bool? isAspNetCoreEnabled = configuration.GetValue<bool?>("AspNetCoreInstrumentationEnabled");
            bool? isRuntimeEnabled = configuration.GetValue<bool?>("RuntimeInstrumentationEnabled");
            // an array is a section (one child per item), not a value: GetValue cannot read it
            double[] histogramBounds = configuration.GetSection("HistogramBoundsInMs").Get<double[]>() is
                { Length: > 0, } bounds
                ? bounds : [200, 500, 1000, 5000,];

            services.AddOpenTelemetry()
                .WithTracing(tracingBuilder =>
                    {
                        tracingBuilder.SetResourceBuilder(
                                ResourceBuilder.CreateDefault()
                                    .AddService(applicationName)
                                    .AddAttributes(
                                        new Dictionary<string, object>
                                        {
                                            {
                                                "service.version", fileVersion
                                            },
                                        }
                                    )
                            )
                            .AddHttpClientInstrumentation();
                        if (isConsoleEnabled ?? false)
                        {
                            tracingBuilder.AddConsoleExporter();
                        }

                        if (!string.IsNullOrWhiteSpace(otelEndpoint))
                        {
                            tracingBuilder.AddOtlpExporter(options =>
                                {
                                    options.Endpoint = new Uri(otelEndpoint);
                                    options.Protocol =
                                        (configuration.GetValue<string?>("OtelProtocol")?.ToLowerInvariant() ??
                                         "grpc") ==
                                        "grpc"
                                            ? OtlpExportProtocol.Grpc : OtlpExportProtocol.HttpProtobuf;
                                }
                            );
                        }

                        if (isAspNetCoreEnabled ?? false)
                        {
                            tracingBuilder.AddAspNetCoreInstrumentation(options =>
                                {
                                    options.Filter = context =>
                                    {
                                        string? path = context.Request.Path.Value;
                                        return !((path?.StartsWith("/healthz") ?? false) ||
                                                 (path?.StartsWith("/metrics") ?? false));
                                    };
                                }
                            );
                        }
                    }
                )
                .WithMetrics(metricsBuilder =>
                    {
                        metricsBuilder.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(applicationName))
                            .AddView(
                                "*",
                                new ExplicitBucketHistogramConfiguration
                                {
                                    Boundaries = histogramBounds,
                                    // defaults: [ 0, 5, 10, 25, 50, 75, 100, 250, 500, 750, 1000, 2500, 5000, 7500, 10000 ]
                                }
                            )
                            .AddMeter($"{applicationName}.metrics");
                        if (!string.IsNullOrWhiteSpace(otelEndpoint))
                        {
                            metricsBuilder.AddOtlpExporter(options =>
                                {
                                    options.Endpoint = new Uri(otelEndpoint);
                                    options.Protocol =
                                        (configuration.GetValue<string?>("OTelProtocol")?.ToLowerInvariant() ??
                                         "grpc") ==
                                        "grpc"
                                            ? OtlpExportProtocol.Grpc : OtlpExportProtocol.HttpProtobuf;
                                }
                            );
                        }

                        if (isConsoleEnabled ?? false)
                        {
                            metricsBuilder.AddConsoleExporter();
                        }

                        if (isAspNetCoreEnabled ?? false)
                        {
                            metricsBuilder.AddAspNetCoreInstrumentation();
                        }

                        if (isRuntimeEnabled ?? false)
                        {
                            metricsBuilder.AddRuntimeInstrumentation();
                        }

                        if (isPrometheusExporterEnabled)
                        {
                            metricsBuilder.AddPrometheusExporter();
                        }
                    }
                );
        }
    }
}
