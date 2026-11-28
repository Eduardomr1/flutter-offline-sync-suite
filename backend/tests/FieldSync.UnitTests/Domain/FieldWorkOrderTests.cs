using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;
using FieldSync.Domain.Exceptions;
using FluentAssertions;

namespace FieldSync.UnitTests.Domain;

public sealed class FieldWorkOrderTests
{
    private static readonly DateTime FixedNow = new(2026, 11, 28, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_WithValidData_NormalizesOrderCodeAndInitializesVersionOne()
    {
        var order = FieldWorkOrder.Create(
            id: Guid.NewGuid(),
            orderCode: " wo-2026-001 ",
            customerName: " Northwind Energy ",
            siteAddress: " 1200 Substation Rd ",
            technicianName: " Elena Rivera ",
            status: WorkOrderStatus.Assigned,
            priority: WorkOrderPriority.High,
            notes: "Initial dispatch",
            checklistJson: null,
            latitude: 32.715736m,
            longitude: -117.161087m,
            clientMutationId: "mut-001",
            utcNow: FixedNow);

        order.OrderCode.Should().Be("WO-2026-001");
        order.CustomerName.Should().Be("Northwind Energy");
        order.ChecklistJson.Should().Be("[]");
        order.Version.Should().Be(1);
        order.IsDeleted.Should().BeFalse();
        order.UpdatedAtUtc.Should().Be(FixedNow);
    }

    [Theory]
    [InlineData(-91, 0)]
    [InlineData(91, 0)]
    [InlineData(0, -181)]
    [InlineData(0, 181)]
    public void Create_WithOutOfRangeCoordinates_ThrowsDomainValidationException(decimal lat, decimal lng)
    {
        var act = () => FieldWorkOrder.Create(
            id: Guid.NewGuid(),
            orderCode: "WO-GEO-ERR",
            customerName: "Grid Corp",
            siteAddress: "404 Hilltop",
            technicianName: "Carlos Mendez",
            status: WorkOrderStatus.Assigned,
            priority: WorkOrderPriority.Medium,
            notes: null,
            checklistJson: "[]",
            latitude: lat,
            longitude: lng,
            clientMutationId: null,
            utcNow: FixedNow);

        act.Should().Throw<DomainValidationException>();
    }

    [Fact]
    public void SoftDelete_SetsTombstoneTimestampAndIncrementsVersion()
    {
        var order = CreateSampleOrder();
        var deleteTime = FixedNow.AddMinutes(15);

        order.SoftDelete("mut-del-1", deleteTime);

        order.IsDeleted.Should().BeTrue();
        order.DeletedAtUtc.Should().Be(deleteTime);
        order.UpdatedAtUtc.Should().Be(deleteTime);
        order.Version.Should().Be(2);
    }

    [Fact]
    public void ApplyConflictResolution_ServerWins_PreservesAuthoritativeServerState()
    {
        var order = CreateSampleOrder();
        order.Update(
            customerName: "Apex Utilities",
            siteAddress: "500 Turbine Way",
            technicianName: "Sofia Kim",
            status: WorkOrderStatus.InProgress,
            priority: WorkOrderPriority.Critical,
            notes: "Server dispatch note",
            checklistJson: "[{\"step\":\"lockout\",\"done\":true}]",
            latitude: 33.448376m,
            longitude: -112.074036m,
            clientMutationId: "mut-server-2",
            utcNow: FixedNow.AddMinutes(5));

        var report = order.ApplyConflictResolution(
            strategy: ConflictResolutionStrategy.ServerWins,
            incomingOperation: SyncOperationType.Update,
            customerName: "Stale Client Name",
            siteAddress: "Old Address",
            technicianName: "Old Tech",
            status: WorkOrderStatus.Assigned,
            priority: WorkOrderPriority.Low,
            notes: "Stale note",
            checklistJson: "[]",
            latitude: null,
            longitude: null,
            clientBaseVersion: 1,
            clientMutationId: "mut-client-stale",
            utcNow: FixedNow.AddMinutes(10));

        report.Strategy.Should().Be(ConflictResolutionStrategy.ServerWins);
        report.PreviousServerVersion.Should().Be(2);
        report.ResolvedServerVersion.Should().Be(2);
        order.Version.Should().Be(2);
        order.Status.Should().Be(WorkOrderStatus.InProgress);
        order.Notes.Should().Be("Server dispatch note");
    }

    [Fact]
    public void ApplyConflictResolution_ClientWins_OverwritesServerAndIncrementsVersion()
    {
        var order = CreateSampleOrder();
        order.Update(
            customerName: "Apex Utilities",
            siteAddress: "500 Turbine Way",
            technicianName: "Sofia Kim",
            status: WorkOrderStatus.InProgress,
            priority: WorkOrderPriority.Medium,
            notes: "Server note",
            checklistJson: "[]",
            latitude: null,
            longitude: null,
            clientMutationId: "mut-server-2",
            utcNow: FixedNow.AddMinutes(5));

        var report = order.ApplyConflictResolution(
            strategy: ConflictResolutionStrategy.ClientWins,
            incomingOperation: SyncOperationType.Update,
            customerName: "Apex Utilities",
            siteAddress: "500 Turbine Way - Bay B",
            technicianName: "Sofia Kim",
            status: WorkOrderStatus.Completed,
            priority: WorkOrderPriority.High,
            notes: "Field unit replaced relay and verified voltage",
            checklistJson: "[{\"step\":\"relay\",\"done\":true}]",
            latitude: 33.450000m,
            longitude: -112.070000m,
            clientBaseVersion: 1,
            clientMutationId: "mut-client-win",
            utcNow: FixedNow.AddMinutes(12));

        report.Strategy.Should().Be(ConflictResolutionStrategy.ClientWins);
        report.ResolvedServerVersion.Should().Be(3);
        order.Status.Should().Be(WorkOrderStatus.Completed);
        order.SiteAddress.Should().Be("500 Turbine Way - Bay B");
        order.Notes.Should().Be("Field unit replaced relay and verified voltage");
    }

    [Fact]
    public void ApplyConflictResolution_MergeNotes_AppendsOfflineNotesWithoutLosingServerState()
    {
        var order = CreateSampleOrder();
        order.Update(
            customerName: "Apex Utilities",
            siteAddress: "500 Turbine Way",
            technicianName: "Sofia Kim",
            status: WorkOrderStatus.InProgress,
            priority: WorkOrderPriority.High,
            notes: "Dispatcher updated priority after storm alert.",
            checklistJson: "[]",
            latitude: null,
            longitude: null,
            clientMutationId: "mut-dispatch-2",
            utcNow: FixedNow.AddMinutes(5));

        var mergeTime = FixedNow.AddMinutes(20);
        var report = order.ApplyConflictResolution(
            strategy: ConflictResolutionStrategy.MergeNotes,
            incomingOperation: SyncOperationType.Update,
            customerName: "Apex Utilities",
            siteAddress: "500 Turbine Way",
            technicianName: "Sofia Kim",
            status: WorkOrderStatus.Assigned,
            priority: WorkOrderPriority.Low,
            notes: "Offline inspection: breaker #4 shows thermal wear.",
            checklistJson: "[{\"step\":\"thermal_scan\",\"done\":true}]",
            latitude: 33.451234m,
            longitude: -112.071234m,
            clientBaseVersion: 1,
            clientMutationId: "mut-offline-merge",
            utcNow: mergeTime);

        report.Strategy.Should().Be(ConflictResolutionStrategy.MergeNotes);
        report.ResolvedServerVersion.Should().Be(3);
        order.Status.Should().Be(WorkOrderStatus.InProgress);
        order.Priority.Should().Be(WorkOrderPriority.High);
        order.Notes.Should().Contain("Dispatcher updated priority after storm alert.");
        order.Notes.Should().Contain("Offline inspection: breaker #4 shows thermal wear.");
        order.Notes.Should().Contain("Merged Offline Note");
        order.Latitude.Should().Be(33.451234m);
        order.ChecklistJson.Should().Contain("thermal_scan");
    }

    private static FieldWorkOrder CreateSampleOrder() =>
        FieldWorkOrder.Create(
            id: Guid.NewGuid(),
            orderCode: "WO-1001",
            customerName: "Apex Utilities",
            siteAddress: "500 Turbine Way",
            technicianName: "Sofia Kim",
            status: WorkOrderStatus.Assigned,
            priority: WorkOrderPriority.Medium,
            notes: "Initial ticket",
            checklistJson: "[]",
            latitude: null,
            longitude: null,
            clientMutationId: "mut-create-1",
            utcNow: FixedNow);
}
