using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.Energy.Contracts;
using SpacePulse.Modules.Energy.Domain;
using SpacePulse.Modules.Energy.Infrastructure;
using SpacePulse.Modules.Rooms.Contracts;

namespace SpacePulse.Modules.Energy.Application;

/// <summary>
/// E1 <c>GET /sustainability/today</c> (feat-007-008 design §6, ARCH-DEC-ITER04-10/-11, BR-026 v2). Only confirmed Eco time
/// counts: interval <c>[ConfirmedAt, next row's DecidedAt ?? asOf)</c> clipped to <c>[00:00 org-local, asOf]</c>. Never rounds.
/// </summary>
internal sealed class SustainabilityQuery(
    EnergyDbContext db,
    IIndicatorDevices devices,
    IRoomQueries roomQueries,
    IBookingReleaseQueries releases,
    IRoomEnergyQueries energy,
    EcoTimersQuery ecoTimers,
    IOptions<EnergyOptions> options,
    OrganizationTimeZone organization,
    TimeProvider time)
{
    public Task<SustainabilityTodayDto> GetTodayAsync(CancellationToken ct) => GetTodayAsync(time.GetUtcNow(), ct);

    public async Task<SustainabilityTodayDto> GetTodayAsync(DateTimeOffset asOf, CancellationToken ct)
    {
        var settings = options.Value;
        var periodStart = organization.StartOfLocalDay(asOf);
        var deviceRooms = devices.List()
            .GroupBy(d => d.RoomId, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
        var catalog = (await roomQueries.ListAsync(ct)).ToDictionary(r => r.RoomId, StringComparer.Ordinal);
        var todayRows = await db.ModeCommands.AsNoTracking().Where(c => c.DecidedAtUtc >= periodStart).ToListAsync(ct);

        var rooms = new List<SustainabilityRoomDto>(deviceRooms.Count);
        foreach (var device in deviceRooms)
        {
            var history = todayRows.Where(c => string.Equals(c.RoomId, device.RoomId, StringComparison.Ordinal)).ToList();

            // + the latest row before the period (an Eco interval opened on an earlier day).
            var before = await db.ModeCommands.AsNoTracking()
                .Where(c => c.RoomId == device.RoomId && c.DecidedAtUtc < periodStart)
                .OrderByDescending(c => c.DecidedAtUtc)
                .FirstOrDefaultAsync(ct);
            if (before is not null)
            {
                history.Add(before);
            }

            var ecoHours = ConfirmedEcoSeconds(history, periodStart, asOf) / 3600d;
            var powerDelta = settings.PowerDeltaFor(device.RoomId);
            rooms.Add(new SustainabilityRoomDto(
                device.RoomId,
                catalog.TryGetValue(device.RoomId, out var room) ? room.Name : device.RoomId,
                powerDelta,
                ecoHours,
                ecoHours * powerDelta,
                device.EvidenceClass,
                energy.Get(device.RoomId)));
        }

        rooms = rooms.OrderBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.RoomId, StringComparer.Ordinal).ToList();
        var totalHours = rooms.Sum(r => r.EcoHours);
        var totalKwh = rooms.Sum(r => r.EstimatedKwh);

        var released = await releases.GetReleasedAsync(periodStart, asOf, ct);
        var recoveredHours = released.Sum(r => Math.Max(0d, (r.EndUtc - (r.ReleasedAtUtc < r.EndUtc ? r.ReleasedAtUtc : r.EndUtc)).TotalSeconds)) / 3600d;
        var recovered = new RoomHoursRecoveredDto(
            recoveredHours,
            released.Count,
            released.Count(r => r.Status == BookingStatus.AutoReleased),
            released.Count(r => r.Status == BookingStatus.ReleasedEarly));

        return new SustainabilityTodayDto(
            asOf,
            periodStart,
            organization.Id,
            totalHours,
            totalKwh,
            totalKwh * settings.EmissionFactorKgPerKwh,
            settings.PowerDeltaKw,
            settings.EmissionFactorKgPerKwh,
            rooms.Select(r => r.EvidenceClass).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
            recovered,
            rooms,
            ecoTimers.Get());
    }

    /// <summary>
    /// Σ confirmed Eco seconds of one room's history within <c>[periodStart, asOf]</c>. Pending, Superseded and Unconfirmed
    /// Eco rows count zero (BR-026 v2); any next row (incl. resync) ends the interval.
    /// </summary>
    internal static double ConfirmedEcoSeconds(IEnumerable<ModeCommand> history, DateTimeOffset periodStart, DateTimeOffset asOf)
    {
        var ordered = history.OrderBy(c => c.DecidedAtUtc).ToList();
        var total = 0d;
        for (var i = 0; i < ordered.Count; i++)
        {
            var row = ordered[i];
            if (row.Mode != EnergyMode.Eco || row.State is not (CommandState.Confirmed or CommandState.ConfirmedLate) || row.ConfirmedAtUtc is not { } confirmedAt)
            {
                continue;
            }

            var end = i + 1 < ordered.Count ? ordered[i + 1].DecidedAtUtc : asOf;
            var from = confirmedAt > periodStart ? confirmedAt : periodStart;
            var to = end < asOf ? end : asOf;
            if (to > from)
            {
                total += (to - from).TotalSeconds;
            }
        }

        return total;
    }
}
