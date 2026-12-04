using FieldSync.Application.Abstractions;
using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FieldSync.Infrastructure.Persistence;

public sealed class EfSyncConflictRepository : ISyncConflictRepository
{
    private readonly FieldSyncDbContext _dbContext;

    public EfSyncConflictRepository(FieldSyncDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<SyncConflictRecord?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _dbContext.SyncConflicts
            .FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<SyncConflictRecord>> ListAsync(
        SyncConflictStatus? status = null,
        CancellationToken ct = default)
    {
        IQueryable<SyncConflictRecord> query = _dbContext.SyncConflicts.AsNoTracking();

        if (status.HasValue)
        {
            query = query.Where(c => c.Status == status.Value);
        }

        return await query
            .OrderByDescending(c => c.DetectedAtUtc)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);
    }

    public Task<bool> WorkOrderExistsAsync(Guid workOrderId, CancellationToken ct = default) =>
        _dbContext.FieldWorkOrders
            .AsNoTracking()
            .AnyAsync(o => o.Id == workOrderId, ct);

    public async Task AddAsync(SyncConflictRecord conflict, CancellationToken ct = default)
    {
        await _dbContext.SyncConflicts.AddAsync(conflict, ct);
    }

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        _dbContext.SaveChangesAsync(ct);
}
