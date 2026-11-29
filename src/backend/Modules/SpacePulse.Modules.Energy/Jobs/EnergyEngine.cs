using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.Energy.Application;
using SpacePulse.Modules.Energy.Contracts;
using SpacePulse.Modules.Energy.Domain;
using SpacePulse.Modules.Energy.Infrastructure;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Energy.Jobs;

/// <summary>
/// Eco/Comfort engine (feat-007-008 design §4.1, ARCH-DEC-ITER04-3): the <b>only</b> writer of <c>energy_mode_commands</c>
/// and the only caller of <see cref="IIndicatorCommandPublisher"/>. Wakes on every queued input (occupancy, booking, ack)
/// and on a tick (<c>SpacePulse:Energy:TickIntervalSeconds</c>). Per wake-up, in order: (1) drain inputs / apply acks,
/// (2) rule per device-fed room, (3) retries/timeouts, (4) resync, then refresh the <c>energy</c> snapshot and publish
/// <see cref="RoomModeChanged"/> after commit for every changed room.
/// </summary>
internal sealed partial class EnergyEngine(
    IServiceScopeFactory scopeFactory,
    EnergyInputQueue queue,
    IIndicatorDevices devices,
    IIndicatorCommandPublisher publisher,
    IOccupancyQueries occupancy,
    RoomEnergySnapshots snapshots,
    IIntegrationEventPublisher events,
    IOptions<EnergyTimerOptions> timerOptions,
    IOptions<EnergyOptions> energyOptions,
    TimeProvider time,
    ILogger<EnergyEngine> logger) : BackgroundService
{
    private static readonly Meter Meter = new("SpacePulse.Energy");
    private static readonly Counter<long> Decisions = Meter.CreateCounter<long>("mode_decisions_total");
    private static readonly Counter<long> Outcomes = Meter.CreateCounter<long>("mode_command_outcomes_total");
    private static readonly Histogram<double> AckLatency = Meter.CreateHistogram<double>("mode_ack_latency_seconds", "s");
    private static readonly Counter<long> AcksDiscarded = Meter.CreateCounter<long>("mode_acks_discarded_total");
    private static readonly Counter<long> PublishFailures = Meter.CreateCounter<long>("mode_publish_failures_total");

    /// <summary>
    /// CR-I4-03: total time one wake-up waits for its publish attempts (they run concurrently, each bounded by the 2 s PUBACK
    /// timeout of the transport). An attempt still running at the cap is cancelled and counts as a <c>BrokerUnavailable</c>
    /// attempt (design §5.2: lifecycle unchanged, retried after 5 s). Keeps Comfort ≤ 5 s / board ≤ 2 s under broker degradation.
    /// </summary>
    internal static readonly TimeSpan PublishBudget = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, RoomState> rooms = new(StringComparer.Ordinal);
    private readonly List<ModeCommand> outbox = []; // attempts recorded in the current step, published after its commit
    private readonly List<Task> publishes = []; // publish attempts of the current wake-up (started after their commit)
    private CancellationTokenSource? publishBudget;
    private CancellationTokenSource? publishCancellation;
    private EcoTimers? timers; // read lazily: options are validated by ValidateOnStart, never in the constructor
    private bool loaded;

    private EcoTimers Timers => timers ??= timerOptions.Value.ToTimers();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tick = TimeSpan.FromSeconds(energyOptions.Value.TickIntervalSeconds);
        Task<bool>? inputReady = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Per-iteration failure (e.g. SQLite busy): log type only; RunOnceAsync already dropped the in-memory
                // persisted state, so the next wake-up reloads it from the database (CR-I4-01).
                LogIterationFailed(logger, ex.GetType().Name);
            }

            // Wake on the next input or the next tick, whichever comes first (the input wait is reused across ticks).
            inputReady ??= queue.Reader.WaitToReadAsync(stoppingToken).AsTask();
            using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            var delay = Task.Delay(tick, time, delayCancellation.Token);
            if (await Task.WhenAny(inputReady, delay) == inputReady)
            {
                inputReady = null;
                await delayCancellation.CancelAsync();
            }
        }
    }

    /// <summary>One wake-up (design §4.1). Public to the tests: drives the engine deterministically with a fake clock.</summary>
    internal async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            await RunStepsAsync(ct);
            await Task.WhenAll(publishes); // bounded by PublishBudget (attempts cancelled at the cap count as BrokerUnavailable)
        }
        catch
        {
            // CR-I4-01: a failed step may leave unsaved rows/changes in memory (Latest, Eco/resync bases). Drop them so the
            // next wake-up reloads the committed state instead of updating rows that do not exist. Vacancy clocks are kept.
            ForgetPersistedState();
            throw;
        }
        finally
        {
            await EndPublishesAsync();
        }
    }

    private async Task RunStepsAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EnergyDbContext>();
        var deviceList = devices.List();
        var deviceByRoom = deviceList.GroupBy(d => d.RoomId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var deviceById = deviceList.ToDictionary(d => d.DeviceId, StringComparer.Ordinal);

        outbox.Clear();
        if (!loaded)
        {
            await LoadAsync(db, deviceByRoom.Keys, now, ct);
            await FlushAsync(db, ct);
            loaded = true;
        }

        // (1) Inputs: vacancy clocks reset by every non-Vacant occupancy input; worst presence seen per room (CR-I4-02);
        // acks applied.
        var acks = new List<IndicatorAckReceived>();
        var worstSeen = new Dictionary<string, RoomPresence>(StringComparer.Ordinal);
        while (queue.Reader.TryRead(out var input))
        {
            switch (input)
            {
                case OccupancyInput o:
                    var seen = ToPresence(o.State);
                    if (seen == RoomPresence.Vacant)
                    {
                        Room(o.RoomId).VacantSinceUtc ??= now;
                    }
                    else
                    {
                        Room(o.RoomId).VacantSinceUtc = null;
                    }

                    worstSeen[o.RoomId] = worstSeen.TryGetValue(o.RoomId, out var previous) ? Worst(previous, seen) : seen;
                    break;
                case AckInput a:
                    acks.Add(a.Ack);
                    break;
                default:
                    break; // BookingInput: the rule below re-reads the board
            }
        }

        foreach (var ack in acks)
        {
            await ApplyAckAsync(db, ack, now, ct);
        }

        await FlushAsync(db, ct);

        // (2) Rule for every device-fed room (Atlas has no device ⇒ never evaluated, never commanded).
        var board = deviceByRoom.Count == 0
            ? new Dictionary<string, RoomBookingNowDto>()
            : await scope.ServiceProvider.GetRequiredService<IBookingBoardQueries>().GetNowAsync(now, ct);
        foreach (var device in deviceByRoom.Values)
        {
            var state = Room(device.RoomId);
            var current = ToPresence(occupancy.GetCurrent(device.RoomId).State);
            if (current == RoomPresence.Vacant)
            {
                state.VacantSinceUtc ??= now;
            }
            else
            {
                state.VacantSinceUtc = null;
            }

            // CR-I4-02: an Occupied/Unknown input drained in this wake-up counts even if the store is Vacant again
            // (BR-024 v2: Occupied/Unknown ⇒ Comfort at once, with a history row). The vacancy clock above already restarted.
            var presence = worstSeen.TryGetValue(device.RoomId, out var drained) ? Worst(current, drained) : current;

            var booking = board.GetValueOrDefault(device.RoomId);
            var decision = EcoModeRule.Evaluate(
                new EcoRuleInput(
                    presence,
                    booking?.Now is BoardBookingNow.Booked or BoardBookingNow.CheckedIn,
                    booking?.NextStartUtc,
                    now,
                    state.VacantSinceUtc,
                    state.Latest?.Mode,
                    state.LastEcoDecidedAtUtc),
                Timers);
            state.Reason = decision.Reason;
            state.NextBookingStartUtc = decision.NextBookingStartUtc;
            if (decision.Desired is { } desired && decision.Trigger is { } trigger && (state.Latest is null || state.Latest.Mode != desired))
            {
                Decide(db, state, device, desired, trigger, now);
            }
        }

        await FlushAsync(db, ct);

        // (3) Retries / timeouts of the latest command per room.
        foreach (var state in rooms.Values)
        {
            if (state.Latest is not { } command || !command.IsAttemptDue(now))
            {
                continue;
            }

            if (command.AttemptsExhausted)
            {
                command.TimeOut(now);
                Track(db, command);
                CountOutcome(command);
                LogFinal(logger, command.CommandId, command.RoomId, command.State, command.UnconfirmedReason);
                continue;
            }

            Attempt(db, command, deviceById.GetValueOrDefault(command.DeviceId), now);
        }

        await FlushAsync(db, ct);

        // (4) Resync (design §5.5, cut step 3 — isolated here).
        foreach (var device in deviceByRoom.Values)
        {
            var state = Room(device.RoomId);
            if (device.Connection == DeviceConnection.Online && state.ObservedConnection != DeviceConnection.Online)
            {
                state.OnlineObservedAtUtc = now;
            }

            state.ObservedConnection = device.Connection;
            if (ShouldResync(state, device, now))
            {
                LogResync(logger, device.RoomId, device.DeviceId);
                Decide(db, state, device, state.Latest!.Mode, ModeTrigger.Resync, now);
            }
        }

        await FlushAsync(db, ct);

        // Snapshot + RoomModeChanged (after commit) for every changed room.
        var changed = new List<string>();
        foreach (var device in deviceByRoom.Values)
        {
            var state = Room(device.RoomId);
            if (state.Latest is not { } latest)
            {
                continue; // energy stays null until the room's first decision
            }

            var dto = new RoomEnergyDto(
                device.RoomId,
                latest.Mode.ToString(),
                latest.State.ToString(),
                latest.UnconfirmedReason?.ToString(),
                state.Reason.ToString(),
                state.Reason == ModeReason.BookingSoon ? state.NextBookingStartUtc : null,
                latest.DecidedAtUtc,
                latest.ConfirmedAtUtc,
                device.EvidenceClass);
            if (snapshots.Set(dto))
            {
                changed.Add(device.RoomId);
            }
        }

        foreach (var roomId in changed)
        {
            await events.PublishAsync(new RoomModeChanged(roomId), ct);
        }
    }

    /// <summary>Restart (US-020-AC8): latest row per room, M and resync bases; pending past expiry ⇒ Unconfirmed (no ack).</summary>
    private async Task LoadAsync(EnergyDbContext db, IEnumerable<string> roomIds, DateTimeOffset now, CancellationToken ct)
    {
        ResetPersistedRoomState(); // CR-I4-01: never keep rows that may not be committed (also on the fresh-DB shortcut)
        if (!await db.ModeCommands.AnyAsync(ct))
        {
            return; // fresh database: nothing to restore (keeps the first wake-up cheap)
        }

        foreach (var roomId in roomIds)
        {
            var state = Room(roomId);
            var latest = await db.ModeCommands.AsNoTracking().Where(c => c.RoomId == roomId).OrderByDescending(c => c.DecidedAtUtc).FirstOrDefaultAsync(ct);
            var lastEco = await db.ModeCommands.AsNoTracking().Where(c => c.RoomId == roomId && c.Mode == EnergyMode.Eco).OrderByDescending(c => c.DecidedAtUtc).FirstOrDefaultAsync(ct);
            var lastResync = await db.ModeCommands.AsNoTracking().Where(c => c.RoomId == roomId && c.Trigger == ModeTrigger.Resync).OrderByDescending(c => c.DecidedAtUtc).FirstOrDefaultAsync(ct);
            state.Latest = latest;
            state.LastEcoDecidedAtUtc = lastEco?.DecidedAtUtc;
            state.LastResyncAtUtc = lastResync?.DecidedAtUtc;
            if (latest is not null && latest.IsExpired(now))
            {
                latest.TimeOut(now);
                Track(db, latest);
                CountOutcome(latest);
                LogFinal(logger, latest.CommandId, latest.RoomId, latest.State, latest.UnconfirmedReason);
            }
        }
    }

    /// <summary>§5.1: supersede a pending command, persist the new decision (with its first attempt) before publishing.</summary>
    private void Decide(EnergyDbContext db, RoomState state, IndicatorDeviceDto device, EnergyMode mode, ModeTrigger trigger, DateTimeOffset now)
    {
        // DecidedAt is strictly increasing per room (history order; guards against equal/backward clock readings).
        var decidedAt = state.Latest is { } previous && previous.DecidedAtUtc >= now ? previous.DecidedAtUtc.AddMilliseconds(1) : now;
        if (state.Latest is { IsPending: true } pending)
        {
            pending.Supersede(now);
            Track(db, pending);
            CountOutcome(pending);
            LogFinal(logger, pending.CommandId, pending.RoomId, pending.State, pending.UnconfirmedReason);
        }

        var command = ModeCommand.Decide(Guid.NewGuid(), device.RoomId, device.DeviceId, mode, trigger, decidedAt);
        db.ModeCommands.Add(command);
        state.Latest = command;
        if (mode == EnergyMode.Eco)
        {
            state.LastEcoDecidedAtUtc = decidedAt;
        }

        if (trigger == ModeTrigger.Resync)
        {
            state.LastResyncAtUtc = decidedAt;
        }

        Decisions.Add(1, new KeyValuePair<string, object?>("mode", mode.ToString()), new KeyValuePair<string, object?>("trigger", trigger.ToString()));
        LogDecision(logger, command.CommandId, device.RoomId, device.DeviceId, mode, trigger);
        Attempt(db, command, device, now);
    }

    /// <summary>
    /// §5.1 step 3 / §5.2: device <c>Offline</c> ⇒ final <c>Unconfirmed (DeviceOffline)</c>, no publish. Otherwise the attempt is
    /// recorded and queued; <see cref="FlushAsync"/> commits it and only then publishes (<c>BrokerUnavailable</c>/<c>Invalid</c>
    /// still count as an attempt).
    /// </summary>
    private void Attempt(EnergyDbContext db, ModeCommand command, IndicatorDeviceDto? device, DateTimeOffset now)
    {
        if (device?.Connection == DeviceConnection.Offline)
        {
            command.FailDeviceOffline(now);
            Track(db, command);
            CountOutcome(command);
            LogFinal(logger, command.CommandId, command.RoomId, command.State, command.UnconfirmedReason);
            return;
        }

        command.RecordAttempt(now);
        Track(db, command);
        outbox.Add(command);
    }

    /// <summary>
    /// Commits every change of the current step in one transaction (BR-025: persisted before publish), then starts publishing
    /// the queued attempts concurrently (awaited at the end of the wake-up, CR-I4-03). One short SQLite write per step keeps
    /// writer-lock time low for the other modules.
    /// </summary>
    private async Task FlushAsync(EnergyDbContext db, CancellationToken ct)
    {
        if (db.ChangeTracker.HasChanges())
        {
            await db.SaveChangesAsync(ct);
        }

        var attempts = outbox.Select(c => new IndicatorCommand(
                c.CommandId,
                c.RoomId,
                c.DeviceId,
                c.Mode == EnergyMode.Eco ? IndicatorMode.Eco : IndicatorMode.Comfort,
                c.IssuedAtUtc!.Value,
                c.ExpiresAtUtc!.Value,
                c.Attempts,
                c.Trigger == ModeTrigger.Resync ? IndicatorCommandTrigger.Resync : IndicatorCommandTrigger.Rule))
            .ToList();
        outbox.Clear();
        if (attempts.Count == 0)
        {
            return;
        }

        // CR-I4-03: started now (after the commit), awaited together at the end of the wake-up under PublishBudget.
        if (publishCancellation is null)
        {
            publishBudget = new CancellationTokenSource(PublishBudget, time);
            publishCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct, publishBudget.Token);
        }

        foreach (var attempt in attempts)
        {
            publishes.Add(PublishAttemptAsync(attempt, publishCancellation.Token, ct));
        }
    }

    private async Task PublishAttemptAsync(IndicatorCommand attempt, CancellationToken budget, CancellationToken ct)
    {
        IndicatorPublishOutcome outcome;
        try
        {
            outcome = await publisher.PublishAsync(attempt, budget);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            outcome = IndicatorPublishOutcome.BrokerUnavailable; // wake-up publish budget exhausted: the attempt still counts
        }

        if (outcome != IndicatorPublishOutcome.Published)
        {
            PublishFailures.Add(1, new KeyValuePair<string, object?>("outcome", outcome.ToString()));
            LogPublishFailed(logger, attempt.CommandId, attempt.RoomId, attempt.Attempt, outcome);
        }
    }

    /// <summary>Ends the wake-up's publishes: on a failed wake-up the still running attempts are cancelled and awaited.</summary>
    private async Task EndPublishesAsync()
    {
        if (publishes.Count > 0)
        {
            if (publishCancellation is not null)
            {
                await publishCancellation.CancelAsync(); // no-op on the success path (all attempts already completed)
            }

            await Task.WhenAll(publishes).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            publishes.Clear();
        }

        publishCancellation?.Dispose();
        publishBudget?.Dispose();
        publishCancellation = null;
        publishBudget = null;
    }

    private void ForgetPersistedState()
    {
        loaded = false;
        outbox.Clear();
        ResetPersistedRoomState();
    }

    /// <summary>Clears what <see cref="LoadAsync"/> restores from the database; vacancy clocks and observations stay.</summary>
    private void ResetPersistedRoomState()
    {
        foreach (var state in rooms.Values)
        {
            state.Latest = null;
            state.LastEcoDecidedAtUtc = null;
            state.LastResyncAtUtc = null;
        }
    }

    private static RoomPresence ToPresence(OccupancyState state) => state switch
    {
        OccupancyState.Occupied => RoomPresence.Occupied,
        OccupancyState.Vacant => RoomPresence.Vacant,
        _ => RoomPresence.Unknown,
    };

    /// <summary>Unknown &gt; Occupied &gt; Vacant (CR-I4-02).</summary>
    private static RoomPresence Worst(RoomPresence a, RoomPresence b) => Rank(a) >= Rank(b) ? a : b;

    private static int Rank(RoomPresence presence) => presence switch
    {
        RoomPresence.Unknown => 2,
        RoomPresence.Occupied => 1,
        _ => 0,
    };

    /// <summary>§5.3: correlate an ack with the room's latest command.</summary>
    private async Task ApplyAckAsync(EnergyDbContext db, IndicatorAckReceived ack, DateTimeOffset now, CancellationToken ct)
    {
        var command = rooms.Values.Select(s => s.Latest).FirstOrDefault(c => c is not null && c.CommandId == ack.CommandId);
        if (command is null)
        {
            var row = await db.ModeCommands.AsNoTracking().FirstOrDefaultAsync(c => c.CommandId == ack.CommandId, ct);
            var reason = row is null || !string.Equals(row.DeviceId, ack.DeviceId, StringComparison.Ordinal) ? "unknown_command" : "ack_superseded";
            DiscardAck(ack, reason);
            return;
        }

        if (!string.Equals(command.DeviceId, ack.DeviceId, StringComparison.Ordinal))
        {
            DiscardAck(ack, "unknown_command");
            return;
        }

        var outcome = command.ApplyAck(Map(ack.Result), ack.IndicatorMode, ack.ReceivedAtUtc, now);
        switch (outcome)
        {
            case AckOutcome.Confirmed:
            case AckOutcome.ConfirmedLate:
            case AckOutcome.Unconfirmed:
                Track(db, command);
                CountOutcome(command);
                if (command.LastAttemptAtUtc is { } sent && outcome != AckOutcome.Unconfirmed)
                {
                    AckLatency.Record(Math.Max(0, (ack.ReceivedAtUtc - sent).TotalSeconds));
                }

                LogFinal(logger, command.CommandId, command.RoomId, command.State, command.UnconfirmedReason);
                break;
            case AckOutcome.ModeMismatch:
                DiscardAck(ack, "ack_mode_mismatch");
                break;
            case AckOutcome.Conflict:
                DiscardAck(ack, "ack_conflict");
                break;
            default:
                LogAckIgnored(logger, ack.CommandId, ack.DeviceId, ack.Result, outcome);
                break;
        }
    }

    private static bool ShouldResync(RoomState state, IndicatorDeviceDto device, DateTimeOffset now)
    {
        if (device.Connection != DeviceConnection.Online || state.Latest is not { } latest || latest.IsPending)
        {
            return false;
        }

        if (state.LastResyncAtUtc is { } lastResync && now - lastResync < CommandLifecycle.ResyncGuard)
        {
            return false;
        }

        // (a) Unconfirmed and the device was observed going Offline/Unknown → Online after the command was finalized.
        var cameOnline = latest.State == CommandState.Unconfirmed
            && state.OnlineObservedAtUtc is { } online && latest.FinalizedAtUtc is { } finalized && online > finalized;

        // (b) A status received after confirmation/finalization reports a different indicator mode (incl. unknown).
        var basis = latest.ConfirmedAtUtc ?? latest.FinalizedAtUtc;
        var reportedDifferent = device.ReportedAtUtc is { } reportedAt && basis is { } since && reportedAt > since
            && !string.Equals(device.ReportedIndicatorMode, ModeCommand.WireMode(latest.Mode), StringComparison.Ordinal);
        return cameOnline || reportedDifferent;
    }

    private void DiscardAck(IndicatorAckReceived ack, string reason)
    {
        AcksDiscarded.Add(1, new KeyValuePair<string, object?>("reason", reason));
        LogAckDiscarded(logger, ack.CommandId, ack.DeviceId, ack.Result, reason);
    }

    private static AckResult Map(IndicatorAckResult result) => result switch
    {
        IndicatorAckResult.Accepted => AckResult.Accepted,
        IndicatorAckResult.Completed => AckResult.Completed,
        IndicatorAckResult.Rejected => AckResult.Rejected,
        IndicatorAckResult.Failed => AckResult.Failed,
        _ => AckResult.Expired,
    };

    private static void CountOutcome(ModeCommand command) =>
        Outcomes.Add(
            1,
            new KeyValuePair<string, object?>("state", command.State.ToString()),
            new KeyValuePair<string, object?>("reason", command.UnconfirmedReason?.ToString() ?? "none"));

    private static void Track(EnergyDbContext db, ModeCommand command)
    {
        if (db.Entry(command).State == EntityState.Detached)
        {
            db.ModeCommands.Update(command);
        }
    }

    private RoomState Room(string roomId)
    {
        if (!rooms.TryGetValue(roomId, out var state))
        {
            state = new RoomState();
            rooms[roomId] = state;
        }

        return state;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Mode decision: commandId={CommandId} room={RoomId} device={DeviceId} mode={Mode} trigger={Trigger}")]
    private static partial void LogDecision(ILogger logger, Guid commandId, string roomId, string deviceId, EnergyMode mode, ModeTrigger trigger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Mode command final: commandId={CommandId} room={RoomId} state={State} reason={UnconfirmedReason}")]
    private static partial void LogFinal(ILogger logger, Guid commandId, string roomId, CommandState state, UnconfirmedReason? unconfirmedReason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mode command attempt not published: commandId={CommandId} room={RoomId} attempt={Attempt} outcome={Outcome}")]
    private static partial void LogPublishFailed(ILogger logger, Guid commandId, string roomId, int attempt, IndicatorPublishOutcome outcome);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Indicator ack discarded: commandId={CommandId} device={DeviceId} result={Result} reason={Reason}")]
    private static partial void LogAckDiscarded(ILogger logger, Guid commandId, string deviceId, IndicatorAckResult result, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Indicator ack without effect: commandId={CommandId} device={DeviceId} result={Result} outcome={Outcome}")]
    private static partial void LogAckIgnored(ILogger logger, Guid commandId, string deviceId, IndicatorAckResult result, AckOutcome outcome);

    [LoggerMessage(Level = LogLevel.Information, Message = "Mode resync: room={RoomId} device={DeviceId}")]
    private static partial void LogResync(ILogger logger, string roomId, string deviceId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Energy engine iteration failed ({ErrorType}); state is reloaded on the next wake-up")]
    private static partial void LogIterationFailed(ILogger logger, string errorType);

    /// <summary>Engine memory per device-fed room (vacancy clock is never persisted, PO-DEC-ITER04-3).</summary>
    private sealed class RoomState
    {
        public ModeCommand? Latest { get; set; }

        public DateTimeOffset? LastEcoDecidedAtUtc { get; set; }

        public DateTimeOffset? LastResyncAtUtc { get; set; }

        public DateTimeOffset? VacantSinceUtc { get; set; }

        public string? ObservedConnection { get; set; }

        public DateTimeOffset? OnlineObservedAtUtc { get; set; }

        public ModeReason Reason { get; set; } = ModeReason.VacantWaiting;

        public DateTimeOffset? NextBookingStartUtc { get; set; }
    }
}
