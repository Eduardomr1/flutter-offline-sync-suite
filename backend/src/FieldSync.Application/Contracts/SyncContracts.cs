using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;

namespace FieldSync.Application.Contracts;

public sealed record FieldWorkOrderDto(
    Guid Id,
    string OrderCode,
    string CustomerName,
    string SiteAddress,
    string TechnicianName,
    WorkOrderStatus Status,
    WorkOrderPriority Priority,
    string Notes,
    string ChecklistJson,
    decimal? Latitude,
    decimal? Longitude,
    long Version,
    string? ClientMutationId,
    DateTime UpdatedAtUtc,
    DateTime? DeletedAtUtc,
    bool IsDeleted);

public sealed record SyncPushRequest(
    string DeviceId,
    IReadOnlyList<SyncMutationItemDto> Mutations,
    ConflictResolutionStrategy DefaultConflictStrategy = ConflictResolutionStrategy.ServerWins);

public sealed record SyncMutationItemDto(
    string ClientMutationId,
    Guid EntityId,
    SyncOperationType Operation,
    long BaseVersion,
    string? OrderCode,
    string? CustomerName,
    string? SiteAddress,
    string? TechnicianName,
    WorkOrderStatus Status = WorkOrderStatus.Assigned,
    WorkOrderPriority Priority = WorkOrderPriority.Medium,
    string? Notes = null,
    string? ChecklistJson = null,
    decimal? Latitude = null,
    decimal? Longitude = null,
    ConflictResolutionStrategy? ConflictStrategy = null,
    DateTime? ClientTimestampUtc = null);

public sealed record SyncConflictDetailDto(
    ConflictResolutionStrategy Strategy,
    long ClientBaseVersion,
    long PreviousServerVersion,
    long ResolvedServerVersion,
    string Summary);

public sealed record SyncMutationResultDto(
    string ClientMutationId,
    Guid EntityId,
    SyncOperationType Operation,
    SyncMutationOutcome Outcome,
    long ServerVersion,
    FieldWorkOrderDto? ServerState,
    SyncConflictDetailDto? Conflict);

public sealed record SyncPushResponse(
    string DeviceId,
    DateTime ServerTimestampUtc,
    int AppliedCount,
    int DuplicateIgnoredCount,
    int ConflictResolvedCount,
    IReadOnlyList<SyncMutationResultDto> Results);

public sealed record SyncPullResponse(
    DateTime ServerTimestampUtc,
    DateTime? SinceUtc,
    bool HasMore,
    IReadOnlyList<FieldWorkOrderDto> Changes);

public sealed record SyncAuditEntryDto(
    Guid Id,
    string DeviceId,
    string ClientMutationId,
    Guid EntityId,
    SyncOperationType Operation,
    SyncMutationOutcome Outcome,
    ConflictResolutionStrategy? ConflictStrategy,
    long ServerVersion,
    string? ConflictDetails,
    DateTime ProcessedAtUtc);

public sealed record DeviceSyncSummaryDto(
    string DeviceId,
    int TotalMutations,
    int AppliedCount,
    int DuplicateIgnoredCount,
    int ConflictResolvedCount,
    int ActiveWorkOrderCount,
    int TombstoneCount,
    DateTime? LastSyncedAtUtc);

public static class FieldWorkOrderMappings
{
    public static FieldWorkOrderDto ToDto(this FieldWorkOrder entity) =>
        new(
            Id: entity.Id,
            OrderCode: entity.OrderCode,
            CustomerName: entity.CustomerName,
            SiteAddress: entity.SiteAddress,
            TechnicianName: entity.TechnicianName,
            Status: entity.Status,
            Priority: entity.Priority,
            Notes: entity.Notes,
            ChecklistJson: entity.ChecklistJson,
            Latitude: entity.Latitude,
            Longitude: entity.Longitude,
            Version: entity.Version,
            ClientMutationId: entity.ClientMutationId,
            UpdatedAtUtc: entity.UpdatedAtUtc,
            DeletedAtUtc: entity.DeletedAtUtc,
            IsDeleted: entity.IsDeleted);
}
