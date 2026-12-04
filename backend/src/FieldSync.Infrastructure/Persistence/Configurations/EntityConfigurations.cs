using FieldSync.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FieldSync.Infrastructure.Persistence.Configurations;

public sealed class FieldWorkOrderConfiguration : IEntityTypeConfiguration<FieldWorkOrder>
{
    public void Configure(EntityTypeBuilder<FieldWorkOrder> builder)
    {
        builder.ToTable("FieldWorkOrders", "sync");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.OrderCode)
            .IsRequired()
            .HasMaxLength(40);

        builder.Property(x => x.CustomerName)
            .IsRequired()
            .HasMaxLength(160);

        builder.Property(x => x.SiteAddress)
            .IsRequired()
            .HasMaxLength(300);

        builder.Property(x => x.TechnicianName)
            .IsRequired()
            .HasMaxLength(120);

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.Priority)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.Notes)
            .IsRequired()
            .HasMaxLength(4000)
            .HasDefaultValue(string.Empty);

        builder.Property(x => x.ChecklistJson)
            .IsRequired()
            .HasDefaultValue("[]");

        builder.Property(x => x.Latitude)
            .HasPrecision(9, 6);

        builder.Property(x => x.Longitude)
            .HasPrecision(9, 6);

        builder.Property(x => x.Version)
            .IsRequired()
            .IsConcurrencyToken();

        builder.Property(x => x.ClientMutationId)
            .HasMaxLength(128);

        builder.Property(x => x.UpdatedAtUtc)
            .IsRequired();

        builder.Property(x => x.DeletedAtUtc);

        builder.HasIndex(x => x.OrderCode)
            .IsUnique()
            .HasDatabaseName("UX_FieldWorkOrders_OrderCode");

        builder.HasIndex(x => new { x.UpdatedAtUtc, x.Id })
            .HasDatabaseName("IX_FieldWorkOrders_DeltaSync");

        builder.HasIndex(x => x.DeletedAtUtc)
            .HasDatabaseName("IX_FieldWorkOrders_DeletedAtUtc");
    }
}

public sealed class SyncMutationAuditConfiguration : IEntityTypeConfiguration<SyncMutationAudit>
{
    public void Configure(EntityTypeBuilder<SyncMutationAudit> builder)
    {
        builder.ToTable("SyncMutationAudits", "sync");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.DeviceId)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(x => x.ClientMutationId)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(x => x.EntityId)
            .IsRequired();

        builder.Property(x => x.Operation)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.Outcome)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.ConflictStrategy)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.ServerVersion)
            .IsRequired();

        builder.Property(x => x.ConflictDetails)
            .HasMaxLength(1000);

        builder.Property(x => x.ProcessedAtUtc)
            .IsRequired();

        builder.HasIndex(x => x.ClientMutationId)
            .IsUnique()
            .HasDatabaseName("UX_SyncMutationAudits_ClientMutationId");

        builder.HasIndex(x => new { x.DeviceId, x.ProcessedAtUtc })
            .HasDatabaseName("IX_SyncMutationAudits_DeviceId_ProcessedAtUtc");
    }
}

public sealed class OrderAttachmentConfiguration : IEntityTypeConfiguration<OrderAttachment>
{
    public void Configure(EntityTypeBuilder<OrderAttachment> builder)
    {
        builder.ToTable("OrderAttachments", "sync");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.WorkOrderId)
            .IsRequired();

        builder.Property(x => x.ClientAttachmentId)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(x => x.FileName)
            .IsRequired()
            .HasMaxLength(260);

        builder.Property(x => x.ContentType)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(x => x.SizeBytes)
            .IsRequired();

        builder.Property(x => x.Sha256Checksum)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(x => x.StorageUri)
            .IsRequired()
            .HasMaxLength(1000);

        builder.Property(x => x.DeviceId)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(x => x.CapturedAtUtc)
            .IsRequired();

        builder.Property(x => x.UploadedAtUtc)
            .IsRequired();

        builder.HasOne<FieldWorkOrder>()
            .WithMany()
            .HasForeignKey(x => x.WorkOrderId)
            .HasConstraintName("FK_OrderAttachments_FieldWorkOrders_WorkOrderId")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.ClientAttachmentId)
            .IsUnique()
            .HasDatabaseName("UX_OrderAttachments_ClientAttachmentId");

        builder.HasIndex(x => new { x.WorkOrderId, x.CapturedAtUtc })
            .HasDatabaseName("IX_OrderAttachments_WorkOrderId_CapturedAtUtc");
    }
}

public sealed class DeviceSyncProfileConfiguration : IEntityTypeConfiguration<DeviceSyncProfile>
{
    public void Configure(EntityTypeBuilder<DeviceSyncProfile> builder)
    {
        builder.ToTable("DeviceProfiles", "sync");

        builder.HasKey(x => x.DeviceId);

        builder.Property(x => x.DeviceId)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(x => x.Platform)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.AppVersion)
            .IsRequired()
            .HasMaxLength(40);

        builder.Property(x => x.PendingOutboxCount)
            .IsRequired()
            .HasDefaultValue(0);

        builder.Property(x => x.TotalSyncedMutations)
            .IsRequired()
            .HasDefaultValue(0L);

        builder.Property(x => x.BatteryPercent);

        builder.Property(x => x.LastHeartbeatAtUtc)
            .IsRequired();

        builder.HasIndex(x => x.LastHeartbeatAtUtc)
            .HasDatabaseName("IX_DeviceProfiles_LastHeartbeatAtUtc");
    }
}

public sealed class SyncConflictRecordConfiguration : IEntityTypeConfiguration<SyncConflictRecord>
{
    public void Configure(EntityTypeBuilder<SyncConflictRecord> builder)
    {
        builder.ToTable("SyncConflicts", "sync");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.WorkOrderId)
            .IsRequired();

        builder.Property(x => x.DeviceId)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(x => x.ClientPayloadJson)
            .IsRequired();

        builder.Property(x => x.ServerSnapshotJson)
            .IsRequired();

        builder.Property(x => x.ConflictReason)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.ResolutionNotes)
            .HasMaxLength(2000);

        builder.Property(x => x.DetectedAtUtc)
            .IsRequired();

        builder.Property(x => x.ResolvedAtUtc);

        builder.Property(x => x.ResolvedBy)
            .HasMaxLength(120);

        builder.HasOne<FieldWorkOrder>()
            .WithMany()
            .HasForeignKey(x => x.WorkOrderId)
            .HasConstraintName("FK_SyncConflicts_FieldWorkOrders_WorkOrderId")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.Status, x.DetectedAtUtc })
            .HasDatabaseName("IX_SyncConflicts_Status_DetectedAtUtc");

        builder.HasIndex(x => new { x.WorkOrderId, x.DetectedAtUtc })
            .HasDatabaseName("IX_SyncConflicts_WorkOrderId_DetectedAtUtc");

        builder.HasIndex(x => new { x.DeviceId, x.DetectedAtUtc })
            .HasDatabaseName("IX_SyncConflicts_DeviceId_DetectedAtUtc");
    }
}
