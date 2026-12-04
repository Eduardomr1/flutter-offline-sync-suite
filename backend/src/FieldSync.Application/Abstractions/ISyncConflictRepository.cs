using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;

namespace FieldSync.Application.Abstractions;

public interface ISyncConflictRepository
{
    Task<SyncConflictRecord?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<SyncConflictRecord>> ListAsync(SyncConflictStatus? status = null, CancellationToken ct = default);
    Task<bool> WorkOrderExistsAsync(Guid workOrderId, CancellationToken ct = default);
    Task AddAsync(SyncConflictRecord conflict, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
