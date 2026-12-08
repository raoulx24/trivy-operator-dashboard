namespace TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator.Abstractions;

public interface IPersistenceMigration
{
    uint Order { get; }
    string Name { get; }
    Task RunAsync(CancellationToken ctx = default);
}
