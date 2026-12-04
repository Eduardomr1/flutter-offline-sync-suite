using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;

namespace FieldSync.Application.Contracts;

public sealed record SyncConflictDto(
    Guid Id,
    Guid WorkOrderId,
    string DeviceId,
    string ClientPayloadJson,
    string ServerSnapshotJson,
    string ConflictReason,
    SyncConflictStatus Status,
    string? ResolutionNotes,
    DateTime DetectedAtUtc,
    DateTime? ResolvedAtUtc,
    string? ResolvedBy);

public sealed record CreateConflictRequest(
    Guid WorkOrderId,
    string DeviceId,
    string ClientPayloadJson,
    string ServerSnapshotJson,
    string ConflictReason,
    DateTime? DetectedAtUtc = null);

public sealed record ResolveConflictRequest(
    ConflictResolutionStrategy Strategy,
    string ResolvedBy,
    string? ResolutionNotes = null);

public sealed record ConflictSummaryDto(
    int TotalCount,
    int PendingCount,
    int ResolvedKeepServerCount,
    int ResolvedKeepClientCount,
    int ResolvedMergedCount,
    DateTime? OldestPendingDetectedAtUtc,
    double? OldestPendingAgeMinutes);

public static class ConflictContractExtensions
{
    public static SyncConflictDto ToDto(this SyncConflictRecord entity) =>
        new(
            entity.Id,
            entity.WorkOrderId,
            entity.DeviceId,
            entity.ClientPayloadJson,
            entity.ServerSnapshotJson,
            entity.ConflictReason,
            entity.Status,
            entity.ResolutionNotes,
            entity.DetectedAtUtc,
            entity.ResolvedAtUtc,
            entity.ResolvedBy);
}
