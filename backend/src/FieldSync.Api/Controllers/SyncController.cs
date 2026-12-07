using FieldSync.Api.Observability;
using FieldSync.Application.Contracts;
using FieldSync.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FieldSync.Api.Controllers;

[ApiController]
[Route("api/v1/sync")]
[Produces("application/json")]
public sealed class SyncController : ControllerBase
{
    private readonly ISyncService _syncService;
    private readonly FieldSyncMetrics _metrics;

    public SyncController(ISyncService syncService, FieldSyncMetrics metrics)
    {
        _syncService = syncService;
        _metrics = metrics;
    }

    [HttpPost("push")]
    [ProducesResponseType(typeof(SyncPushResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SyncPushResponse>> PushAsync(
        [FromBody] SyncPushRequest request,
        CancellationToken ct)
    {
        var response = await _syncService.PushAsync(request, ct);
        _metrics.RecordPushBatch(
            response.AppliedCount,
            response.DuplicateIgnoredCount,
            response.ConflictResolvedCount);
        return Ok(response);
    }

    [HttpGet("pull")]
    [ProducesResponseType(typeof(SyncPullResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<SyncPullResponse>> PullAsync(
        [FromQuery] DateTime? sinceUtc,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
    {
        var response = await _syncService.PullAsync(sinceUtc, limit, ct);
        _metrics.RecordPull(response.Changes.Count);
        return Ok(response);
    }

    [HttpGet("audit")]
    [ProducesResponseType(typeof(IReadOnlyList<SyncAuditEntryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SyncAuditEntryDto>>> GetAuditAsync(
        [FromQuery] string? deviceId,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
    {
        var entries = await _syncService.GetAuditAsync(deviceId, limit, ct);
        return Ok(entries);
    }

    [HttpGet("summary/{deviceId}")]
    [ProducesResponseType(typeof(DeviceSyncSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DeviceSyncSummaryDto>> GetDeviceSummaryAsync(
        [FromRoute] string deviceId,
        CancellationToken ct = default)
    {
        var summary = await _syncService.GetDeviceSummaryAsync(deviceId, ct);
        return Ok(summary);
    }
}
