using Microsoft.Data.Sqlite;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.BuildingBlocks.Persistence;

namespace SpacePulse.Host.Infrastructure;

/// <summary>
/// Runs before every other hosted service (registered first): enables SQLite WAL (ADR-0004), then applies each
/// module's migrations + idempotent seed in module order (Identity → Rooms → DeviceIntegration).
/// </summary>
internal sealed partial class ModuleInitializationService(
    IServiceProvider services,
    IConfiguration configuration,
    ILogger<ModuleInitializationService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using (var connection = new SqliteConnection(SpacePulseDatabase.GetConnectionString(configuration)))
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA journal_mode=WAL;";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var scope = services.CreateAsyncScope();
        foreach (var initializer in scope.ServiceProvider.GetServices<IModuleInitializer>().OrderBy(i => i.Order))
        {
            await initializer.InitializeAsync(cancellationToken);
            LogInitialized(logger, initializer.ModuleName);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Module {Module} initialized")]
    private static partial void LogInitialized(ILogger logger, string module);
}
