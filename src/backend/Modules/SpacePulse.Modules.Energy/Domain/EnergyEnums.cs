namespace SpacePulse.Modules.Energy.Domain;

/// <summary>Desired room mode (BR-024 v2).</summary>
internal enum EnergyMode
{
    Eco,
    Comfort,
}

/// <summary>Why a mode row was created (US-020-AC8 trigger list).</summary>
internal enum ModeTrigger
{
    Vacant,
    Occupied,
    Booking,
    Unknown,
    Resync,
}

/// <summary>Command lifecycle state (feat-007-008 design §5). <see cref="Superseded"/> is never shown on the board.</summary>
internal enum CommandState
{
    Pending,
    Confirmed,
    ConfirmedLate,
    Unconfirmed,
    Superseded,
}

/// <summary>Set iff <see cref="CommandState.Unconfirmed"/> (kept on <see cref="CommandState.ConfirmedLate"/>).</summary>
internal enum UnconfirmedReason
{
    NoAcknowledgement,
    DeviceOffline,
    Rejected,
    Failed,
    Expired,
}

/// <summary>Current rule reason (<c>energy.reason</c>, US-020-AC10).</summary>
internal enum ModeReason
{
    VacantNoBookingSoon,
    VacantWaiting,
    Occupied,
    BookedNow,
    BookingSoon,
    SensorUnknown,
}

/// <summary>Room presence as seen by the rule (mirrors Occupancy's state; Unknown is never Vacant, BR-016).</summary>
internal enum RoomPresence
{
    Occupied,
    Vacant,
    Unknown,
}

/// <summary>Ack result as seen by the lifecycle (mqtt:ack@v1 §2).</summary>
internal enum AckResult
{
    Accepted,
    Completed,
    Rejected,
    Failed,
    Expired,
}
