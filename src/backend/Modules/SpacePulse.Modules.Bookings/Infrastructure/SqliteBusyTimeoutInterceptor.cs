using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace SpacePulse.Modules.Bookings.Infrastructure;

/// <summary>
/// ADR-0004 amendment / design §2.5: sets SQLite's native busy handler (<c>PRAGMA busy_timeout=5000</c>) on every
/// Bookings connection, so a writer waiting for the <c>BEGIN IMMEDIATE</c> lock retries with SQLite's fine-grained
/// backoff instead of Microsoft.Data.Sqlite's coarse retry loop. No EF retry strategy is used.
/// </summary>
internal sealed class SqliteBusyTimeoutInterceptor : DbConnectionInterceptor
{
    public const int BusyTimeoutMilliseconds = 5000;

    private const string Pragma = "PRAGMA busy_timeout = 5000;";

    public static readonly SqliteBusyTimeoutInterceptor Instance = new();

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
