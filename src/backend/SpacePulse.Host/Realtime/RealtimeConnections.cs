namespace SpacePulse.Host.Realtime;

/// <summary>
/// Number of open hub connections. With no connection there is nobody to push to: composition is skipped (clients
/// always load R4 after connecting, C1), which keeps the ingestion-triggered board reads at zero when the board is closed.
/// </summary>
public sealed class RealtimeConnections
{
    private int count;

    public bool Any => Volatile.Read(ref count) > 0;

    internal void Connected() => Interlocked.Increment(ref count);

    internal void Disconnected() => Interlocked.Decrement(ref count);
}
