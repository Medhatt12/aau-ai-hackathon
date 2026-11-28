using System.Collections.Concurrent;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.DeviceIntegration.Tests;

/// <summary>Fake Occupancy side of <see cref="IOccupancyIngestion"/>: records every call (thread-safe).</summary>
internal sealed class RecordingOccupancyIngestion : IOccupancyIngestion
{
    private readonly ConcurrentQueue<OccupancyObservation> observations = new();
    private readonly ConcurrentQueue<DeviceOfflineNotice> offline = new();
    private readonly ConcurrentQueue<QualityIncident> incidents = new();
    private readonly ConcurrentQueue<DateTimeOffset?> listening = new();

    public IReadOnlyList<OccupancyObservation> Observations => observations.ToArray();

    public IReadOnlyList<DeviceOfflineNotice> Offline => offline.ToArray();

    public IReadOnlyList<QualityIncident> Incidents => incidents.ToArray();

    /// <summary>Every <see cref="ReportListening"/> value in call order.</summary>
    public IReadOnlyList<DateTimeOffset?> ListeningReports => listening.ToArray();

    public IReadOnlyCollection<RoomSensor>? Sensors { get; private set; }

    public int TotalCalls => observations.Count + offline.Count + incidents.Count;

    public void ConfigureSensors(IReadOnlyCollection<RoomSensor> sensors) => Sensors = sensors;

    public void ReportListening(DateTimeOffset? listeningSinceUtc) => listening.Enqueue(listeningSinceUtc);

    public Task RecordObservationAsync(OccupancyObservation observation, CancellationToken ct)
    {
        observations.Enqueue(observation);
        return Task.CompletedTask;
    }

    public Task RecordDeviceOfflineAsync(DeviceOfflineNotice notice, CancellationToken ct)
    {
        offline.Enqueue(notice);
        return Task.CompletedTask;
    }

    public Task RecordQualityIncidentAsync(QualityIncident incident, CancellationToken ct)
    {
        incidents.Enqueue(incident);
        return Task.CompletedTask;
    }
}
