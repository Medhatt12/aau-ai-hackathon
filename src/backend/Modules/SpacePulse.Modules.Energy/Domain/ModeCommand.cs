namespace SpacePulse.Modules.Energy.Domain;

/// <summary>Contract constants of mqtt:command@v1 §4 (not configurable).</summary>
internal static class CommandLifecycle
{
    /// <summary>Ack timeout per attempt (measured from publish).</summary>
    public static readonly TimeSpan AckTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Attempt 1 + 2 retries.</summary>
    public const int MaxAttempts = 3;

    /// <summary><c>expiresAt = issuedAt + 20 s</c>.</summary>
    public static readonly TimeSpan Expiry = TimeSpan.FromSeconds(20);

    /// <summary>No resync for a room within 30 s of the previous resync (ARCH-DEC-ITER04-9).</summary>
    public static readonly TimeSpan ResyncGuard = TimeSpan.FromSeconds(30);
}

/// <summary>What an ack did to a command (logging/metrics; §5.3).</summary>
internal enum AckOutcome
{
    /// <summary><c>accepted</c>: stays Pending, timeout continues.</summary>
    NoChange,
    Confirmed,
    ConfirmedLate,
    Unconfirmed,

    /// <summary><c>completed</c> with an <c>indicatorMode</c> ≠ command mode (<c>ack_mode_mismatch</c>).</summary>
    ModeMismatch,

    /// <summary>Different terminal result after a terminal state (<c>ack_conflict</c>).</summary>
    Conflict,

    /// <summary>Same terminal result again (idempotent).</summary>
    Duplicate,
}

/// <summary>
/// One row of <c>energy_mode_commands</c> = one desired-mode decision and its command lifecycle (feat-007-008 design §3/§5;
/// the command log is the mode history, US-020-AC8). Transitions are only made through the methods below.
/// </summary>
internal sealed class ModeCommand
{
    public Guid CommandId { get; set; }

    public string RoomId { get; set; } = string.Empty;

    public string DeviceId { get; set; } = string.Empty;

    public EnergyMode Mode { get; set; }

    public ModeTrigger Trigger { get; set; }

    public DateTimeOffset DecidedAtUtc { get; set; }

    public CommandState State { get; set; }

    public UnconfirmedReason? UnconfirmedReason { get; set; }

    /// <summary>Publishes made (0–3).</summary>
    public int Attempts { get; set; }

    public DateTimeOffset? IssuedAtUtc { get; set; }

    public DateTimeOffset? ExpiresAtUtc { get; set; }

    public DateTimeOffset? LastAttemptAtUtc { get; set; }

    /// <summary>Backend receipt time of the <c>completed</c> ack.</summary>
    public DateTimeOffset? ConfirmedAtUtc { get; set; }

    /// <summary>Time of leaving <see cref="CommandState.Pending"/>.</summary>
    public DateTimeOffset? FinalizedAtUtc { get; set; }

    public static ModeCommand Decide(Guid commandId, string roomId, string deviceId, EnergyMode mode, ModeTrigger trigger, DateTimeOffset decidedAtUtc) =>
        new()
        {
            CommandId = commandId,
            RoomId = roomId,
            DeviceId = deviceId,
            Mode = mode,
            Trigger = trigger,
            DecidedAtUtc = decidedAtUtc,
            State = CommandState.Pending,
            Attempts = 0,
        };

    public bool IsPending => State == CommandState.Pending;

    /// <summary>§5.1 step 1: a newer decision for the room supersedes a pending command (its retries stop).</summary>
    public void Supersede(DateTimeOffset now)
    {
        if (State == CommandState.Pending)
        {
            State = CommandState.Superseded;
            FinalizedAtUtc = now;
        }
    }

    /// <summary>§5.1 step 3: device <c>Offline</c> before an attempt ⇒ no publish, final <c>Unconfirmed (DeviceOffline)</c>.</summary>
    public void FailDeviceOffline(DateTimeOffset now) => Finalize(CommandState.Unconfirmed, Domain.UnconfirmedReason.DeviceOffline, now);

    /// <summary>
    /// §5.1 step 3 / §5.2: one more attempt. <c>IssuedAt</c>/<c>ExpiresAt</c> are set on attempt 1 and identical for retries.
    /// </summary>
    public void RecordAttempt(DateTimeOffset now)
    {
        if (State != CommandState.Pending || Attempts >= CommandLifecycle.MaxAttempts)
        {
            throw new InvalidOperationException("Only a pending command with attempts left can be attempted.");
        }

        if (Attempts == 0)
        {
            IssuedAtUtc = now;
            ExpiresAtUtc = now + CommandLifecycle.Expiry;
        }

        Attempts++;
        LastAttemptAtUtc = now;
    }

    /// <summary>§5.2: pending and the ack timeout of the last attempt has elapsed (or no attempt was made yet).</summary>
    public bool IsAttemptDue(DateTimeOffset now) =>
        State == CommandState.Pending && (LastAttemptAtUtc is not { } last || now >= last + CommandLifecycle.AckTimeout);

    /// <summary>§5.2: all attempts made and no <c>completed</c> ⇒ <c>Unconfirmed (NoAcknowledgement)</c>.</summary>
    public bool AttemptsExhausted => Attempts >= CommandLifecycle.MaxAttempts;

    public void TimeOut(DateTimeOffset now) => Finalize(CommandState.Unconfirmed, Domain.UnconfirmedReason.NoAcknowledgement, now);

    /// <summary>§3 restart rule: a pending command past <c>expiresAt</c> can no longer be executed.</summary>
    public bool IsExpired(DateTimeOffset now) => State == CommandState.Pending && ExpiresAtUtc is { } expires && now > expires;

    /// <summary>
    /// §5.3 ack table for the room's <b>latest</b> command (the caller has already discarded unknown/foreign/superseded acks).
    /// <paramref name="indicatorMode"/> is the wire value of the ack.
    /// </summary>
    public AckOutcome ApplyAck(AckResult result, string? indicatorMode, DateTimeOffset receivedAtUtc, DateTimeOffset now)
    {
        switch (result)
        {
            case AckResult.Accepted:
                return AckOutcome.NoChange;

            case AckResult.Completed:
                if (!string.Equals(indicatorMode, WireMode(Mode), StringComparison.Ordinal))
                {
                    return AckOutcome.ModeMismatch;
                }

                if (State == CommandState.Pending)
                {
                    State = CommandState.Confirmed;
                    ConfirmedAtUtc = receivedAtUtc;
                    FinalizedAtUtc = now;
                    return AckOutcome.Confirmed;
                }

                if (State == CommandState.Unconfirmed && UnconfirmedReason is Domain.UnconfirmedReason.NoAcknowledgement or Domain.UnconfirmedReason.DeviceOffline)
                {
                    State = CommandState.ConfirmedLate; // reason kept (design §3)
                    ConfirmedAtUtc = receivedAtUtc;
                    return AckOutcome.ConfirmedLate;
                }

                return State is CommandState.Confirmed or CommandState.ConfirmedLate ? AckOutcome.Duplicate : AckOutcome.Conflict;

            default:
                var reason = result switch
                {
                    AckResult.Rejected => Domain.UnconfirmedReason.Rejected,
                    AckResult.Failed => Domain.UnconfirmedReason.Failed,
                    _ => Domain.UnconfirmedReason.Expired,
                };
                if (State == CommandState.Pending)
                {
                    Finalize(CommandState.Unconfirmed, reason, now);
                    return AckOutcome.Unconfirmed;
                }

                return State == CommandState.Unconfirmed && UnconfirmedReason == reason ? AckOutcome.Duplicate : AckOutcome.Conflict;
        }
    }

    /// <summary>Wire value of a mode (<c>eco</c> | <c>comfort</c>).</summary>
    public static string WireMode(EnergyMode mode) => mode == EnergyMode.Eco ? "eco" : "comfort";

    private void Finalize(CommandState state, UnconfirmedReason? reason, DateTimeOffset now)
    {
        State = state;
        UnconfirmedReason = reason;
        FinalizedAtUtc = now;
    }
}
