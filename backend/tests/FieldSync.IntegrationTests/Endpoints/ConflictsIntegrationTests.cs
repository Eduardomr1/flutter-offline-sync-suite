using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FieldSync.Application.Contracts;
using FieldSync.Domain.Enums;
using FieldSync.IntegrationTests.Fixtures;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;

namespace FieldSync.IntegrationTests.Endpoints;

public sealed class ConflictsIntegrationTests : IClassFixture<FieldSyncWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _client;

    public ConflictsIntegrationTests(FieldSyncWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Conflicts_RecordListSummaryResolve_And_ProblemDetailsGuardrails()
    {
        // 1. Create parent work order
        var createOrderResp = await _client.PostAsJsonAsync("/api/v1/orders", new CreateWorkOrderRequest(
            OrderCode: $"WO-CNF-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            CustomerName: "Valley Grid Operations",
            SiteAddress: "900 Relay Road",
            TechnicianName: "Marco Silva",
            Priority: WorkOrderPriority.High), JsonOptions);
        createOrderResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var order = await createOrderResp.Content.ReadFromJsonAsync<FieldWorkOrderDto>(JsonOptions);

        // 2. Record a new sync conflict (201 Created)
        var recordResp = await _client.PostAsJsonAsync("/api/v1/conflicts", new CreateConflictRequest(
            WorkOrderId: order!.Id,
            DeviceId: "field-tablet-88",
            ClientPayloadJson: "{\"status\":\"Completed\",\"notes\":\"Completed offline\"}",
            ServerSnapshotJson: "{\"status\":\"InProgress\",\"notes\":\"Dispatch updated priority\"}",
            ConflictReason: "Optimistic version mismatch (baseVersion=1, serverVersion=2)",
            DetectedAtUtc: DateTime.UtcNow.AddMinutes(-20)), JsonOptions);

        recordResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await recordResp.Content.ReadFromJsonAsync<SyncConflictDto>(JsonOptions);
        created!.Status.Should().Be(SyncConflictStatus.Pending);
        created.WorkOrderId.Should().Be(order.Id);

        // 3. List pending conflicts includes the newly created record
        var pendingList = await _client.GetFromJsonAsync<List<SyncConflictDto>>(
            "/api/v1/conflicts?status=Pending", JsonOptions);
        pendingList.Should().Contain(c => c.Id == created.Id);

        // 4. Summary endpoint reflects pending count and oldest pending timestamp
        var summaryBefore = await _client.GetFromJsonAsync<ConflictSummaryDto>(
            "/api/v1/conflicts/summary", JsonOptions);
        summaryBefore!.PendingCount.Should().BeGreaterThanOrEqualTo(1);
        summaryBefore.OldestPendingDetectedAtUtc.Should().NotBeNull();
        summaryBefore.OldestPendingAgeMinutes.Should().BeGreaterThanOrEqualTo(0);

        // 5. Resolve conflict -> 200 OK with ResolvedMerged status
        var resolveResp = await _client.PostAsJsonAsync(
            $"/api/v1/conflicts/{created.Id}/resolve",
            new ResolveConflictRequest(
                Strategy: ConflictResolutionStrategy.MergeNotes,
                ResolvedBy: "ops.lead@fieldsync.local",
                ResolutionNotes: "Combined technician notes with dispatch update"),
            JsonOptions);

        resolveResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var resolved = await resolveResp.Content.ReadFromJsonAsync<SyncConflictDto>(JsonOptions);
        resolved!.Status.Should().Be(SyncConflictStatus.ResolvedMerged);
        resolved.ResolvedBy.Should().Be("ops.lead@fieldsync.local");
        resolved.ResolvedAtUtc.Should().NotBeNull();

        // 6. Resolving the same conflict a second time returns 409 Conflict RFC 7807
        var doubleResolveResp = await _client.PostAsJsonAsync(
            $"/api/v1/conflicts/{created.Id}/resolve",
            new ResolveConflictRequest(
                Strategy: ConflictResolutionStrategy.ServerWins,
                ResolvedBy: "ops.lead@fieldsync.local",
                ResolutionNotes: "Duplicate attempt"),
            JsonOptions);

        doubleResolveResp.StatusCode.Should().Be(HttpStatusCode.Conflict);
        doubleResolveResp.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var conflictProblem = await doubleResolveResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        conflictProblem!.Status.Should().Be(409);

        // 7. Resolving a non-existent conflict returns 404 Not Found RFC 7807
        var missingResp = await _client.PostAsJsonAsync(
            $"/api/v1/conflicts/{Guid.NewGuid()}/resolve",
            new ResolveConflictRequest(
                Strategy: ConflictResolutionStrategy.ServerWins,
                ResolvedBy: "ops.lead@fieldsync.local"),
            JsonOptions);

        missingResp.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missingResp.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        // 8. Invalid JSON payload returns 400 Bad Request RFC 7807
        var badPayloadResp = await _client.PostAsJsonAsync("/api/v1/conflicts", new CreateConflictRequest(
            WorkOrderId: order.Id,
            DeviceId: "field-tablet-88",
            ClientPayloadJson: "{invalid-json",
            ServerSnapshotJson: "{}",
            ConflictReason: "Malformed JSON test"), JsonOptions);

        badPayloadResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        badPayloadResp.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }
}
