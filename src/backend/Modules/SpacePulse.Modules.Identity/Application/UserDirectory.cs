using Microsoft.EntityFrameworkCore;
using SpacePulse.Modules.Identity.Contracts;
using SpacePulse.Modules.Identity.Infrastructure;

namespace SpacePulse.Modules.Identity.Application;

/// <summary>Batched display-name lookup for other modules (feat-002 design §1, one query per call).</summary>
internal sealed class UserDirectory(IdentityDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var ids = userIds.Distinct().ToList();
        return await db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
    }
}
