using FieldSync.Domain.Enums;
using FieldSync.Domain.Exceptions;

namespace FieldSync.Domain.Entities;

public sealed class DeviceSyncProfile
{
    private DeviceSyncProfile()
    {
    }

    public string DeviceId { get; private set; } = string.Empty;
    public DevicePlatform Platform { get; private set; }
    public string AppVersion { get; private set; } = string.Empty;
    public int PendingOutboxCount { get; private set; }
    public long TotalSyncedMutations { get; private set; }
    public int? BatteryPercent { get; private set; }
    public DateTime LastHeartbeatAtUtc { get; private set; }

    public static DeviceSyncProfile Create(
        string deviceId,
        DevicePlatform platform,
        string appVersion,
        int pendingOutboxCount,
        long totalSyncedMutations,
        int? batteryPercent,
        DateTime lastHeartbeatAtUtc)
    {
        ValidateInputs(deviceId, appVersion, pendingOutboxCount, totalSyncedMutations, batteryPercent);

        return new DeviceSyncProfile
        {
            DeviceId = deviceId.Trim(),
            Platform = platform,
            AppVersion = appVersion.Trim(),
            PendingOutboxCount = pendingOutboxCount,
            TotalSyncedMutations = totalSyncedMutations,
            BatteryPercent = batteryPercent,
            LastHeartbeatAtUtc = EnsureUtc(lastHeartbeatAtUtc)
        };
    }

    public void RecordHeartbeat(
        DevicePlatform platform,
        string appVersion,
        int pendingOutboxCount,
        long totalSyncedMutations,
        int? batteryPercent,
        DateTime heartbeatAtUtc)
    {
        ValidateInputs(DeviceId, appVersion, pendingOutboxCount, totalSyncedMutations, batteryPercent);

        Platform = platform;
        AppVersion = appVersion.Trim();
        PendingOutboxCount = pendingOutboxCount;
        TotalSyncedMutations = totalSyncedMutations;
        BatteryPercent = batteryPercent;
        LastHeartbeatAtUtc = EnsureUtc(heartbeatAtUtc);
    }

    private static void ValidateInputs(
        string deviceId,
        string appVersion,
        int pendingOutboxCount,
        long totalSyncedMutations,
        int? batteryPercent)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            throw new DomainValidationException("DeviceId is required.");
        }

        if (string.IsNullOrWhiteSpace(appVersion))
        {
            throw new DomainValidationException("AppVersion is required.");
        }

        if (pendingOutboxCount < 0)
        {
            throw new DomainValidationException("PendingOutboxCount cannot be negative.");
        }

        if (totalSyncedMutations < 0)
        {
            throw new DomainValidationException("TotalSyncedMutations cannot be negative.");
        }

        if (batteryPercent is < 0 or > 100)
        {
            throw new DomainValidationException("BatteryPercent must be between 0 and 100.");
        }
    }

    private static DateTime EnsureUtc(DateTime timestamp) =>
        timestamp.Kind == DateTimeKind.Utc
            ? timestamp
            : DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);
}
