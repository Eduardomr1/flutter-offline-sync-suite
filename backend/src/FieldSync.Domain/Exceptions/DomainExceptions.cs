using FieldSync.Domain.Enums;

namespace FieldSync.Domain.Exceptions;

public sealed class DomainValidationException : Exception
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public DomainValidationException(string message, IReadOnlyDictionary<string, string[]>? errors = null)
        : base(message)
    {
        Errors = errors ?? new Dictionary<string, string[]>
        {
            ["domain"] = [message]
        };
    }
}

public sealed class WorkOrderNotFoundException : Exception
{
    public Guid WorkOrderId { get; }

    public WorkOrderNotFoundException(Guid workOrderId)
        : base($"Field work order '{workOrderId}' was not found.")
    {
        WorkOrderId = workOrderId;
    }
}

public sealed class AttachmentNotFoundException : Exception
{
    public Guid AttachmentId { get; }

    public AttachmentNotFoundException(Guid attachmentId)
        : base($"Order attachment '{attachmentId}' was not found.")
    {
        AttachmentId = attachmentId;
    }
}

public sealed class ConcurrencyConflictException : Exception
{
    public Guid WorkOrderId { get; }
    public long ExpectedVersion { get; }
    public long CurrentVersion { get; }

    public ConcurrencyConflictException(Guid workOrderId, long expectedVersion, long currentVersion)
        : base($"Version conflict on work order '{workOrderId}'. Expected version {expectedVersion}, but server is at version {currentVersion}.")
    {
        WorkOrderId = workOrderId;
        ExpectedVersion = expectedVersion;
        CurrentVersion = currentVersion;
    }
}

public sealed class SyncConflictNotFoundException : Exception
{
    public Guid ConflictId { get; }

    public SyncConflictNotFoundException(Guid conflictId)
        : base($"Sync conflict record '{conflictId}' was not found.")
    {
        ConflictId = conflictId;
    }
}

public sealed class SyncConflictAlreadyResolvedException : Exception
{
    public Guid ConflictId { get; }
    public SyncConflictStatus CurrentStatus { get; }

    public SyncConflictAlreadyResolvedException(Guid conflictId, SyncConflictStatus currentStatus)
        : base($"Sync conflict record '{conflictId}' is already resolved with status '{currentStatus}'.")
    {
        ConflictId = conflictId;
        CurrentStatus = currentStatus;
    }
}
