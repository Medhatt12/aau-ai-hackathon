using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace SpacePulse.BuildingBlocks.Persistence;

/// <summary>Shared SQLite settings (ADR-0004): one database file, one DbContext per module.</summary>
public static class SpacePulseDatabase
{
    public const string ConnectionStringName = "SpacePulse";
    public const string DefaultConnectionString = "Data Source=spacepulse.db";

    /// <summary>Reads <c>ConnectionStrings:SpacePulse</c> and normalises it (busy timeout ≥ 5 s).</summary>
    public static string GetConnectionString(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var configured = configuration.GetConnectionString(ConnectionStringName);
        var builder = new SqliteConnectionStringBuilder(string.IsNullOrWhiteSpace(configured) ? DefaultConnectionString : configured);
        if (builder.DefaultTimeout < 5)
        {
            builder.DefaultTimeout = 5;
        }

        return builder.ToString();
    }

    /// <summary>Configures a module DbContext on the shared SQLite file with its own migrations history table.</summary>
    public static DbContextOptionsBuilder UseModuleSqlite(this DbContextOptionsBuilder options, string connectionString, string migrationsHistoryTable)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.UseSqlite(connectionString, sqlite => sqlite.MigrationsHistoryTable(migrationsHistoryTable));
    }

    /// <summary>Connection string for probes that must not create a missing database file.</summary>
    public static string ForProbe(string connectionString)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        if (builder.Mode is SqliteOpenMode.ReadWriteCreate)
        {
            builder.Mode = SqliteOpenMode.ReadWrite;
        }

        builder.Pooling = false;
        return builder.ToString();
    }
}
