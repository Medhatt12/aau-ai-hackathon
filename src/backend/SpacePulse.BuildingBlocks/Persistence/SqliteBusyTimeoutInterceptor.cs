using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace SpacePulse.BuildingBlocks.Persistence;

/// <summary>
/// ADR-0004 amendment / feat-002 design §2.5 (moved to BuildingBlocks in ITER-02, design §1.4): sets SQLite's native busy
/// handler (<c>PRAGMA busy_timeout=5000</c>) on every connection of a context that writes on a hot path (Bookings,
/// Occupancy), so a writer waiting for the lock retries with SQLite's fine-grained backoff instead of
/// Microsoft.Data.Sqlite's coarse retry loop. No EF retry strategy is used.
/// </summary>
public sealed class SqliteBusyTimeoutInterceptor : DbConnectionInterceptor
{
    public const int BusyTimeoutMilliseconds = 5000;

    private const string Pragma = "PRAGMA busy_timeout = 5000;";

    private SqliteBusyTimeoutInterceptor()
    {
    }

    public static SqliteBusyTimeoutInterceptor Instance { get; } = new();

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(connection);
        using var command = connection.CreateCommand();
        command.CommandText = Pragma;
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        await using var command = connection.CreateCommand();
        command.CommandText = Pragma;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
