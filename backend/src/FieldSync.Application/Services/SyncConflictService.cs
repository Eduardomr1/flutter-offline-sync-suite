using FieldSync.Application.Abstractions;
using FieldSync.Application.Contracts;
using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;
using FieldSync.Domain.Exceptions;
using FluentValidation;

namespace FieldSync.Application.Services;

public interface ISyncConflictService
{
    Task<IReadOnlyList<SyncConflictDto>> ListAsync(SyncConflictStatus? status = null, CancellationToken ct = default);
    Task<ConflictSummaryDto> GetSummaryAsync(CancellationToken ct = default);
    Task<SyncConflictDto> RecordConflictAsync(CreateConflictRequest request, CancellationToken ct = default);
    Task<SyncConflictDto> ResolveConflictAsync(Guid id, ResolveConflictRequest request, CancellationToken ct = default);
}

public sealed class SyncConflictService : ISyncConflictService
{
    private readonly ISyncConflictRepository _repository;
    private readonly IDateTimeProvider _clock;
    private readonly IValidator<CreateConflictRequest> _createValidator;
    private readonly IValidator<ResolveConflictRequest> _resolveValidator;

    public SyncConflictService(
        ISyncConflictRepository repository,
        IDateTimeProvider clock,
        IValidator<CreateConflictRequest> createValidator,
        IValidator<ResolveConflictRequest> resolveValidator)
    {
        _repository = repository;
        _clock = clock;
        _createValidator = createValidator;
        _resolveValidator = resolveValidator;
    }

    public async Task<IReadOnlyList<SyncConflictDto>> ListAsync(
        SyncConflictStatus? status = null,
        CancellationToken ct = default)
    {
        var items = await _repository.ListAsync(status, ct);
        return items.Select(c => c.ToDto()).ToList();
    }

    public async Task<ConflictSummaryDto> GetSummaryAsync(CancellationToken ct = default)
    {
        var all = await _repository.ListAsync(status: null, ct);

        var pending = all.Where(c => c.Status == SyncConflictStatus.Pending).ToList();
        var keepServerCount = all.Count(c => c.Status == SyncConflictStatus.ResolvedKeepServer);
        var keepClientCount = all.Count(c => c.Status == SyncConflictStatus.ResolvedKeepClient);
        var mergedCount = all.Count(c => c.Status == SyncConflictStatus.ResolvedMerged);

        DateTime? oldestPendingDetectedAtUtc = pending.Count > 0
            ? pending.Min(c => c.DetectedAtUtc)
            : null;

        double? oldestPendingAgeMinutes = oldestPendingDetectedAtUtc.HasValue
            ? Math.Round(Math.Max(0d, (_clock.UtcNow - oldestPendingDetectedAtUtc.Value).TotalMinutes), 2)
            : null;

        return new ConflictSummaryDto(
            TotalCount: all.Count,
            PendingCount: pending.Count,
            ResolvedKeepServerCount: keepServerCount,
            ResolvedKeepClientCount: keepClientCount,
            ResolvedMergedCount: mergedCount,
            OldestPendingDetectedAtUtc: oldestPendingDetectedAtUtc,
            OldestPendingAgeMinutes: oldestPendingAgeMinutes);
    }

    public async Task<SyncConflictDto> RecordConflictAsync(
        CreateConflictRequest request,
        CancellationToken ct = default)
    {
        await _createValidator.ValidateAndThrowAsync(request, ct);

        var workOrderExists = await _repository.WorkOrderExistsAsync(request.WorkOrderId, ct);
        if (!workOrderExists)
        {
            throw new WorkOrderNotFoundException(request.WorkOrderId);
        }

        var conflict = SyncConflictRecord.Create(
            id: Guid.NewGuid(),
            workOrderId: request.WorkOrderId,
            deviceId: request.DeviceId,
            clientPayloadJson: request.ClientPayloadJson,
            serverSnapshotJson: request.ServerSnapshotJson,
            conflictReason: request.ConflictReason,
            detectedAtUtc: request.DetectedAtUtc ?? _clock.UtcNow);

        await _repository.AddAsync(conflict, ct);
        await _repository.SaveChangesAsync(ct);

        return conflict.ToDto();
    }

    public async Task<SyncConflictDto> ResolveConflictAsync(
        Guid id,
        ResolveConflictRequest request,
        CancellationToken ct = default)
    {
        await _resolveValidator.ValidateAndThrowAsync(request, ct);

        var conflict = await _repository.GetByIdAsync(id, ct);
        if (conflict is null)
        {
            throw new SyncConflictNotFoundException(id);
        }

        conflict.Resolve(
            strategy: request.Strategy,
            resolvedBy: request.ResolvedBy,
            notes: request.ResolutionNotes,
            resolvedAtUtc: _clock.UtcNow);

        await _repository.SaveChangesAsync(ct);

        return conflict.ToDto();
    }
}
