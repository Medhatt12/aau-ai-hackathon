using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Energy.Contracts;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Host.Realtime;

/// <summary>
/// Sends composed room states / booking changes to hub groups (design §6.2). No rules, no identity on <c>board</c>.
/// Event handlers only <see cref="Enqueue"/> work: a single background reader (<see cref="RealtimePushService"/>) composes
/// and sends in FIFO order, so the ingestion / booking write paths never wait for board reads or SignalR sends.
/// Bounded (drop-oldest): delivery is at-most-once by contract (G4); clients resync via R4.
/// </summary>
public sealed class RoomStatusBroadcaster(IHubContext<RoomStatusHub, IRoomStatusClient> hub, RoomStatusComposer composer, RealtimeConnections connections, TimeProvider time)
{
    private readonly Channel<Func<CancellationToken, Task>> queue = Channel.CreateBounded<Func<CancellationToken, Task>>(
        new BoundedChannelOptions(1024) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });

    internal ChannelReader<Func<CancellationToken, Task>> Pending => queue.Reader;

    /// <summary>Queues a push; skipped while no client is connected (a connecting client loads R4 afterwards, C1).</summary>
    public void Enqueue(Func<CancellationToken, Task> work)
    {
        if (connections.Any)
        {
            queue.Writer.TryWrite(work);
        }
    }

    public async Task PushRoomAsync(string roomId, CancellationToken cancellationToken)
    {
        if (await composer.ComposeRoomAsync(roomId, cancellationToken) is { } status)
        {
            await SendAsync(status, cancellationToken);
        }
    }

    public async Task PushAllAsync(CancellationToken cancellationToken)
    {
        if (!connections.Any)
        {
            return;
        }

        var snapshot = await composer.ComposeAllAsync(cancellationToken);
        foreach (var status in snapshot.Rooms)
        {
            await SendAsync(status, cancellationToken);
        }
    }

    public Task PushMyBookingAsync(BookingChanged change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        cancellationToken.ThrowIfCancellationRequested();
        var message = new MyBookingChangedMessage(RealtimeContract.Version, change.Booking, change.Reason, time.GetUtcNow());
        return hub.Clients.Group(RealtimeContract.UserGroup(change.UserId)).MyBookingChanged(message);
    }

    private Task SendAsync(RoomStatusDto status, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return hub.Clients.Group(RealtimeContract.BoardGroup).RoomStatusChanged(RoomStatusChangedMessage.From(status, time.GetUtcNow()));
    }
}

/// <summary>Single reader of the push queue; one failing push is logged (type only) and never stops the loop.</summary>
internal sealed partial class RealtimePushService(RoomStatusBroadcaster broadcaster, ILogger<RealtimePushService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var work in broadcaster.Pending.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await work(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    LogPushFailed(logger, ex.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown: pending pushes are dropped (at-most-once, G4)
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Realtime push failed ({ErrorType})")]
    private static partial void LogPushFailed(ILogger logger, string errorType);
}

/// <summary><c>RoomOccupancyUpdated</c> ⇒ <c>board.RoomStatusChanged</c> (every applied message, offline, stale transition).</summary>
internal sealed class OccupancyRealtimeHandler(RoomStatusBroadcaster broadcaster) : IIntegrationEventHandler<RoomOccupancyUpdated>
{
    public Task HandleAsync(RoomOccupancyUpdated integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var roomId = integrationEvent.Occupancy.RoomId;
        broadcaster.Enqueue(ct => broadcaster.PushRoomAsync(roomId, ct));
        return Task.CompletedTask;
    }
}

/// <summary><c>RoomNoiseUpdated</c> ⇒ <c>board.RoomStatusChanged</c> (every applied noise value, once on noise → Unknown; v1.1).</summary>
internal sealed class NoiseRealtimeHandler(RoomStatusBroadcaster broadcaster) : IIntegrationEventHandler<RoomNoiseUpdated>
{
    public Task HandleAsync(RoomNoiseUpdated integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var roomId = integrationEvent.RoomId;
        broadcaster.Enqueue(ct => broadcaster.PushRoomAsync(roomId, ct));
        return Task.CompletedTask;
    }
}

/// <summary><c>RoomModeChanged</c> (Energy, v1.2) ⇒ <c>board.RoomStatusChanged</c> (decision, command state, reason change).</summary>
internal sealed class RoomModeRealtimeHandler(RoomStatusBroadcaster broadcaster) : IIntegrationEventHandler<RoomModeChanged>
{
    public Task HandleAsync(RoomModeChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var roomId = integrationEvent.RoomId;
        broadcaster.Enqueue(ct => broadcaster.PushRoomAsync(roomId, ct));
        return Task.CompletedTask;
    }
}

/// <summary>
/// <c>BookingChanged</c> ⇒ <c>board.RoomStatusChanged</c> for the room (G6) and <c>user:{booker}.MyBookingChanged</c>
/// (also when a FacilityManager acted; G3: only the booker).
/// </summary>
internal sealed class BookingRealtimeHandler(RoomStatusBroadcaster broadcaster) : IIntegrationEventHandler<BookingChanged>
{
    public Task HandleAsync(BookingChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        broadcaster.Enqueue(ct => broadcaster.PushRoomAsync(integrationEvent.RoomId, ct));
        broadcaster.Enqueue(ct => broadcaster.PushMyBookingAsync(integrationEvent, ct));
        return Task.CompletedTask;
    }
}
