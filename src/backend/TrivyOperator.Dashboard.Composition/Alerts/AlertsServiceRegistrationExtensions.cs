using TrivyOperator.Dashboard.Application.Alerts.Abstractions;
using TrivyOperator.Dashboard.Application.Alerts.Models;
using TrivyOperator.Dashboard.Application.Alerts.Queries.Models;
using TrivyOperator.Dashboard.Application.Alerts.Queries.Services;
using TrivyOperator.Dashboard.Application.Alerts.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Composition.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache.Abstractions;
using TrivyOperator.Dashboard.Api.Alerts.Publishers;

namespace TrivyOperator.Dashboard.Composition.Alerts;

public static class AlertsServiceRegistrationExtensions
{
    public static void AddAlertsRelatedServices(this IServiceCollection services)
    {
        CompositionLogger.Logger?.LogInformation("Adding Alerts related services");
        
        services.AddSignalR();
        services.AddSingleton<ICache<AlertKey, Alert>, Cache<AlertKey, Alert>>();
        services.AddSingleton<IAlertPublisher, AlertPublisher>();
        services.AddTransient<IAlertsService, AlertsService>();
    }
}
