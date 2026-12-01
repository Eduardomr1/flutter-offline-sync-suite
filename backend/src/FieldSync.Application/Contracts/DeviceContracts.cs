using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;

namespace FieldSync.Application.Contracts;

public sealed record DeviceHeartbeatRequest(
    string DeviceId,
    DevicePlatform Platform,
    string AppVersion,
    int PendingOutboxCount,
    long TotalSyncedMutations,
    int? BatteryPercent = null);

public sealed record DeviceSyncProfileDto(
    string DeviceId,
    DevicePlatform Platform,
    string AppVersion,
    int PendingOutboxCount,
    long TotalSyncedMutations,
    int? BatteryPercent,
    DateTime LastHeartbeatAtUtc);

public static class DeviceSyncProfileMappings
{
    public static DeviceSyncProfileDto ToDto(this DeviceSyncProfile entity) =>
        new(
            DeviceId: entity.DeviceId,
            Platform: entity.Platform,
            AppVersion: entity.AppVersion,
            PendingOutboxCount: entity.PendingOutboxCount,
            TotalSyncedMutations: entity.TotalSyncedMutations,
            BatteryPercent: entity.BatteryPercent,
            LastHeartbeatAtUtc: entity.LastHeartbeatAtUtc);
}
