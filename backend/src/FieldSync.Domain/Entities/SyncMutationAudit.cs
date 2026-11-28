using FieldSync.Domain.Enums;
using FieldSync.Domain.Exceptions;

namespace FieldSync.Domain.Entities;

public sealed class SyncMutationAudit
{
    private SyncMutationAudit()
    {
    }

    public Guid Id { get; private set; }
    public string DeviceId { get; private set; } = string.Empty;
    public string ClientMutationId { get; private set; } = string.Empty;
    public Guid EntityId { get; private set; }
    public SyncOperationType Operation { get; private set; }
    public SyncMutationOutcome Outcome { get; private set; }
    public ConflictResolutionStrategy? ConflictStrategy { get; private set; }
    public long ServerVersion { get; private set; }
    public string? ConflictDetails { get; private set; }
    public DateTime ProcessedAtUtc { get; private set; }

    public static SyncMutationAudit Create(
        string deviceId,
        string clientMutationId,
        Guid entityId,
        SyncOperationType operation,
        SyncMutationOutcome outcome,
        long serverVersion,
        DateTime processedAtUtc,
        ConflictResolutionStrategy? conflictStrategy = null,
        string? conflictDetails = null)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            throw new DomainValidationException("DeviceId is required for sync audit logging.");
        }

        if (string.IsNullOrWhiteSpace(clientMutationId))
        {
            throw new DomainValidationException("ClientMutationId is required for idempotency tracking.");
        }

        if (entityId == Guid.Empty)
        {
            throw new DomainValidationException("EntityId must be a valid non-empty GUID.");
        }

        return new SyncMutationAudit
        {
            Id = Guid.NewGuid(),
            DeviceId = deviceId.Trim(),
            ClientMutationId = clientMutationId.Trim(),
            EntityId = entityId,
            Operation = operation,
            Outcome = outcome,
            ConflictStrategy = conflictStrategy,
            ServerVersion = serverVersion,
            ConflictDetails = string.IsNullOrWhiteSpace(conflictDetails) ? null : conflictDetails.Trim(),
            ProcessedAtUtc = processedAtUtc.Kind == DateTimeKind.Utc
                ? processedAtUtc
                : DateTime.SpecifyKind(processedAtUtc, DateTimeKind.Utc)
        };
    }
}
