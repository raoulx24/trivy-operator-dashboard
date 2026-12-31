using k8s;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrivyOperator.Dashboard.Api.Home.Controllers;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Abstractions;
using TrivyOperator.Dashboard.Composition.Api;
using TrivyOperator.Dashboard.Composition.Authentication;
using TrivyOperator.Dashboard.Composition.Health;
using TrivyOperator.Dashboard.Composition.Observability;
using TrivyOperator.Dashboard.Composition.ScanOnDemand;
using TrivyOperator.Dashboard.Composition.Tests.Fakes;
using TrivyOperator.Dashboard.Composition.TrivyOperatorDashboard;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.ClientFactory.Abstractions;

namespace TrivyOperator.Dashboard.Composition.Tests;

// the whole app is put together as in Program.cs, but it is not started: no request to a cluster, Redis or a web site
public sealed class ApplicationTests : IDisposable
{
    private const string KubeConfig = """
        apiVersion: v1
        kind: Config
        current-context: one
        clusters:
          - name: made-up
            cluster:
              server: https://cluster.example.com
        users:
          - name: made-up
            user:
              token: made-up
        contexts:
          - name: one
            context:
              cluster: made-up
              user: made-up
          - name: two
            context:
              cluster: made-up
              user: made-up
        """;

    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("tod-tests-");

    public void Dispose() => folder.Delete(true);

    // a service that is not registered is otherwise found by the user, with the first request that needs it
    [Theory]
    [InlineData("")]
    [InlineData("History:Enabled=false")]
    [InlineData("ScanOnDemand:Enabled=true")]
    [InlineData("EnabledTrivyReports:ClusterVulnerabilityReport=false")]
    [InlineData("Kubernetes:NamespaceList=team-a,team-b")]
    [InlineData("Kubernetes:UseDefaultContext=false")]
    [InlineData("FileRepository:BasePath={folder}")]
    [InlineData(
        "Authentication:Enabled=true;Authentication:Oidc:Authority=https://login.example.com;" +
        "Authentication:Oidc:ClientId=made-up;Authentication:Oidc:ClientSecret=made-up;" +
        "Authentication:DataProtection:KeysPath={folder}"
    )]
    public async Task Every_service_can_be_created(string settings)
    {
        string kubeConfigFile = Path.Combine(folder.FullName, "kubeconfig");
        await File.WriteAllTextAsync(kubeConfigFile, KubeConfig, TestContext.Current.CancellationToken);
        WebApplicationBuilder builder = Builder(
            TestSettings.With(
                $"Kubernetes:KubeConfigFileName={kubeConfigFile};{settings.Replace("{folder}", folder.FullName)}"
            )
        );

        // checks the services that are used once per request too
        await using WebApplication app = builder.Build();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();

        // the settings that stop the start
        app.Services.GetService<IStartupValidator>()?.Validate();
        List<string> failures = [];
        foreach (Type type in builder.Services.Select(x => x.ServiceType).Where(IsOurs).Distinct())
        {
            Try(type.ToString(), () => scope.ServiceProvider.GetServices(type).ToList());
        }

        foreach (Type type in typeof(HomeController).Assembly.GetTypes()
                     .Where(x => !x.IsAbstract && x.IsAssignableTo(typeof(ControllerBase))))
        {
            Try(type.Name, () => ActivatorUtilities.CreateInstance(scope.ServiceProvider, type));
        }

        foreach (HealthCheckRegistration check in app.Services
                     .GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations)
        {
            Try(check.Name, () => check.Factory(scope.ServiceProvider));
        }

        Assert.Empty(failures);

        void Try(string name, Func<object> create)
        {
            try
            {
                create();
            }
            catch (Exception ex)
            {
                failures.Add($"{name}: {ex.Message}");
            }
        }
    }

    // the pattern would match nothing, so a denied registry would be asked
    [Theory]
    [InlineData("ImageUpdates:RegistryAllowList")]
    [InlineData("ImageUpdates:RegistryDenyList")]
    public void Invalid_registry_list_of_the_image_updates_stops_the_start(string key)
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            Builder(TestSettings.With($"ImageUpdates:Enabled=true;{key}=https://docker.io"))
        );

        Assert.Contains(key, exception.Message);
    }

    [Theory]
    [InlineData("KeepDays=0", "History:Retention:KeepDays must be at least 1.")]
    [InlineData("KeepLast=1", "History:Retention:KeepLast must be at least 2.")]
    public async Task Invalid_retention_of_the_history_stops_the_start(string setting, string message)
    {
        await using WebApplication app = Builder(TestSettings.With($"History:Retention:{setting}")).Build();

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() =>
            app.Services.GetRequiredService<IStartupValidator>().Validate()
        );

        Assert.Equal(message, exception.Message);
    }

    // without the history nothing is cleaned
    [Fact]
    public async Task Retention_is_not_checked_without_the_history()
    {
        await using WebApplication app = Builder(
            TestSettings.With("History:Enabled=false;History:Retention:KeepLast=1")
        ).Build();

        app.Services.GetService<IStartupValidator>()?.Validate();
    }

    // the client reports a timeout as a cancellation; the rest of the app does not need the feature
    [Fact]
    public async Task Timeout_of_the_scan_on_demand_checks_turns_off_only_the_feature()
    {
        string kubeConfigFile = Path.Combine(folder.FullName, "kubeconfig");
        await File.WriteAllTextAsync(kubeConfigFile, KubeConfig, TestContext.Current.CancellationToken);
        IConfiguration configuration = TestSettings.With(
            $"Kubernetes:KubeConfigFileName={kubeConfigFile};ScanOnDemand:Enabled=true"
        );
        WebApplicationBuilder builder = Builder(configuration);
        builder.Services.AddSingleton<IKubernetesClientFactory, TimingOutClientFactory>();
        await using WebApplication app = builder.Build();

        await app.RunScanOnDemandStartupChecksAsync(configuration, TestContext.Current.CancellationToken);

        IScanOnDemandAvailability availability = app.Services.GetRequiredService<IScanOnDemandAvailability>();
        Assert.False(availability.IsAvailable);
        Assert.Contains("The Kubernetes checks could not run: timed out", availability.Reason);
    }

    private sealed class TimingOutClientFactory : IKubernetesClientFactory
    {
        public k8s.Kubernetes GetClient(ContextName contextName) => new(
            new KubernetesClientConfiguration { Host = "https://cluster.example.com", },
            new TimingOutHandler()
        );
    }

    private sealed class TimingOutHandler : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ctx) =>
            throw new TaskCanceledException("timed out");
    }

    private static bool IsOurs(Type type) => !type.ContainsGenericParameters &&
                                             (type == typeof(IHostedService) ||
                                              type.ToString().Contains("TrivyOperator.Dashboard"));

    private WebApplicationBuilder Builder(IConfiguration configuration)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                ApplicationName = "TrivyOperator.Dashboard",
                ContentRootPath = folder.FullName,
                EnvironmentName = Environments.Production,
            }
        );
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddConfiguration(configuration);
        builder.Logging.ClearProviders();
        builder.Host.UseDefaultServiceProvider(x => x.ValidateScopes = x.ValidateOnBuild = true);

        builder.Services.AddApiServices(configuration, builder.Environment);
        builder.Services.AddAuthenticationServices(configuration, builder.Environment);
        builder.Services.AddObservabilityServices(configuration, builder.Environment.ApplicationName);
        builder.Services.AddHealthServices();
        builder.Services.AddTrivyOperatorDashboardServices(configuration);

        return builder;
    }
}