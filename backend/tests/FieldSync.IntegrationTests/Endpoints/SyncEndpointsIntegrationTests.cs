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

public sealed class SyncEndpointsIntegrationTests : IClassFixture<FieldSyncWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _client;

    public SyncEndpointsIntegrationTests(FieldSyncWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task HealthEndpoint_ReturnsHealthyStatus()
    {
        var response = await _client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Be("Healthy");
    }

    [Fact]
    public async Task SyncPushAndRetry_EnforcesIdempotencyAndLogsDeviceAudit()
    {
        var entityId = Guid.NewGuid();
        var deviceId = $"device-idem-{Guid.NewGuid():N}";
        var mutationId = $"mut-{Guid.NewGuid():N}";

        var payload = new SyncPushRequest(
            DeviceId: deviceId,
            Mutations:
            [
                new SyncMutationItemDto(
                    ClientMutationId: mutationId,
                    EntityId: entityId,
                    Operation: SyncOperationType.Create,
                    BaseVersion: 0,
                    OrderCode: $"WO-{Guid.NewGuid():N}"[..14].ToUpperInvariant(),
                    CustomerName: "Canyon Fiber Network",
                    SiteAddress: "410 Relay Tower Rd",
                    TechnicianName: "Maya Patel",
                    Status: WorkOrderStatus.Assigned,
                    Priority: WorkOrderPriority.High,
                    Notes: "Offline fiber splice work order",
                    ChecklistJson: "[{\"label\":\"OTDR check\",\"completed\":false}]",
                    Latitude: 34.052235m,
                    Longitude: -118.243683m)
            ]);

        var firstHttp = await _client.PostAsJsonAsync("/api/v1/sync/push", payload, JsonOptions);
        firstHttp.StatusCode.Should().Be(HttpStatusCode.OK);
        var first = await firstHttp.Content.ReadFromJsonAsync<SyncPushResponse>(JsonOptions);
        first.Should().NotBeNull();
        first!.AppliedCount.Should().Be(1);
        first.DuplicateIgnoredCount.Should().Be(0);
        first.Results[0].Outcome.Should().Be(SyncMutationOutcome.Applied);
        first.Results[0].ServerVersion.Should().Be(1);

        var retryHttp = await _client.PostAsJsonAsync("/api/v1/sync/push", payload, JsonOptions);
        retryHttp.StatusCode.Should().Be(HttpStatusCode.OK);
        var retry = await retryHttp.Content.ReadFromJsonAsync<SyncPushResponse>(JsonOptions);
        retry.Should().NotBeNull();
        retry!.AppliedCount.Should().Be(0);
        retry.DuplicateIgnoredCount.Should().Be(1);
        retry.Results[0].Outcome.Should().Be(SyncMutationOutcome.DuplicateIgnored);
        retry.Results[0].ServerState.Should().NotBeNull();
        retry.Results[0].ServerState!.Version.Should().Be(1);

        var audit = await _client.GetFromJsonAsync<List<SyncAuditEntryDto>>(
            $"/api/v1/sync/audit?deviceId={Uri.EscapeDataString(deviceId)}",
            JsonOptions);
        audit.Should().NotBeNull();
        audit!.Should().ContainSingle(a => a.ClientMutationId == mutationId && a.Outcome == SyncMutationOutcome.Applied);

        var summary = await _client.GetFromJsonAsync<DeviceSyncSummaryDto>(
            $"/api/v1/sync/summary/{Uri.EscapeDataString(deviceId)}",
            JsonOptions);
        summary.Should().NotBeNull();
        summary!.TotalMutations.Should().Be(1);
        summary.AppliedCount.Should().Be(1);
    }

    [Fact]
    public async Task SyncPush_WhenStaleVersionConflicts_ReturnsServerStateAndConflictDetails()
    {
        var entityId = Guid.NewGuid();
        var orderCode = $"WO-{Guid.NewGuid():N}"[..14].ToUpperInvariant();

        await _client.PostAsJsonAsync("/api/v1/sync/push", new SyncPushRequest(
            DeviceId: "tablet-alpha",
            Mutations:
            [
                new SyncMutationItemDto(
                    ClientMutationId: $"mut-c-{Guid.NewGuid():N}",
                    EntityId: entityId,
                    Operation: SyncOperationType.Create,
                    BaseVersion: 0,
                    OrderCode: orderCode,
                    CustomerName: "Desert Solar Co",
                    SiteAddress: "77 Array Ln",
                    TechnicianName: "Liam Brooks",
                    Notes: "Initial dispatch")
            ]), JsonOptions);

        // Tablet Alpha updates to v2
        var updateResp = await _client.PostAsJsonAsync("/api/v1/sync/push", new SyncPushRequest(
            DeviceId: "tablet-alpha",
            Mutations:
            [
                new SyncMutationItemDto(
                    ClientMutationId: $"mut-u1-{Guid.NewGuid():N}",
                    EntityId: entityId,
                    Operation: SyncOperationType.Update,
                    BaseVersion: 1,
                    OrderCode: orderCode,
                    CustomerName: "Desert Solar Co",
                    SiteAddress: "77 Array Ln",
                    TechnicianName: "Liam Brooks",
                    Status: WorkOrderStatus.InProgress,
                    Priority: WorkOrderPriority.Critical,
                    Notes: "Alpha started inverter swap")
            ]), JsonOptions);
        updateResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Tablet Beta pushes offline conflict based on v1 with MergeNotes
        var conflictHttp = await _client.PostAsJsonAsync("/api/v1/sync/push", new SyncPushRequest(
            DeviceId: "tablet-beta",
            DefaultConflictStrategy: ConflictResolutionStrategy.MergeNotes,
            Mutations:
            [
                new SyncMutationItemDto(
                    ClientMutationId: $"mut-u2-{Guid.NewGuid():N}",
                    EntityId: entityId,
                    Operation: SyncOperationType.Update,
                    BaseVersion: 1,
                    OrderCode: orderCode,
                    CustomerName: "Desert Solar Co",
                    SiteAddress: "77 Array Ln",
                    TechnicianName: "Noah Diaz",
                    Status: WorkOrderStatus.Assigned,
                    Priority: WorkOrderPriority.Low,
                    Notes: "Beta inspected battery bank offline")
            ]), JsonOptions);

        conflictHttp.StatusCode.Should().Be(HttpStatusCode.OK);
        var conflictPush = await conflictHttp.Content.ReadFromJsonAsync<SyncPushResponse>(JsonOptions);
        conflictPush.Should().NotBeNull();
        conflictPush!.ConflictResolvedCount.Should().Be(1);
        var result = conflictPush.Results.Single();
        result.Outcome.Should().Be(SyncMutationOutcome.ConflictResolved);
        result.ServerVersion.Should().Be(3);
        result.Conflict.Should().NotBeNull();
        result.Conflict!.Strategy.Should().Be(ConflictResolutionStrategy.MergeNotes);
        result.ServerState!.Notes.Should().Contain("Alpha started inverter swap");
        result.ServerState.Notes.Should().Contain("Beta inspected battery bank offline");
    }

    [Fact]
    public async Task SyncPull_ReturnsDeltaChangesIncludingSoftDeletedTombstones()
    {
        var orderId = Guid.NewGuid();
        var orderCode = $"WO-{Guid.NewGuid():N}"[..14].ToUpperInvariant();

        var createResp = await _client.PostAsJsonAsync("/api/v1/sync/push", new SyncPushRequest(
            DeviceId: "device-tombstone",
            Mutations:
            [
                new SyncMutationItemDto(
                    ClientMutationId: $"mut-t1-{Guid.NewGuid():N}",
                    EntityId: orderId,
                    Operation: SyncOperationType.Create,
                    BaseVersion: 0,
                    OrderCode: orderCode,
                    CustomerName: "Valley Telecom",
                    SiteAddress: "900 Tower Peak",
                    TechnicianName: "Hana Sato")
            ]), JsonOptions);
        var createPush = await createResp.Content.ReadFromJsonAsync<SyncPushResponse>(JsonOptions);
        var cursorBeforeDelete = createPush!.ServerTimestampUtc.AddMilliseconds(5);

        await Task.Delay(25);

        var deleteResp = await _client.PostAsJsonAsync("/api/v1/sync/push", new SyncPushRequest(
            DeviceId: "device-tombstone",
            Mutations:
            [
                new SyncMutationItemDto(
                    ClientMutationId: $"mut-t2-{Guid.NewGuid():N}",
                    EntityId: orderId,
                    Operation: SyncOperationType.Delete,
                    BaseVersion: 1,
                    OrderCode: null,
                    CustomerName: null,
                    SiteAddress: null,
                    TechnicianName: null)
            ]), JsonOptions);
        deleteResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var pull = await _client.GetFromJsonAsync<SyncPullResponse>(
            $"/api/v1/sync/pull?sinceUtc={Uri.EscapeDataString(cursorBeforeDelete.ToString("O"))}&limit=100",
            JsonOptions);

        pull.Should().NotBeNull();
        pull!.Changes.Should().Contain(o => o.Id == orderId && o.IsDeleted && o.DeletedAtUtc != null && o.Version == 2);
    }

    [Fact]
    public async Task DirectWorkOrderCrudAndProblemDetails_ReturnStrictRfc7807Responses()
    {
        // 1. Create valid order
        var code = $"WO-{Guid.NewGuid():N}"[..14].ToUpperInvariant();
        var createHttp = await _client.PostAsJsonAsync("/api/v1/orders", new CreateWorkOrderRequest(
            OrderCode: code,
            CustomerName: "Summit Hydro",
            SiteAddress: "12 Dam Access Rd",
            TechnicianName: "Victor Alvarez",
            Priority: WorkOrderPriority.High), JsonOptions);

        createHttp.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createHttp.Content.ReadFromJsonAsync<FieldWorkOrderDto>(JsonOptions);
        created.Should().NotBeNull();
        created!.Version.Should().Be(1);

        // 2. Update with matching version succeeds
        var updateHttp = await _client.PutAsJsonAsync($"/api/v1/orders/{created.Id}", new UpdateWorkOrderRequest(
            CustomerName: "Summit Hydro",
            SiteAddress: "12 Dam Access Rd",
            TechnicianName: "Victor Alvarez",
            Status: WorkOrderStatus.InProgress,
            Priority: WorkOrderPriority.Critical,
            Notes: "Turbine pressure checked",
            ChecklistJson: "[{\"step\":\"pressure\",\"done\":true}]",
            Latitude: 39.739235m,
            Longitude: -104.990250m,
            ExpectedVersion: 1), JsonOptions);
        updateHttp.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateHttp.Content.ReadFromJsonAsync<FieldWorkOrderDto>(JsonOptions);
        updated!.Version.Should().Be(2);

        // 3. Stale ExpectedVersion returns 409 Conflict with application/problem+json
        var conflictHttp = await _client.PutAsJsonAsync($"/api/v1/orders/{created.Id}", new UpdateWorkOrderRequest(
            CustomerName: "Summit Hydro",
            SiteAddress: "12 Dam Access Rd",
            TechnicianName: "Victor Alvarez",
            Status: WorkOrderStatus.Completed,
            Priority: WorkOrderPriority.Medium,
            Notes: "Stale update",
            ChecklistJson: "[]",
            Latitude: null,
            Longitude: null,
            ExpectedVersion: 1), JsonOptions);

        conflictHttp.StatusCode.Should().Be(HttpStatusCode.Conflict);
        conflictHttp.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var conflictProblem = await conflictHttp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        conflictProblem!.Status.Should().Be(409);

        // 4. Invalid sync push returns 400 Bad Request with application/problem+json
        var invalidHttp = await _client.PostAsJsonAsync("/api/v1/sync/push", new SyncPushRequest(
            DeviceId: "",
            Mutations: []), JsonOptions);

        invalidHttp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        invalidHttp.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        // 5. Missing order returns 404 Not Found with application/problem+json
        var notFoundHttp = await _client.GetAsync($"/api/v1/orders/{Guid.NewGuid()}");
        notFoundHttp.StatusCode.Should().Be(HttpStatusCode.NotFound);
        notFoundHttp.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }
}
