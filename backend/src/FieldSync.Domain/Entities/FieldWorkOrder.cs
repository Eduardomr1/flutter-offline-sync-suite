using FieldSync.Domain.Enums;
using FieldSync.Domain.Exceptions;

namespace FieldSync.Domain.Entities;

public sealed class FieldWorkOrder
{
    private FieldWorkOrder()
    {
    }

    public Guid Id { get; private set; }
    public string OrderCode { get; private set; } = string.Empty;
    public string CustomerName { get; private set; } = string.Empty;
    public string SiteAddress { get; private set; } = string.Empty;
    public string TechnicianName { get; private set; } = string.Empty;
    public WorkOrderStatus Status { get; private set; }
    public WorkOrderPriority Priority { get; private set; }
    public string Notes { get; private set; } = string.Empty;
    public string ChecklistJson { get; private set; } = "[]";
    public decimal? Latitude { get; private set; }
    public decimal? Longitude { get; private set; }
    public long Version { get; private set; }
    public string? ClientMutationId { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? DeletedAtUtc { get; private set; }

    public bool IsDeleted => DeletedAtUtc.HasValue;

    public static FieldWorkOrder Create(
        Guid id,
        string orderCode,
        string customerName,
        string siteAddress,
        string technicianName,
        WorkOrderStatus status,
        WorkOrderPriority priority,
        string? notes,
        string? checklistJson,
        decimal? latitude,
        decimal? longitude,
        string? clientMutationId,
        DateTime utcNow)
    {
        ValidateInputs(orderCode, customerName, siteAddress, technicianName, latitude, longitude);

        return new FieldWorkOrder
        {
            Id = id == Guid.Empty ? Guid.NewGuid() : id,
            OrderCode = orderCode.Trim().ToUpperInvariant(),
            CustomerName = customerName.Trim(),
            SiteAddress = siteAddress.Trim(),
            TechnicianName = technicianName.Trim(),
            Status = status,
            Priority = priority,
            Notes = (notes ?? string.Empty).Trim(),
            ChecklistJson = NormalizeChecklistJson(checklistJson),
            Latitude = latitude,
            Longitude = longitude,
            Version = 1,
            ClientMutationId = NormalizeMutationId(clientMutationId),
            UpdatedAtUtc = EnsureUtc(utcNow),
            DeletedAtUtc = null
        };
    }

    public void Update(
        string customerName,
        string siteAddress,
        string technicianName,
        WorkOrderStatus status,
        WorkOrderPriority priority,
        string? notes,
        string? checklistJson,
        decimal? latitude,
        decimal? longitude,
        string? clientMutationId,
        DateTime utcNow)
    {
        ValidateInputs(OrderCode, customerName, siteAddress, technicianName, latitude, longitude);

        CustomerName = customerName.Trim();
        SiteAddress = siteAddress.Trim();
        TechnicianName = technicianName.Trim();
        Status = status;
        Priority = priority;
        Notes = (notes ?? string.Empty).Trim();
        ChecklistJson = NormalizeChecklistJson(checklistJson);
        Latitude = latitude;
        Longitude = longitude;
        Version++;
        ClientMutationId = NormalizeMutationId(clientMutationId);
        UpdatedAtUtc = EnsureUtc(utcNow);
        DeletedAtUtc = null;
    }

    public void SoftDelete(string? clientMutationId, DateTime utcNow)
    {
        var normalizedNow = EnsureUtc(utcNow);
        DeletedAtUtc = normalizedNow;
        UpdatedAtUtc = normalizedNow;
        ClientMutationId = NormalizeMutationId(clientMutationId);
        Version++;
    }

    public ConflictResolutionReport ApplyConflictResolution(
        ConflictResolutionStrategy strategy,
        SyncOperationType incomingOperation,
        string customerName,
        string siteAddress,
        string technicianName,
        WorkOrderStatus status,
        WorkOrderPriority priority,
        string? notes,
        string? checklistJson,
        decimal? latitude,
        decimal? longitude,
        long clientBaseVersion,
        string? clientMutationId,
        DateTime utcNow)
    {
        var previousServerVersion = Version;
        var normalizedNow = EnsureUtc(utcNow);
        var incomingNotes = (notes ?? string.Empty).Trim();

        switch (strategy)
        {
            case ConflictResolutionStrategy.ServerWins:
                return new ConflictResolutionReport(
                    Strategy: ConflictResolutionStrategy.ServerWins,
                    ClientBaseVersion: clientBaseVersion,
                    PreviousServerVersion: previousServerVersion,
                    ResolvedServerVersion: Version,
                    Summary: $"Server state (v{Version}) preserved over stale client mutation (base v{clientBaseVersion}).");

            case ConflictResolutionStrategy.ClientWins:
                if (incomingOperation == SyncOperationType.Delete)
                {
                    SoftDelete(clientMutationId, normalizedNow);
                    return new ConflictResolutionReport(
                        Strategy: ConflictResolutionStrategy.ClientWins,
                        ClientBaseVersion: clientBaseVersion,
                        PreviousServerVersion: previousServerVersion,
                        ResolvedServerVersion: Version,
                        Summary: $"Client delete overwrote server v{previousServerVersion}; soft-deleted at v{Version}.");
                }

                Update(
                    customerName,
                    siteAddress,
                    technicianName,
                    status,
                    priority,
                    incomingNotes,
                    checklistJson,
                    latitude,
                    longitude,
                    clientMutationId,
                    normalizedNow);

                return new ConflictResolutionReport(
                    Strategy: ConflictResolutionStrategy.ClientWins,
                    ClientBaseVersion: clientBaseVersion,
                    PreviousServerVersion: previousServerVersion,
                    ResolvedServerVersion: Version,
                    Summary: $"Client payload overwrote server v{previousServerVersion}; advanced to v{Version}.");

            case ConflictResolutionStrategy.MergeNotes:
                var mergedNotes = MergeNotesDeterministically(Notes, incomingNotes, normalizedNow);
                var mergedChecklist = string.IsNullOrWhiteSpace(ChecklistJson) || ChecklistJson == "[]"
                    ? NormalizeChecklistJson(checklistJson)
                    : ChecklistJson;

                Notes = mergedNotes;
                ChecklistJson = mergedChecklist;
                Latitude ??= latitude;
                Longitude ??= longitude;
                Version++;
                ClientMutationId = NormalizeMutationId(clientMutationId);
                UpdatedAtUtc = normalizedNow;

                return new ConflictResolutionReport(
                    Strategy: ConflictResolutionStrategy.MergeNotes,
                    ClientBaseVersion: clientBaseVersion,
                    PreviousServerVersion: previousServerVersion,
                    ResolvedServerVersion: Version,
                    Summary: $"Merged offline notes into authoritative server state (v{previousServerVersion} -> v{Version}).");

            default:
                throw new DomainValidationException($"Unsupported conflict resolution strategy '{strategy}'.");
        }
    }

    private static string MergeNotesDeterministically(string serverNotes, string clientNotes, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(clientNotes))
        {
            return serverNotes;
        }

        if (string.IsNullOrWhiteSpace(serverNotes))
        {
            return clientNotes;
        }

        if (serverNotes.Contains(clientNotes, StringComparison.Ordinal))
        {
            return serverNotes;
        }

        return $"{serverNotes}\n--- [Merged Offline Note @ {utcNow:yyyy-MM-ddTHH:mm:ssZ}] ---\n{clientNotes}";
    }

    private static void ValidateInputs(
        string orderCode,
        string customerName,
        string siteAddress,
        string technicianName,
        decimal? latitude,
        decimal? longitude)
    {
        if (string.IsNullOrWhiteSpace(orderCode))
        {
            throw new DomainValidationException("OrderCode is required.");
        }

        if (string.IsNullOrWhiteSpace(customerName))
        {
            throw new DomainValidationException("CustomerName is required.");
        }

        if (string.IsNullOrWhiteSpace(siteAddress))
        {
            throw new DomainValidationException("SiteAddress is required.");
        }

        if (string.IsNullOrWhiteSpace(technicianName))
        {
            throw new DomainValidationException("TechnicianName is required.");
        }

        if (latitude is < -90m or > 90m)
        {
            throw new DomainValidationException("Latitude must be between -90 and 90 degrees.");
        }

        if (longitude is < -180m or > 180m)
        {
            throw new DomainValidationException("Longitude must be between -180 and 180 degrees.");
        }
    }

    private static string NormalizeChecklistJson(string? checklistJson) =>
        string.IsNullOrWhiteSpace(checklistJson) ? "[]" : checklistJson.Trim();

    private static string? NormalizeMutationId(string? mutationId) =>
        string.IsNullOrWhiteSpace(mutationId) ? null : mutationId.Trim();

    private static DateTime EnsureUtc(DateTime timestamp) =>
        timestamp.Kind == DateTimeKind.Utc ? timestamp : DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);
}

public sealed record ConflictResolutionReport(
    ConflictResolutionStrategy Strategy,
    long ClientBaseVersion,
    long PreviousServerVersion,
    long ResolvedServerVersion,
    string Summary);
