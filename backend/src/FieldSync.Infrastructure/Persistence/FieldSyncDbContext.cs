using FieldSync.Application.Abstractions;
using FieldSync.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage;

namespace FieldSync.Infrastructure.Persistence;

public sealed class FieldSyncDbContext : DbContext, IFieldSyncDbContext
{
    public FieldSyncDbContext(DbContextOptions<FieldSyncDbContext> options)
        : base(options)
    {
    }

    public DbSet<FieldWorkOrder> FieldWorkOrders => Set<FieldWorkOrder>();
    public DbSet<SyncMutationAudit> SyncMutationAudits => Set<SyncMutationAudit>();
    public DbSet<OrderAttachment> OrderAttachments => Set<OrderAttachment>();
    public DbSet<DeviceSyncProfile> DeviceProfiles => Set<DeviceSyncProfile>();
    public DbSet<SyncConflictRecord> SyncConflicts => Set<SyncConflictRecord>();

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct = default) =>
        Database.BeginTransactionAsync(ct);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FieldSyncDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}

public sealed class FieldSyncDbContextDesignTimeFactory : IDesignTimeDbContextFactory<FieldSyncDbContext>
{
    public FieldSyncDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<FieldSyncDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__FieldSyncDb")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=FieldSyncDb;Trusted_Connection=True;TrustServerCertificate=True;";

        optionsBuilder.UseSqlServer(connectionString, sql =>
            sql.MigrationsHistoryTable("__EFMigrationsHistory", "sync"));

        return new FieldSyncDbContext(optionsBuilder.Options);
    }
}

public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}
