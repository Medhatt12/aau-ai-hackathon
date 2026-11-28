using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SpacePulse.BuildingBlocks.Security;

namespace SpacePulse.Host.Realtime;

/// <summary>
/// <c>signalr:room-status@v1</c> hub (design §6.1). Server → client only: there are deliberately <b>no</b> public hub
/// methods (G5, SEC-REQ-10/12). Groups are joined server-side on connect: <c>board</c> and the caller's own
/// <c>user:{userId}</c> (from the session claim, never from client input).
/// </summary>
[Authorize(Policy = Policies.Employee)]
public sealed class RoomStatusHub(RealtimeConnections connections) : Hub<IRoomStatusClient>
{
    public override async Task OnConnectedAsync()
    {
        if (Context.User?.GetUserId() is not { } userId)
        {
            Context.Abort(); // defensive: the policy already requires an authenticated user with a role
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeContract.BoardGroup, Context.ConnectionAborted);
        await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeContract.UserGroup(userId), Context.ConnectionAborted);
        Context.Items[CountedKey] = true;
        connections.Connected();
        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.Remove(CountedKey))
        {
            connections.Disconnected();
        }

        return base.OnDisconnectedAsync(exception);
    }

    private static readonly object CountedKey = new();
}

/// <summary>Strongly typed server → client surface (SR-RT-04); method names fixed by <c>signalr:room-status@v1</c> §2.</summary>
public interface IRoomStatusClient
{
    Task RoomStatusChanged(RoomStatusChangedMessage message);

    Task MyBookingChanged(MyBookingChangedMessage message);
}
