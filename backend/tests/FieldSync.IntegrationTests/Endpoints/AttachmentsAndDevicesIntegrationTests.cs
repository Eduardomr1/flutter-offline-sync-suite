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

public sealed class AttachmentsAndDevicesIntegrationTests : IClassFixture<FieldSyncWebApplicationFactory>
{
    private const string ValidSha256 = "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _client;

    public AttachmentsAndDevicesIntegrationTests(FieldSyncWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Attachments_IdempotentRegister_List_Delete_And_ValidationProblemDetails()
    {
        // Create parent work order
        var createOrderResp = await _client.PostAsJsonAsync("/api/v1/orders", new CreateWorkOrderRequest(
            OrderCode: $"WO-ATT-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            CustomerName: "Pacific Substation",
            SiteAddress: "500 Grid Ave",
            TechnicianName: "Elena Cruz",
            Priority: WorkOrderPriority.High), JsonOptions);
        createOrderResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var order = await createOrderResp.Content.ReadFromJsonAsync<FieldWorkOrderDto>(JsonOptions);

        var clientAttachmentId = $"att-idem-{Guid.NewGuid():N}";
        var req = new RegisterAttachmentRequest(
            WorkOrderId: order!.Id,
            ClientAttachmentId: clientAttachmentId,
            FileName: "breaker_inspection.jpg",
            ContentType: "image/jpeg",
            SizeBytes: 512_000,
            Sha256Checksum: ValidSha256,
            StorageUri: "https://storage.fieldsync.local/attachments/breaker_inspection.jpg",
            DeviceId: "android-unit-77",
            CapturedAtUtc: DateTime.UtcNow.AddMinutes(-3));

        // 1. First registration returns 201 Created
        var firstResp = await _client.PostAsJsonAsync("/api/v1/attachments/register", req, JsonOptions);
        firstResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await firstResp.Content.ReadFromJsonAsync<OrderAttachmentDto>(JsonOptions);
        created!.ClientAttachmentId.Should().Be(clientAttachmentId);

        // 2. Duplicate retry returns 200 OK with the exact same attachment ID
        var retryResp = await _client.PostAsJsonAsync("/api/v1/attachments/register", req, JsonOptions);
        retryResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var retried = await retryResp.Content.ReadFromJsonAsync<OrderAttachmentDto>(JsonOptions);
        retried!.Id.Should().Be(created.Id);

        // 3. List attachments for order returns exactly 1 record
        var list = await _client.GetFromJsonAsync<List<OrderAttachmentDto>>($"/api/v1/attachments/order/{order.Id}", JsonOptions);
        list.Should().ContainSingle(a => a.Id == created.Id);

        // 4. Invalid SHA-256 checksum returns strict RFC 7807 400 application/problem+json
        var badResp = await _client.PostAsJsonAsync("/api/v1/attachments/register", req with { ClientAttachmentId = "att-bad", Sha256Checksum = "invalid-sha" }, JsonOptions);
        badResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        badResp.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await badResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        problem!.Status.Should().Be(400);

        // 5. Delete attachment succeeds with 204
        var delResp = await _client.DeleteAsync($"/api/v1/attachments/{created.Id}");
        delResp.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Devices_HeartbeatUpsert_And_PlatformFilter_WorkEndToEnd()
    {
        var deviceId = $"field-android-{Guid.NewGuid():N}"[..24];

        var beat1 = await _client.PostAsJsonAsync("/api/v1/devices/heartbeat", new DeviceHeartbeatRequest(
            DeviceId: deviceId,
            Platform: DevicePlatform.Android,
            AppVersion: "1.1.0",
            PendingOutboxCount: 4,
            TotalSyncedMutations: 15,
            BatteryPercent: 72), JsonOptions);
        beat1.StatusCode.Should().Be(HttpStatusCode.OK);
        var p1 = await beat1.Content.ReadFromJsonAsync<DeviceSyncProfileDto>(JsonOptions);
        p1!.PendingOutboxCount.Should().Be(4);

        // Second heartbeat upserts the same device profile
        var beat2 = await _client.PostAsJsonAsync("/api/v1/devices/heartbeat", new DeviceHeartbeatRequest(
            DeviceId: deviceId,
            Platform: DevicePlatform.Android,
            AppVersion: "1.1.1",
            PendingOutboxCount: 0,
            TotalSyncedMutations: 19,
            BatteryPercent: 68), JsonOptions);
        beat2.StatusCode.Should().Be(HttpStatusCode.OK);
        var p2 = await beat2.Content.ReadFromJsonAsync<DeviceSyncProfileDto>(JsonOptions);
        p2!.AppVersion.Should().Be("1.1.1");
        p2.TotalSyncedMutations.Should().Be(19);

        var fleet = await _client.GetFromJsonAsync<List<DeviceSyncProfileDto>>("/api/v1/devices?platform=Android", JsonOptions);
        fleet.Should().ContainSingle(d => d.DeviceId == deviceId && d.PendingOutboxCount == 0);
    }
}
