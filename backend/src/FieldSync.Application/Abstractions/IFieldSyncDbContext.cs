using FieldSync.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FieldSync.Application.Abstractions;

public interface IFieldSyncDbContext
{
    DbSet<FieldWorkOrder> FieldWorkOrders { get; }
    DbSet<SyncMutationAudit> SyncMutationAudits { get; }
    DbSet<OrderAttachment> OrderAttachments { get; }
    DbSet<DeviceSyncProfile> DeviceProfiles { get; }

    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct = default);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
}
