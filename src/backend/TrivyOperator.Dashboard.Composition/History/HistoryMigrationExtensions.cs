﻿using TrivyOperator.Dashboard.Composition.DistributedCache;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator.Abstractions;

namespace TrivyOperator.Dashboard.Composition.History;

public static class HistoryMigrationExtensions
{
    internal static void AddHistoryMigrationServices(this IServiceCollection services)
    {
        services.AddPersistenceMigrationRunner();

        services.AddSingleton<IPersistenceMigration, VulnerabilityReportsHistoryV2Migration>();
    }
}
