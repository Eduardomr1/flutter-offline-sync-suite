using System.Net;
using FieldSync.IntegrationTests.Fixtures;
using FluentAssertions;

namespace FieldSync.IntegrationTests;

public sealed class ObservabilityMetricsIntegrationTests : IClassFixture<FieldSyncWebApplicationFactory>
{
    private readonly HttpClient _client;

    public ObservabilityMetricsIntegrationTests(FieldSyncWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task MetricsEndpoint_ReturnsPrometheusTextExposition()
    {
        // Trigger a sync pull so both ASP.NET Core and custom FieldSync.Sync meters emit samples.
        var pullResponse = await _client.GetAsync("/api/v1/sync/pull");
        pullResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var metricsResponse = await _client.GetAsync("/metrics");

        metricsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        metricsResponse.Content.Headers.ContentType?.MediaType.Should().Be("text/plain");

        var payload = await metricsResponse.Content.ReadAsStringAsync();
        payload.Should().NotBeNullOrWhiteSpace();
        payload.Should().Contain("# TYPE");
        payload.Should().Contain("fieldsync_sync_pull_requests");
    }
}
