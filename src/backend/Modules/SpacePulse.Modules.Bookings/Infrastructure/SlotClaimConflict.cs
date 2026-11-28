using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace SpacePulse.Modules.Bookings.Infrastructure;

/// <summary>Which slot-claim key was violated (backstop mapping, feat-002 design §2 step 4).</summary>
internal enum SlotClaimConflictKind
{
    Room,
    User,
}

/// <summary>
/// Maps an SQLite PRIMARY KEY/UNIQUE violation on a claim table to a conflict (ADR-0004 amendment): code 19 with
/// extended code 1555 (PRIMARYKEY) or 2067 (UNIQUE). Anything else is not a claim conflict and must propagate.
/// </summary>
internal static class SlotClaimConflict
{
    public const int SqliteConstraint = 19;
    public const int SqliteConstraintPrimaryKey = 1555;
    public const int SqliteConstraintUnique = 2067;

    public static bool TryMap(Exception exception, out SlotClaimConflictKind kind)
    {
        kind = default;
        var sqlite = exception switch
        {
            SqliteException direct => direct,
            DbUpdateException { InnerException: SqliteException inner } => inner,
            _ => null,
        };

        if (sqlite is not { SqliteErrorCode: SqliteConstraint }
            || sqlite.SqliteExtendedErrorCode is not (SqliteConstraintPrimaryKey or SqliteConstraintUnique))
        {
            return false;
        }

        if (sqlite.Message.Contains(BookingsDbContext.RoomSlotClaimsTable, StringComparison.Ordinal))
        {
            kind = SlotClaimConflictKind.Room;
            return true;
        }

        if (sqlite.Message.Contains(BookingsDbContext.UserSlotClaimsTable, StringComparison.Ordinal))
        {
            kind = SlotClaimConflictKind.User;
            return true;
        }

        return false;
    }
}
