using FieldSync.Domain.Enums;
using FieldSync.Domain.Exceptions;

namespace FieldSync.Domain.Entities;

public sealed class SyncConflictRecord
{
    private SyncConflictRecord()
    {
    }

    public Guid Id { get; private set; }
    public Guid WorkOrderId { get; private set; }
    public string DeviceId { get; private set; } = string.Empty;
    public string ClientPayloadJson { get; private set; } = string.Empty;
    public string ServerSnapshotJson { get; private set; } = string.Empty;
    public string ConflictReason { get; private set; } = string.Empty;
    public SyncConflictStatus Status { get; private set; }
    public string? ResolutionNotes { get; private set; }
    public DateTime DetectedAtUtc { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public string? ResolvedBy { get; private set; }

    public static SyncConflictRecord Create(
        Guid id,
        Guid workOrderId,
        string deviceId,
        string clientPayloadJson,
        string serverSnapshotJson,
        string conflictReason,
        DateTime detectedAtUtc)
    {
        if (workOrderId == Guid.Empty)
        {
            throw new DomainValidationException("WorkOrderId must be a valid non-empty GUID.");
        }

        if (string.IsNullOrWhiteSpace(deviceId))
        {
            throw new DomainValidationException("DeviceId is required.");
        }

        if (string.IsNullOrWhiteSpace(clientPayloadJson))
        {
            throw new DomainValidationException("ClientPayloadJson is required.");
        }

        if (string.IsNullOrWhiteSpace(serverSnapshotJson))
        {
            throw new DomainValidationException("ServerSnapshotJson is required.");
        }

        if (string.IsNullOrWhiteSpace(conflictReason))
        {
            throw new DomainValidationException("ConflictReason is required.");
        }

        return new SyncConflictRecord
        {
            Id = id == Guid.Empty ? Guid.NewGuid() : id,
            WorkOrderId = workOrderId,
            DeviceId = deviceId.Trim(),
            ClientPayloadJson = clientPayloadJson.Trim(),
            ServerSnapshotJson = serverSnapshotJson.Trim(),
            ConflictReason = conflictReason.Trim(),
            Status = SyncConflictStatus.Pending,
            ResolutionNotes = null,
            DetectedAtUtc = EnsureUtc(detectedAtUtc),
            ResolvedAtUtc = null,
            ResolvedBy = null
        };
    }

    public void Resolve(
        ConflictResolutionStrategy strategy,
        string resolvedBy,
        string? notes) =>
        Resolve(strategy, resolvedBy, notes, DateTime.UtcNow);

    public void Resolve(
        ConflictResolutionStrategy strategy,
        string resolvedBy,
        string? notes,
        DateTime resolvedAtUtc)
    {
        if (Status != SyncConflictStatus.Pending)
        {
            throw new SyncConflictAlreadyResolvedException(Id, Status);
        }

        if (string.IsNullOrWhiteSpace(resolvedBy))
        {
            throw new DomainValidationException("ResolvedBy is required to resolve a sync conflict.");
        }

        Status = strategy switch
        {
            ConflictResolutionStrategy.ServerWins => SyncConflictStatus.ResolvedKeepServer,
            ConflictResolutionStrategy.ClientWins => SyncConflictStatus.ResolvedKeepClient,
            ConflictResolutionStrategy.MergeNotes => SyncConflictStatus.ResolvedMerged,
            _ => throw new DomainValidationException($"Unsupported conflict resolution strategy '{strategy}'.")
        };

        ResolvedBy = resolvedBy.Trim();
        ResolutionNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        ResolvedAtUtc = EnsureUtc(resolvedAtUtc);
    }

    private static DateTime EnsureUtc(DateTime timestamp) =>
        timestamp.Kind == DateTimeKind.Utc
            ? timestamp
            : DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);
}
