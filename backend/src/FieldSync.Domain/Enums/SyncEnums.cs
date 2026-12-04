namespace FieldSync.Domain.Enums;

public enum WorkOrderStatus
{
    Assigned = 0,
    InProgress = 1,
    Completed = 2,
    Cancelled = 3
}

public enum WorkOrderPriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

public enum SyncOperationType
{
    Create = 0,
    Update = 1,
    Delete = 2
}

public enum SyncMutationOutcome
{
    Applied = 0,
    DuplicateIgnored = 1,
    ConflictResolved = 2
}

public enum ConflictResolutionStrategy
{
    ServerWins = 0,
    ClientWins = 1,
    MergeNotes = 2
}

public enum DevicePlatform
{
    Android = 0,
    iOS = 1,
    Web = 2
}

public enum SyncConflictStatus
{
    Pending = 0,
    ResolvedKeepServer = 1,
    ResolvedKeepClient = 2,
    ResolvedMerged = 3
}
