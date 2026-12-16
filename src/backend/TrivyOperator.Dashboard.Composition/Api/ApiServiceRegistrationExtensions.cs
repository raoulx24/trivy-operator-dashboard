using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Formatters;
using System.Net;
using System.Text.Json;
using TrivyOperator.Dashboard.Api.Alerts.Serializations;
using TrivyOperator.Dashboard.Api.AppVersions.Serializations;
using TrivyOperator.Dashboard.Api.Authentication.Serializations;
using TrivyOperator.Dashboard.Api.BackendSettings.Serializations;
using TrivyOperator.Dashboard.Api.CveDetails.Serializations;
using TrivyOperator.Dashboard.Api.CveEnrichment.Serializations;
using TrivyOperator.Dashboard.Api.EndOfLife.Serializations;
using TrivyOperator.Dashboard.Api.History.Serializations;
using TrivyOperator.Dashboard.Api.Home.Serializations;
using TrivyOperator.Dashboard.Api.ImageOverview.Serializations;
using TrivyOperator.Dashboard.Api.ImageUpdates.Serializations;
using TrivyOperator.Dashboard.Api.ScanOnDemand.Serializations;
using TrivyOperator.Dashboard.Api.Serialization;
using TrivyOperator.Dashboard.Api.Trivy.Serializations;
using TrivyOperator.Dashboard.Api.VulnerabilityOverview.Serializations;
using TrivyOperator.Dashboard.Application.Hosting.Options;
using TrivyOperator.Dashboard.Composition.Configuration;
using TrivyOperator.Dashboard.Composition.Shared;
using TrivyOperator.Dashboard.Infrastructure.Shared.JsonConverters;
using TrivyOperator.Dashboard.Infrastructure.StaticFiles;
using TrivyOperator.Dashboard.Infrastructure.WebSecurity;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using IPNetwork = System.Net.IPNetwork;
using KubernetesApiJsonContext = TrivyOperator.Dashboard.Api.Kubernetes.Serializations.KubernetesApiJsonContext;
using KubernetesNamespacesApiJsonContext =
    TrivyOperator.Dashboard.Api.Kubernetes.Serializations.KubernetesNamespacesApiJsonContext;
using WatcherStatusApiJsonContext = TrivyOperator.Dashboard.Api.Kubernetes.Serializations.WatcherStatusApiJsonContext;


namespace TrivyOperator.Dashboard.Composition.Api;

public static class ApiServiceRegistrationExtensions
{
    public static void AddApiServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment
    )
    {
        services.Configure<JsonOptions>(options => ConfigureJson(options.SerializerOptions));

        // the public address (PublicBaseUrl): redirect URIs, own origin, path base; invalid stops the app here
        services.AddOptions<PublicAddressOptions>().Bind(configuration);
        PublicAddress publicAddress = configuration.LoadPublicAddress(environment);
        services.AddSingleton(publicAddress);

        if (publicAddress.BaseUrl is not null)
        {
            CompositionLogger.Logger?.LogInformation("Public base URL: {PublicBaseUrl}", publicAddress.BaseUrl);
        }

        services.AddTrustedProxies(configuration);

        services.AddHttpClient();
        services.AddHttpContextAccessor();
        services.AddProblemDetails();

        services.AddCrossOriginProtection(configuration);

        services.AddSingleton<SecurityHeadersMiddleware>();
        services.AddSingleton<PrecompressedStaticFilesMiddleware>();

        if (!environment.IsProduction())
        {
            services.AddEndpointsApiExplorer();

            services.AddSwaggerGen(options =>
                {
                    options.SupportNonNullableReferenceTypes();
                }
            );
        }

        services.AddControllersWithViews(ConfigureMvcOptions)
            .AddJsonOptions(options => ConfigureJson(options.JsonSerializerOptions));
    }

    // who may set X-Forwarded-*; both lists empty: everybody (the middleware's rule when both are empty)
    private static void AddTrustedProxies(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<TrustedProxyOptions>().Bind(configuration.GetSection("ForwardedHeaders"));
        TrustedProxyOptions trustedProxyOptions =
            configuration.GetSection("ForwardedHeaders").Get<TrustedProxyOptions>() ?? new TrustedProxyOptions();

        List<IPNetwork> knownNetworks = SplitList(trustedProxyOptions.KnownNetworks)
            .Select(value => IPNetwork.TryParse(value, out IPNetwork network) ? network
                : throw new InvalidOperationException(
                    $"ForwardedHeaders:KnownNetworks: '{value}' is not a CIDR (e.g. 10.244.0.0/16)"
                )
            )
            .ToList();
        List<IPAddress> knownProxies = SplitList(trustedProxyOptions.KnownProxies)
            .Select(value => IPAddress.TryParse(value, out IPAddress? address) ? address
                : throw new InvalidOperationException($"ForwardedHeaders:KnownProxies: '{value}' is not an IP address")
            )
            .ToList();

        if (knownNetworks.Count == 0 && knownProxies.Count == 0 && configuration.LoadUseAuthentication())
        {
            CompositionLogger.Logger?.LogWarning(
                "ForwardedHeaders:KnownNetworks and KnownProxies are empty - X-Forwarded-* headers are trusted from " +
                "anybody reaching the pod (client IP in the logs, scheme and host can be faked); set the ingress networks"
            );
        }

        services.Configure<ForwardedHeadersOptions>(options =>
            {
                // X-Forwarded-Prefix: the ingress path (e.g. NGINX: nginx.ingress.kubernetes.io/x-forwarded-prefix), set as
                // the request path base; PublicBaseUrl with a path wins over it (UseApiPipeline)
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor |
                                           ForwardedHeaders.XForwardedProto |
                                           ForwardedHeaders.XForwardedHost |
                                           ForwardedHeaders.XForwardedPrefix;

                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();

                foreach (IPNetwork network in knownNetworks)
                {
                    options.KnownIPNetworks.Add(network);
                }

                foreach (IPAddress proxy in knownProxies)
                {
                    options.KnownProxies.Add(proxy);
                }
            }
        );
    }

    // CORS and the same-origin check share one origin rule; with authentication on or off
    // only the configured origins, in every environment: the UI is same-origin in production and, through the ng serve
    // proxy, in dev too
    private static void AddCrossOriginProtection(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CrossOriginOptions>().Bind(configuration.GetSection("Cors"));
        CrossOriginOptions crossOriginOptions =
            configuration.GetSection("Cors").Get<CrossOriginOptions>() ?? new CrossOriginOptions();

        List<string> configuredOrigins = SplitList(crossOriginOptions.AllowedOrigins).ToList();
        AllowedOriginsPolicy allowedOriginsPolicy = new(configuredOrigins);

        CompositionLogger.Logger?.LogInformation(
            "Cross-origin requests allowed from: {AllowedOrigins}",
            configuredOrigins.Count > 0 ? string.Join(", ", configuredOrigins) : "none"
        );

        services.AddSingleton(allowedOriginsPolicy);
        services.AddSingleton<SameOriginRequestMiddleware>();

        services.AddCors(options => options.AddDefaultPolicy(configurePolicy =>
                configurePolicy.SetIsOriginAllowed(allowedOriginsPolicy.IsAllowed)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials()
            )
        );
    }

    private static IEnumerable<string> SplitList(string? value) =>
        (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static void ConfigureJson(JsonSerializerOptions options)
    {
        options.TypeInfoResolverChain.Add(ControllersApiJsonContext.Default);

        options.TypeInfoResolverChain.Add(AlertsApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(AppVersionsApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(AuthenticationApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(BackendSettingsApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(CveEnrichmentApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(EndOfLifeApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ImageUpdatesApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(HomeApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(CveDetailsApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(VulnerabilityReportsHistoryApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ScanOnDemandApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(KubernetesApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(KubernetesNamespacesApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(WatcherStatusApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ClusterComplianceReportsApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ClusterConfigAuditReportApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ClusterInfraAssessmentReportApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ClusterRbacAssessmentReportApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ClusterSbomReportApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ClusterVulnerabilityReportApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ConfigAuditReportApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ExposedSecretReportsApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(InfraAssessmentReportApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(RbacAssessmentReportApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(SbomReportApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(SeveritiesApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(ImageOverviewApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(VulnerabilityOverviewApiJsonContext.Default);
        options.TypeInfoResolverChain.Add(VulnerabilityReportsApiJsonContext.Default);

        options.Converters.Add(new DateTimeJsonConverter());
        options.Converters.Add(new DateTimeNullableJsonConverter());
    }

    private static void ConfigureMvcOptions(MvcOptions options)
    {
        options.RespectBrowserAcceptHeader = true;
        options.OutputFormatters.Add(new XmlSerializerOutputFormatter());
        options.Filters.Add(new ProducesAttribute("application/json"));
    }
}
