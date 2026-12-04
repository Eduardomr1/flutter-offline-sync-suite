using FieldSync.Application.Abstractions;
using FieldSync.Application.Contracts;
using FieldSync.Application.Services;
using FieldSync.Application.Validators;
using FieldSync.Domain.Entities;
using FieldSync.Domain.Enums;
using FieldSync.Domain.Exceptions;
using FluentAssertions;
using FluentValidation;

namespace FieldSync.UnitTests.Domain;

public sealed class SyncConflictTests
{
    private sealed class FakeClock(DateTime utcNow) : IDateTimeProvider
    {
        public DateTime UtcNow { get; set; } = utcNow;
    }

    private sealed class InMemoryConflictRepository : ISyncConflictRepository
    {
        public HashSet<Guid> ExistingWorkOrderIds { get; } = [];
        public Dictionary<Guid, SyncConflictRecord> Store { get; } = [];

        public Task<SyncConflictRecord?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Store.GetValueOrDefault(id));

        public Task<IReadOnlyList<SyncConflictRecord>> ListAsync(
            SyncConflictStatus? status = null,
            CancellationToken ct = default)
        {
            IEnumerable<SyncConflictRecord> query = Store.Values;
            if (status.HasValue)
            {
                query = query.Where(c => c.Status == status.Value);
            }

            IReadOnlyList<SyncConflictRecord> result = query
                .OrderByDescending(c => c.DetectedAtUtc)
                .ThenBy(c => c.Id)
                .ToList();
            return Task.FromResult(result);
        }

        public Task<bool> WorkOrderExistsAsync(Guid workOrderId, CancellationToken ct = default) =>
            Task.FromResult(ExistingWorkOrderIds.Contains(workOrderId));

        public Task AddAsync(SyncConflictRecord conflict, CancellationToken ct = default)
        {
            Store[conflict.Id] = conflict;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    [Fact]
    public void Create_WithValidInputs_InitializesPendingConflict()
    {
        var workOrderId = Guid.NewGuid();
        var detectedAt = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);

        var record = SyncConflictRecord.Create(
            id: Guid.Empty,
            workOrderId: workOrderId,
            deviceId: "  tablet-01  ",
            clientPayloadJson: "{\"notes\":\"offline\"}",
            serverSnapshotJson: "{\"notes\":\"server\"}",
            conflictReason: "Version mismatch",
            detectedAtUtc: detectedAt);

        record.Id.Should().NotBeEmpty();
        record.WorkOrderId.Should().Be(workOrderId);
        record.DeviceId.Should().Be("tablet-01");
        record.Status.Should().Be(SyncConflictStatus.Pending);
        record.ResolvedAtUtc.Should().BeNull();
        record.ResolvedBy.Should().BeNull();
        record.DetectedAtUtc.Should().Be(detectedAt);
    }

    [Fact]
    public void Create_WithEmptyWorkOrderId_ThrowsDomainValidationException()
    {
        var act = () => SyncConflictRecord.Create(
            id: Guid.NewGuid(),
            workOrderId: Guid.Empty,
            deviceId: "tablet-01",
            clientPayloadJson: "{}",
            serverSnapshotJson: "{}",
            conflictReason: "Version mismatch",
            detectedAtUtc: DateTime.UtcNow);

        act.Should().Throw<DomainValidationException>();
    }

    [Theory]
    [InlineData(ConflictResolutionStrategy.ServerWins, SyncConflictStatus.ResolvedKeepServer)]
    [InlineData(ConflictResolutionStrategy.ClientWins, SyncConflictStatus.ResolvedKeepClient)]
    [InlineData(ConflictResolutionStrategy.MergeNotes, SyncConflictStatus.ResolvedMerged)]
    public void Resolve_TransitionsPendingToExpectedStatus(
        ConflictResolutionStrategy strategy,
        SyncConflictStatus expectedStatus)
    {
        var record = SyncConflictRecord.Create(
            id: Guid.NewGuid(),
            workOrderId: Guid.NewGuid(),
            deviceId: "tablet-01",
            clientPayloadJson: "{\"notes\":\"offline\"}",
            serverSnapshotJson: "{\"notes\":\"server\"}",
            conflictReason: "Concurrent update",
            detectedAtUtc: DateTime.UtcNow.AddMinutes(-10));

        var resolvedAt = DateTime.UtcNow;
        record.Resolve(strategy, "dispatcher@fieldsync.local", "Reviewed by ops", resolvedAt);

        record.Status.Should().Be(expectedStatus);
        record.ResolvedBy.Should().Be("dispatcher@fieldsync.local");
        record.ResolutionNotes.Should().Be("Reviewed by ops");
        record.ResolvedAtUtc.Should().Be(resolvedAt);
    }

    [Fact]
    public void Resolve_Twice_ThrowsSyncConflictAlreadyResolvedException()
    {
        var record = SyncConflictRecord.Create(
            id: Guid.NewGuid(),
            workOrderId: Guid.NewGuid(),
            deviceId: "tablet-01",
            clientPayloadJson: "{}",
            serverSnapshotJson: "{}",
            conflictReason: "Concurrent update",
            detectedAtUtc: DateTime.UtcNow.AddMinutes(-5));

        record.Resolve(ConflictResolutionStrategy.ServerWins, "ops.lead", "Kept server");

        var secondAttempt = () => record.Resolve(ConflictResolutionStrategy.ClientWins, "ops.lead", "Override");
        secondAttempt.Should().Throw<SyncConflictAlreadyResolvedException>()
            .Which.CurrentStatus.Should().Be(SyncConflictStatus.ResolvedKeepServer);
    }

    [Fact]
    public void Resolve_WithoutResolvedBy_ThrowsDomainValidationException()
    {
        var record = SyncConflictRecord.Create(
            id: Guid.NewGuid(),
            workOrderId: Guid.NewGuid(),
            deviceId: "tablet-01",
            clientPayloadJson: "{}",
            serverSnapshotJson: "{}",
            conflictReason: "Concurrent update",
            detectedAtUtc: DateTime.UtcNow);

        var act = () => record.Resolve(ConflictResolutionStrategy.MergeNotes, "   ", null);
        act.Should().Throw<DomainValidationException>();
    }

    [Fact]
    public async Task SyncConflictService_RecordResolveAndSummarize_ComputesAccurateMetrics()
    {
        var now = new DateTime(2026, 12, 4, 15, 0, 0, DateTimeKind.Utc);
        var clock = new FakeClock(now);
        var repo = new InMemoryConflictRepository();
        var workOrderId = Guid.NewGuid();
        repo.ExistingWorkOrderIds.Add(workOrderId);

        var service = new SyncConflictService(
            repo,
            clock,
            new CreateConflictRequestValidator(),
            new ResolveConflictRequestValidator());

        var first = await service.RecordConflictAsync(new CreateConflictRequest(
            WorkOrderId: workOrderId,
            DeviceId: "field-tablet-01",
            ClientPayloadJson: "{\"notes\":\"A\"}",
            ServerSnapshotJson: "{\"notes\":\"B\"}",
            ConflictReason: "Version drift v1 vs v2",
            DetectedAtUtc: now.AddMinutes(-45)));

        var second = await service.RecordConflictAsync(new CreateConflictRequest(
            WorkOrderId: workOrderId,
            DeviceId: "field-tablet-02",
            ClientPayloadJson: "{\"notes\":\"C\"}",
            ServerSnapshotJson: "{\"notes\":\"B\"}",
            ConflictReason: "Version drift v1 vs v3",
            DetectedAtUtc: now.AddMinutes(-15)));

        var resolved = await service.ResolveConflictAsync(
            second.Id,
            new ResolveConflictRequest(
                Strategy: ConflictResolutionStrategy.MergeNotes,
                ResolvedBy: "supervisor@fieldsync.local",
                ResolutionNotes: "Merged shift notes"));

        resolved.Status.Should().Be(SyncConflictStatus.ResolvedMerged);

        var summary = await service.GetSummaryAsync();
        summary.TotalCount.Should().Be(2);
        summary.PendingCount.Should().Be(1);
        summary.ResolvedMergedCount.Should().Be(1);
        summary.ResolvedKeepServerCount.Should().Be(0);
        summary.ResolvedKeepClientCount.Should().Be(0);
        summary.OldestPendingDetectedAtUtc.Should().Be(first.DetectedAtUtc);
        summary.OldestPendingAgeMinutes.Should().Be(45.0);
    }

    [Fact]
    public async Task SyncConflictService_RecordWithInvalidJson_ThrowsValidationException()
    {
        var clock = new FakeClock(DateTime.UtcNow);
        var repo = new InMemoryConflictRepository();
        var workOrderId = Guid.NewGuid();
        repo.ExistingWorkOrderIds.Add(workOrderId);

        var service = new SyncConflictService(
            repo,
            clock,
            new CreateConflictRequestValidator(),
            new ResolveConflictRequestValidator());

        var act = () => service.RecordConflictAsync(new CreateConflictRequest(
            WorkOrderId: workOrderId,
            DeviceId: "field-tablet-01",
            ClientPayloadJson: "not-json",
            ServerSnapshotJson: "{}",
            ConflictReason: "Malformed payload"));

        await act.Should().ThrowAsync<ValidationException>();
    }
}
