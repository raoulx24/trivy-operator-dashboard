using Microsoft.Extensions.DependencyInjection.Extensions;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator.Abstractions;

namespace TrivyOperator.Dashboard.Composition.DistributedCache;

// the persistence migrations runner, shared by every feature that persists in Redis/Valkey (each one registers its
// own IPersistenceMigration); without any of them, the null runner
public static class PersistenceMigrationServiceRegistrationExtensions
{
    // idempotent, so every feature that persists can call it
    internal static IServiceCollection AddPersistenceMigrationRunner(this IServiceCollection services)
    {
        services.TryAddSingleton<IPersistenceMigrationHistoryStore, PersistenceMigrationHistoryStore>();
        services.TryAddSingleton<IPersistenceMigrationRunner, PersistenceMigrationRunner>();

        return services;
    }

    // after every feature: the null runner when none of them registered the real one
    internal static IServiceCollection AddPersistenceMigrationNullRunner(this IServiceCollection services)
    {
        services.TryAddSingleton<IPersistenceMigrationRunner, PersistenceMigrationNullRunner>();

        return services;
    }

    public static async Task RunPersistenceMigrationsAsync(this WebApplication app)
    {
        IPersistenceMigrationRunner runner = app.Services.GetRequiredService<IPersistenceMigrationRunner>();

        await runner.RunMigrationsAsync();
    }
}
