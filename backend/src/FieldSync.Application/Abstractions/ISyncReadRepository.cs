using FieldSync.Application.Contracts;

namespace FieldSync.Application.Abstractions;

public interface ISyncReadRepository
{
    Task<IReadOnlyList<FieldWorkOrderDto>> GetDeltaWorkOrdersAsync(
        DateTime? sinceUtc,
        int limit,
        CancellationToken ct = default);

    Task<IReadOnlyList<SyncAuditEntryDto>> GetDeviceAuditLogAsync(
        string? deviceId,
        int limit,
        CancellationToken ct = default);

    Task<DeviceSyncSummaryDto> GetDeviceSyncSummaryAsync(
        string deviceId,
        CancellationToken ct = default);
}
