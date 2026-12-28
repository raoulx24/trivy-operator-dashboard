using TrivyOperator.Dashboard.Application.CveDetails.Options;
using TrivyOperator.Dashboard.Application.Hosting.Options;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Infrastructure.WebSecurity;

namespace TrivyOperator.Dashboard.Composition.Configuration;

public static class TrivyDashboardConfigurationReader
{
    private const string DefaultEndOfLifeConfigFile = "endoflife.config.json";

    public static IConfiguration CreateConfiguration()
    {
        // appsettings.{Environment}.json is optional; for local dev, appsettings.Development.json is git ignored
        // and never published
        string environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ??
                                 Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production";

        IConfigurationBuilder configurationBuilder = new ConfigurationBuilder().AddJsonFile("appsettings.json", true)
            .AddJsonFile($"appsettings.{environmentName}.json", true)
            .AddJsonFile("serilog.config.json", true)
            .AddEnvironmentVariables();
        IConfiguration configuration = configurationBuilder.Build();

        // end of life product mappings: the shipped defaults, then an optional file (e.g. mounted from a configmap)
        // merged over them per key; both are reloaded on change
        // in k8s, use DOTNET_USE_POLLING_FILE_WATCHER=true and no subPath mount
        configurationBuilder.AddJsonFile(DefaultEndOfLifeConfigFile, true, true);

        string? endOfLifeConfigFile = configuration.GetValue<string>("EndOfLife:ProductMappingsFile");

        if (!string.IsNullOrWhiteSpace(endOfLifeConfigFile))
        {
            configurationBuilder.AddJsonFile(endOfLifeConfigFile, true, true);
        }

        // image updates mappings: an optional file (e.g. mounted from a configmap) with ImageUpdates:RegistryMappings
        // and / or ImageUpdates:RepositoryMappings sections, reloaded on change (same k8s notes as above)
        string? imageUpdatesMappingsFile = configuration.GetValue<string>("ImageUpdates:MappingsFile");

        if (!string.IsNullOrWhiteSpace(imageUpdatesMappingsFile))
        {
            configurationBuilder.AddJsonFile(imageUpdatesMappingsFile, true, true);
        }

        configuration = configurationBuilder.Build();

        string? tempFolder = configuration.GetSection("FileExport")["TempFolder"];
        if (!string.IsNullOrEmpty(tempFolder))
        {
            return configuration;
        }

        Dictionary<string, string?> inMemorySettings = new()
        {
            {
                "FileExport:TempFolder", Path.GetTempPath()
            },
        };
        configurationBuilder.AddInMemoryCollection(inMemorySettings);
        configuration = configurationBuilder.Build();

        return configuration;
    }

    internal static Dictionary<string, bool> LoadEnabledTrivyReports(this IConfiguration configuration)
    {
        Dictionary<string, bool> result = new(StringComparer.OrdinalIgnoreCase);

        IConfigurationSection section = configuration.GetSection("EnabledTrivyReports");

        foreach (IConfigurationSection child in section.GetChildren())
        {
            result[child.Key] = child.Get<bool>();
        }

        return result;
    }

    internal static Dictionary<string, bool> LoadTrivyReportsInFileRepo(this IConfiguration configuration)
    {
        Dictionary<string, bool> result = new(StringComparer.OrdinalIgnoreCase);

        IConfigurationSection section = configuration.GetSection("FileRepository");

        foreach (IConfigurationSection child in section.GetChildren())
        {
            // any case: the key comes as written in appsettings.json or in the (upper case) environment variable
            if (!child.Key.EndsWith("CrSubpath", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string reportName = child.Key[..^"CrSubpath".Length];

            result[reportName] = !string.IsNullOrWhiteSpace(child.Value);
        }

        return result;
    }

    internal static bool LoadUseDefaultContext(this IConfiguration config) =>
        config.GetValue<bool>("Kubernetes:UseDefaultContext");

    internal static bool LoadUseFileRepository(this IConfiguration config) =>
        !string.IsNullOrEmpty(config.GetValue<string>("FileRepository:BasePath"));

    internal static bool LoadUseStaticNamespaceService(this IConfiguration config) =>
        !string.IsNullOrWhiteSpace(config.GetValue<string>("Kubernetes:NamespaceList"));

    internal static bool LoadUseHistory(this IConfiguration config) => config.GetValue<bool>("History:Enabled");

    internal static bool LoadUseScanOnDemand(this IConfiguration config) =>
        config.GetValue("ScanOnDemand:Enabled", false);

    internal static bool LoadUseAuthentication(this IConfiguration config) =>
        config.GetValue("Authentication:Enabled", false);

    // the top-level PublicBaseUrl, parsed; throws for an invalid value (startup failure); https only in production
    internal static PublicAddress LoadPublicAddress(this IConfiguration config, IHostEnvironment environment) =>
        PublicAddress.Parse(config.Get<PublicAddressOptions>()?.PublicBaseUrl, environment.IsProduction());

    internal static bool LoadUseGithub(this IConfiguration config) =>
        config.GetValue<bool>("GitHub:ServerCheckForUpdates");

    internal static bool LoadUseEndOfLife(this IConfiguration config) => config.GetValue("EndOfLife:Enabled", true);

    internal static bool LoadUseImageUpdates(this IConfiguration config) =>
        config.GetValue("ImageUpdates:Enabled", true);

    internal static bool LoadUseCveEnrichment(this IConfiguration config) =>
        config.GetValue("CveEnrichment:Enabled", true);

    internal static bool LoadUseCveEnrichmentSource(this IConfiguration config, string source) =>
        config.GetValue($"CveEnrichment:{source}:Enabled", true);

    internal static bool LoadUseCveDetails(this IConfiguration config) => config.GetValue("CveDetails:Enabled", true);

    internal static bool LoadCveDetailsAllowAnyCve(this IConfiguration config) =>
        config.GetValue("CveDetails:AllowAnyCve", true);

    // CveOrg (default) or Nvd - checked by the composition
    internal static string LoadCveDetailsProvider(this IConfiguration config) =>
        config.GetValue("CveDetails:Provider", CveDetailsProviders.CveOrg)!.Trim();

    internal static bool LoadUseAdvisoryDetails(this IConfiguration config) =>
        config.GetValue("AdvisoryDetails:Enabled", true);

    internal static bool LoadAdvisoryDetailsAllowAnyId(this IConfiguration config) =>
        config.GetValue("AdvisoryDetails:AllowAnyId", false);

    // VulnerabilityReport or ClusterVulnerabilityReport - the only sources of CVEs and OS info
    internal static bool LoadUseAnyVulnerabilityReport(this IConfiguration config)
    {
        Dictionary<string, bool> enabledReports = config.LoadEnabledTrivyReports();

        return enabledReports.GetValueOrDefault(nameof(VulnerabilityReport)) ||
               enabledReports.GetValueOrDefault(nameof(ClusterVulnerabilityReport));
    }

    // the vulnerability reports are watched (event pipeline, slim reports and their details stores) only in the
    // default context; in the file repository and multi-context modes they are read on demand
    internal static bool LoadWatchVulnerabilityReports(this IConfiguration config) =>
        !config.LoadUseFileRepository() && config.LoadUseDefaultContext();

    // an empty port (the default of the Helm chart) means no exporter, like a missing one
    internal static bool LoadUsePrometheusExporter(this IConfiguration config) =>
        (config.GetValue<bool?>("OpenTelemetry:Enabled") ?? false) &&
        !string.IsNullOrWhiteSpace(config["OpenTelemetry:PrometheusExporterPort"]);

    internal static int GetPort(this IConfiguration configuration, string key, int defaultPort)
    {
        string? value = configuration[key];

        return int.TryParse(value, out int port) && port is >= 1024 and <= 65535 ? port : defaultPort;
    }
}
