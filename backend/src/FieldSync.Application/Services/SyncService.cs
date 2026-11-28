using FieldSync.Application.Abstractions;
using FieldSync.Application.Contracts;
using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;
using FieldSync.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FieldSync.Application.Services;

public interface ISyncService
{
    Task<SyncPushResponse> PushAsync(SyncPushRequest request, CancellationToken ct = default);
    Task<SyncPullResponse> PullAsync(DateTime? sinceUtc, int limit = 100, CancellationToken ct = default);
    Task<IReadOnlyList<SyncAuditEntryDto>> GetAuditAsync(string? deviceId, int limit = 100, CancellationToken ct = default);
    Task<DeviceSyncSummaryDto> GetDeviceSummaryAsync(string deviceId, CancellationToken ct = default);
}

public sealed class SyncService : ISyncService
{
    private readonly IFieldSyncDbContext _dbContext;
    private readonly ISyncReadRepository _readRepository;
    private readonly IDateTimeProvider _clock;
    private readonly IValidator<SyncPushRequest> _pushValidator;

    public SyncService(
        IFieldSyncDbContext dbContext,
        ISyncReadRepository readRepository,
        IDateTimeProvider clock,
        IValidator<SyncPushRequest> pushValidator)
    {
        _dbContext = dbContext;
        _readRepository = readRepository;
        _clock = clock;
        _pushValidator = pushValidator;
    }

    public async Task<SyncPushResponse> PushAsync(SyncPushRequest request, CancellationToken ct = default)
    {
        await _pushValidator.ValidateAndThrowAsync(request, ct);

        var serverNow = _clock.UtcNow;
        var results = new List<SyncMutationResultDto>(request.Mutations.Count);

        var mutationIds = request.Mutations
            .Select(m => m.ClientMutationId.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var entityIds = request.Mutations
            .Select(m => m.EntityId)
            .Distinct()
            .ToArray();

        await using var transaction = await _dbContext.BeginTransactionAsync(ct);

        var existingAudits = await _dbContext.SyncMutationAudits
            .AsNoTracking()
            .Where(a => mutationIds.Contains(a.ClientMutationId))
            .ToDictionaryAsync(a => a.ClientMutationId, StringComparer.Ordinal, ct);

        var ordersById = await _dbContext.FieldWorkOrders
            .Where(o => entityIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, ct);

        var processedMutationIdsInBatch = new HashSet<string>(StringComparer.Ordinal);
        var appliedCount = 0;
        var duplicateCount = 0;
        var conflictCount = 0;

        foreach (var item in request.Mutations)
        {
            var normalizedMutationId = item.ClientMutationId.Trim();

            if (existingAudits.TryGetValue(normalizedMutationId, out var priorAudit) ||
                !processedMutationIdsInBatch.Add(normalizedMutationId))
            {
                ordersById.TryGetValue(item.EntityId, out var currentEntity);
                var currentVersion = currentEntity?.Version ?? priorAudit?.ServerVersion ?? item.BaseVersion;

                duplicateCount++;
                results.Add(new SyncMutationResultDto(
                    ClientMutationId: normalizedMutationId,
                    EntityId: item.EntityId,
                    Operation: item.Operation,
                    Outcome: SyncMutationOutcome.DuplicateIgnored,
                    ServerVersion: currentVersion,
                    ServerState: currentEntity?.ToDto(),
                    Conflict: null));
                continue;
            }

            var strategy = item.ConflictStrategy ?? request.DefaultConflictStrategy;
            var outcomeResult = ProcessMutation(
                request.DeviceId,
                normalizedMutationId,
                item,
                strategy,
                serverNow,
                ordersById);

            switch (outcomeResult.Outcome)
            {
                case SyncMutationOutcome.Applied:
                    appliedCount++;
                    break;
                case SyncMutationOutcome.ConflictResolved:
                    conflictCount++;
                    break;
                case SyncMutationOutcome.DuplicateIgnored:
                    duplicateCount++;
                    break;
            }

            results.Add(outcomeResult);
        }

        await _dbContext.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new SyncPushResponse(
            DeviceId: request.DeviceId.Trim(),
            ServerTimestampUtc: serverNow,
            AppliedCount: appliedCount,
            DuplicateIgnoredCount: duplicateCount,
            ConflictResolvedCount: conflictCount,
            Results: results);
    }

    public async Task<SyncPullResponse> PullAsync(
        DateTime? sinceUtc,
        int limit = 100,
        CancellationToken ct = default)
    {
        var clampedLimit = Math.Clamp(limit, 1, 500);
        var normalizedSince = sinceUtc.HasValue
            ? (sinceUtc.Value.Kind == DateTimeKind.Utc
                ? sinceUtc.Value
                : DateTime.SpecifyKind(sinceUtc.Value, DateTimeKind.Utc))
            : (DateTime?)null;

        var fetched = await _readRepository.GetDeltaWorkOrdersAsync(normalizedSince, clampedLimit + 1, ct);
        var hasMore = fetched.Count > clampedLimit;
        var changes = hasMore ? fetched.Take(clampedLimit).ToList() : fetched;

        return new SyncPullResponse(
            ServerTimestampUtc: _clock.UtcNow,
            SinceUtc: normalizedSince,
            HasMore: hasMore,
            Changes: changes);
    }

    public Task<IReadOnlyList<SyncAuditEntryDto>> GetAuditAsync(
        string? deviceId,
        int limit = 100,
        CancellationToken ct = default)
    {
        var clampedLimit = Math.Clamp(limit, 1, 500);
        return _readRepository.GetDeviceAuditLogAsync(
            string.IsNullOrWhiteSpace(deviceId) ? null : deviceId.Trim(),
            clampedLimit,
            ct);
    }

    public Task<DeviceSyncSummaryDto> GetDeviceSummaryAsync(string deviceId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            throw new DomainValidationException("DeviceId is required.");
        }

        return _readRepository.GetDeviceSyncSummaryAsync(deviceId.Trim(), ct);
    }

    private SyncMutationResultDto ProcessMutation(
        string deviceId,
        string mutationId,
        SyncMutationItemDto item,
        ConflictResolutionStrategy strategy,
        DateTime serverNow,
        Dictionary<Guid, FieldWorkOrder> ordersById)
    {
        return item.Operation switch
        {
            SyncOperationType.Create => HandleCreate(deviceId, mutationId, item, strategy, serverNow, ordersById),
            SyncOperationType.Update => HandleUpdate(deviceId, mutationId, item, strategy, serverNow, ordersById),
            SyncOperationType.Delete => HandleDelete(deviceId, mutationId, item, strategy, serverNow, ordersById),
            _ => throw new DomainValidationException($"Unsupported sync operation '{item.Operation}'.")
        };
    }

    private SyncMutationResultDto HandleCreate(
        string deviceId,
        string mutationId,
        SyncMutationItemDto item,
        ConflictResolutionStrategy strategy,
        DateTime serverNow,
        Dictionary<Guid, FieldWorkOrder> ordersById)
    {
        if (ordersById.TryGetValue(item.EntityId, out var existing))
        {
            var report = existing.ApplyConflictResolution(
                strategy: strategy,
                incomingOperation: SyncOperationType.Create,
                customerName: item.CustomerName ?? existing.CustomerName,
                siteAddress: item.SiteAddress ?? existing.SiteAddress,
                technicianName: item.TechnicianName ?? existing.TechnicianName,
                status: item.Status,
                priority: item.Priority,
                notes: item.Notes,
                checklistJson: item.ChecklistJson,
                latitude: item.Latitude,
                longitude: item.Longitude,
                clientBaseVersion: item.BaseVersion,
                clientMutationId: mutationId,
                utcNow: serverNow);

            _dbContext.SyncMutationAudits.Add(SyncMutationAudit.Create(
                deviceId: deviceId,
                clientMutationId: mutationId,
                entityId: existing.Id,
                operation: SyncOperationType.Create,
                outcome: SyncMutationOutcome.ConflictResolved,
                serverVersion: existing.Version,
                processedAtUtc: serverNow,
                conflictStrategy: report.Strategy,
                conflictDetails: report.Summary));

            return new SyncMutationResultDto(
                ClientMutationId: mutationId,
                EntityId: existing.Id,
                Operation: SyncOperationType.Create,
                Outcome: SyncMutationOutcome.ConflictResolved,
                ServerVersion: existing.Version,
                ServerState: existing.ToDto(),
                Conflict: ToConflictDto(report));
        }

        var created = FieldWorkOrder.Create(
            id: item.EntityId,
            orderCode: item.OrderCode!,
            customerName: item.CustomerName!,
            siteAddress: item.SiteAddress!,
            technicianName: item.TechnicianName!,
            status: item.Status,
            priority: item.Priority,
            notes: item.Notes,
            checklistJson: item.ChecklistJson,
            latitude: item.Latitude,
            longitude: item.Longitude,
            clientMutationId: mutationId,
            utcNow: serverNow);

        _dbContext.FieldWorkOrders.Add(created);
        ordersById[created.Id] = created;

        _dbContext.SyncMutationAudits.Add(SyncMutationAudit.Create(
            deviceId: deviceId,
            clientMutationId: mutationId,
            entityId: created.Id,
            operation: SyncOperationType.Create,
            outcome: SyncMutationOutcome.Applied,
            serverVersion: created.Version,
            processedAtUtc: serverNow));

        return new SyncMutationResultDto(
            ClientMutationId: mutationId,
            EntityId: created.Id,
            Operation: SyncOperationType.Create,
            Outcome: SyncMutationOutcome.Applied,
            ServerVersion: created.Version,
            ServerState: created.ToDto(),
            Conflict: null);
    }

    private SyncMutationResultDto HandleUpdate(
        string deviceId,
        string mutationId,
        SyncMutationItemDto item,
        ConflictResolutionStrategy strategy,
        DateTime serverNow,
        Dictionary<Guid, FieldWorkOrder> ordersById)
    {
        if (!ordersById.TryGetValue(item.EntityId, out var existing))
        {
            throw new WorkOrderNotFoundException(item.EntityId);
        }

        if (item.BaseVersion == existing.Version && !existing.IsDeleted)
        {
            existing.Update(
                customerName: item.CustomerName!,
                siteAddress: item.SiteAddress!,
                technicianName: item.TechnicianName!,
                status: item.Status,
                priority: item.Priority,
                notes: item.Notes,
                checklistJson: item.ChecklistJson,
                latitude: item.Latitude,
                longitude: item.Longitude,
                clientMutationId: mutationId,
                utcNow: serverNow);

            _dbContext.SyncMutationAudits.Add(SyncMutationAudit.Create(
                deviceId: deviceId,
                clientMutationId: mutationId,
                entityId: existing.Id,
                operation: SyncOperationType.Update,
                outcome: SyncMutationOutcome.Applied,
                serverVersion: existing.Version,
                processedAtUtc: serverNow));

            return new SyncMutationResultDto(
                ClientMutationId: mutationId,
                EntityId: existing.Id,
                Operation: SyncOperationType.Update,
                Outcome: SyncMutationOutcome.Applied,
                ServerVersion: existing.Version,
                ServerState: existing.ToDto(),
                Conflict: null);
        }

        var report = existing.ApplyConflictResolution(
            strategy: strategy,
            incomingOperation: SyncOperationType.Update,
            customerName: item.CustomerName!,
            siteAddress: item.SiteAddress!,
            technicianName: item.TechnicianName!,
            status: item.Status,
            priority: item.Priority,
            notes: item.Notes,
            checklistJson: item.ChecklistJson,
            latitude: item.Latitude,
            longitude: item.Longitude,
            clientBaseVersion: item.BaseVersion,
            clientMutationId: mutationId,
            utcNow: serverNow);

        _dbContext.SyncMutationAudits.Add(SyncMutationAudit.Create(
            deviceId: deviceId,
            clientMutationId: mutationId,
            entityId: existing.Id,
            operation: SyncOperationType.Update,
            outcome: SyncMutationOutcome.ConflictResolved,
            serverVersion: existing.Version,
            processedAtUtc: serverNow,
            conflictStrategy: report.Strategy,
            conflictDetails: report.Summary));

        return new SyncMutationResultDto(
            ClientMutationId: mutationId,
            EntityId: existing.Id,
            Operation: SyncOperationType.Update,
            Outcome: SyncMutationOutcome.ConflictResolved,
            ServerVersion: existing.Version,
            ServerState: existing.ToDto(),
            Conflict: ToConflictDto(report));
    }

    private SyncMutationResultDto HandleDelete(
        string deviceId,
        string mutationId,
        SyncMutationItemDto item,
        ConflictResolutionStrategy strategy,
        DateTime serverNow,
        Dictionary<Guid, FieldWorkOrder> ordersById)
    {
        if (!ordersById.TryGetValue(item.EntityId, out var existing))
        {
            throw new WorkOrderNotFoundException(item.EntityId);
        }

        if (item.BaseVersion == existing.Version)
        {
            existing.SoftDelete(mutationId, serverNow);

            _dbContext.SyncMutationAudits.Add(SyncMutationAudit.Create(
                deviceId: deviceId,
                clientMutationId: mutationId,
                entityId: existing.Id,
                operation: SyncOperationType.Delete,
                outcome: SyncMutationOutcome.Applied,
                serverVersion: existing.Version,
                processedAtUtc: serverNow));

            return new SyncMutationResultDto(
                ClientMutationId: mutationId,
                EntityId: existing.Id,
                Operation: SyncOperationType.Delete,
                Outcome: SyncMutationOutcome.Applied,
                ServerVersion: existing.Version,
                ServerState: existing.ToDto(),
                Conflict: null);
        }

        var report = existing.ApplyConflictResolution(
            strategy: strategy,
            incomingOperation: SyncOperationType.Delete,
            customerName: existing.CustomerName,
            siteAddress: existing.SiteAddress,
            technicianName: existing.TechnicianName,
            status: existing.Status,
            priority: existing.Priority,
            notes: item.Notes,
            checklistJson: existing.ChecklistJson,
            latitude: existing.Latitude,
            longitude: existing.Longitude,
            clientBaseVersion: item.BaseVersion,
            clientMutationId: mutationId,
            utcNow: serverNow);

        _dbContext.SyncMutationAudits.Add(SyncMutationAudit.Create(
            deviceId: deviceId,
            clientMutationId: mutationId,
            entityId: existing.Id,
            operation: SyncOperationType.Delete,
            outcome: SyncMutationOutcome.ConflictResolved,
            serverVersion: existing.Version,
            processedAtUtc: serverNow,
            conflictStrategy: report.Strategy,
            conflictDetails: report.Summary));

        return new SyncMutationResultDto(
            ClientMutationId: mutationId,
            EntityId: existing.Id,
            Operation: SyncOperationType.Delete,
            Outcome: SyncMutationOutcome.ConflictResolved,
            ServerVersion: existing.Version,
            ServerState: existing.ToDto(),
            Conflict: ToConflictDto(report));
    }

    private static SyncConflictDetailDto ToConflictDto(ConflictResolutionReport report) =>
        new(
            Strategy: report.Strategy,
            ClientBaseVersion: report.ClientBaseVersion,
            PreviousServerVersion: report.PreviousServerVersion,
            ResolvedServerVersion: report.ResolvedServerVersion,
            Summary: report.Summary);
}
