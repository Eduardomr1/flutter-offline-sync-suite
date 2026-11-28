using FieldSync.Application.Abstractions;
using FieldSync.Application.Contracts;
using FieldSync.Application.Services;
using FieldSync.Application.Validators;
using FieldSync.Domain.Enums;
using FieldSync.Infrastructure.Persistence;
using FluentAssertions;
using FluentValidation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FieldSync.UnitTests.Application;

public sealed class SyncServiceTests : IAsyncLifetime
{
    private SqliteConnection _connection = default!;
    private FieldSyncDbContext _dbContext = default!;
    private FakeClock _clock = default!;
    private SyncService _sut = default!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<FieldSyncDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new FieldSyncDbContext(options);
        await _dbContext.Database.EnsureCreatedAsync();

        _clock = new FakeClock(new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc));
        var readRepo = new DapperSyncReadRepository(_dbContext);
        _sut = new SyncService(_dbContext, readRepo, _clock, new SyncPushRequestValidator());
    }

    public async Task DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task PushAsync_WhenClientRetriesSameMutationId_ReturnsDuplicateIgnoredWithoutMutatingState()
    {
        var orderId = Guid.NewGuid();
        var request = new SyncPushRequest(
            DeviceId: "tablet-field-01",
            Mutations:
            [
                new SyncMutationItemDto(
                    ClientMutationId: "mut-idempotent-100",
                    EntityId: orderId,
                    Operation: SyncOperationType.Create,
                    BaseVersion: 0,
                    OrderCode: "WO-IDEM-01",
                    CustomerName: "Solstice Solar",
                    SiteAddress: "88 Inverter Blvd",
                    TechnicianName: "Diego Morales",
                    Status: WorkOrderStatus.Assigned,
                    Priority: WorkOrderPriority.High,
                    Notes: "Created offline")
            ]);

        var firstResponse = await _sut.PushAsync(request);
        _clock.Advance(TimeSpan.FromSeconds(30));
        var retryResponse = await _sut.PushAsync(request);

        firstResponse.AppliedCount.Should().Be(1);
        firstResponse.DuplicateIgnoredCount.Should().Be(0);
        firstResponse.Results[0].Outcome.Should().Be(SyncMutationOutcome.Applied);
        firstResponse.Results[0].ServerVersion.Should().Be(1);

        retryResponse.AppliedCount.Should().Be(0);
        retryResponse.DuplicateIgnoredCount.Should().Be(1);
        retryResponse.Results[0].Outcome.Should().Be(SyncMutationOutcome.DuplicateIgnored);
        retryResponse.Results[0].ServerVersion.Should().Be(1);
        retryResponse.Results[0].ServerState.Should().NotBeNull();

        (await _dbContext.FieldWorkOrders.CountAsync()).Should().Be(1);
        (await _dbContext.SyncMutationAudits.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task PushAsync_WithDuplicateMutationInsideSameBatch_ProcessesOnceAndIgnoresSecond()
    {
        var orderId = Guid.NewGuid();
        var mutation = new SyncMutationItemDto(
            ClientMutationId: "mut-same-batch-dup",
            EntityId: orderId,
            Operation: SyncOperationType.Create,
            BaseVersion: 0,
            OrderCode: "WO-BATCH-DUP",
            CustomerName: "Metro Water",
            SiteAddress: "14 Pump Station",
            TechnicianName: "Lina Park");

        var response = await _sut.PushAsync(new SyncPushRequest(
            DeviceId: "phone-field-09",
            Mutations: [mutation, mutation]));

        response.AppliedCount.Should().Be(1);
        response.DuplicateIgnoredCount.Should().Be(1);
        response.Results[0].Outcome.Should().Be(SyncMutationOutcome.Applied);
        response.Results[1].Outcome.Should().Be(SyncMutationOutcome.DuplicateIgnored);
    }

    [Fact]
    public async Task PushAsync_WhenBaseVersionConflicts_ResolvesWithMergeNotesAndReturnsServerState()
    {
        var orderId = Guid.NewGuid();

        // Step 1: Create initial work order (v1)
        await _sut.PushAsync(new SyncPushRequest(
            DeviceId: "device-a",
            Mutations:
            [
                new SyncMutationItemDto(
                    ClientMutationId: "mut-v1",
                    EntityId: orderId,
                    Operation: SyncOperationType.Create,
                    BaseVersion: 0,
                    OrderCode: "WO-CONF-01",
                    CustomerName: "Harbor Grid",
                    SiteAddress: "Pier 9 Substation",
                    TechnicianName: "A. Chen",
                    Notes: "Base ticket")
            ]));

        // Step 2: Device A advances server to v2
        _clock.Advance(TimeSpan.FromMinutes(2));
        await _sut.PushAsync(new SyncPushRequest(
            DeviceId: "device-a",
            Mutations:
            [
                new SyncMutationItemDto(
                    ClientMutationId: "mut-v2",
                    EntityId: orderId,
                    Operation: SyncOperationType.Update,
                    BaseVersion: 1,
                    OrderCode: "WO-CONF-01",
                    CustomerName: "Harbor Grid",
                    SiteAddress: "Pier 9 Substation",
                    TechnicianName: "A. Chen",
                    Status: WorkOrderStatus.InProgress,
                    Priority: WorkOrderPriority.Critical,
                    Notes: "Server note from Device A")
            ]));

        // Step 3: Device B pushes stale offline edit based on v1 with MergeNotes
        _clock.Advance(TimeSpan.FromMinutes(3));
        var conflictResponse = await _sut.PushAsync(new SyncPushRequest(
            DeviceId: "device-b",
            DefaultConflictStrategy: ConflictResolutionStrategy.MergeNotes,
            Mutations:
            [
                new SyncMutationItemDto(
                    ClientMutationId: "mut-b-stale",
                    EntityId: orderId,
                    Operation: SyncOperationType.Update,
                    BaseVersion: 1,
                    OrderCode: "WO-CONF-01",
                    CustomerName: "Harbor Grid",
                    SiteAddress: "Pier 9 Substation",
                    TechnicianName: "B. Ortiz",
                    Status: WorkOrderStatus.Assigned,
                    Priority: WorkOrderPriority.Low,
                    Notes: "Offline meter reading from Device B: 238V")
            ]));

        conflictResponse.ConflictResolvedCount.Should().Be(1);
        var result = conflictResponse.Results.Single();
        result.Outcome.Should().Be(SyncMutationOutcome.ConflictResolved);
        result.ServerVersion.Should().Be(3);
        result.Conflict.Should().NotBeNull();
        result.Conflict!.Strategy.Should().Be(ConflictResolutionStrategy.MergeNotes);
        result.Conflict.ClientBaseVersion.Should().Be(1);
        result.Conflict.PreviousServerVersion.Should().Be(2);
        result.Conflict.ResolvedServerVersion.Should().Be(3);
        result.ServerState.Should().NotBeNull();
        result.ServerState!.Notes.Should().Contain("Server note from Device A");
        result.ServerState.Notes.Should().Contain("Offline meter reading from Device B: 238V");
        result.ServerState.Status.Should().Be(WorkOrderStatus.InProgress);
    }

    [Fact]
    public async Task PullAsync_ReturnsUpdatedOrdersAndSoftDeletedTombstonesSinceCursor()
    {
        var activeId = Guid.NewGuid();
        var deletedId = Guid.NewGuid();

        await _sut.PushAsync(new SyncPushRequest(
            DeviceId: "device-pull-1",
            Mutations:
            [
                new SyncMutationItemDto("m-1", activeId, SyncOperationType.Create, 0, "WO-PULL-1", "Cust A", "Addr 1", "Tech 1"),
                new SyncMutationItemDto("m-2", deletedId, SyncOperationType.Create, 0, "WO-PULL-2", "Cust B", "Addr 2", "Tech 2")
            ]));

        var cursorAfterCreates = _clock.UtcNow.AddSeconds(1);

        _clock.Advance(TimeSpan.FromSeconds(10));
        await _sut.PushAsync(new SyncPushRequest(
            DeviceId: "device-pull-1",
            Mutations:
            [
                new SyncMutationItemDto("m-3", deletedId, SyncOperationType.Delete, 1, null, null, null, null)
            ]));

        var delta = await _sut.PullAsync(sinceUtc: cursorAfterCreates, limit: 100);

        delta.Changes.Should().HaveCount(1);
        delta.HasMore.Should().BeFalse();
        delta.Changes[0].Id.Should().Be(deletedId);
        delta.Changes[0].IsDeleted.Should().BeTrue();
        delta.Changes[0].DeletedAtUtc.Should().NotBeNull();
        delta.Changes[0].Version.Should().Be(2);
    }

    [Fact]
    public async Task PushAsync_WithEmptyMutations_ThrowsValidationException()
    {
        var invalidRequest = new SyncPushRequest(DeviceId: "", Mutations: []);

        var act = () => _sut.PushAsync(invalidRequest);

        await act.Should().ThrowAsync<ValidationException>();
    }

    private sealed class FakeClock : IDateTimeProvider
    {
        public FakeClock(DateTime initialUtc)
        {
            UtcNow = initialUtc;
        }

        public DateTime UtcNow { get; private set; }

        public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);
    }
}
