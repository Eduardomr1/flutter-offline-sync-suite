using FieldSync.Application.Contracts;
using FieldSync.Application.Services;
using FieldSync.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace FieldSync.Api.Controllers;

[ApiController]
[Route("api/v1/conflicts")]
[Produces("application/json")]
public sealed class ConflictsController : ControllerBase
{
    private readonly ISyncConflictService _conflictService;

    public ConflictsController(ISyncConflictService conflictService)
    {
        _conflictService = conflictService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<SyncConflictDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SyncConflictDto>>> ListAsync(
        [FromQuery] SyncConflictStatus? status = null,
        CancellationToken ct = default)
    {
        var conflicts = await _conflictService.ListAsync(status, ct);
        return Ok(conflicts);
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(ConflictSummaryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ConflictSummaryDto>> GetSummaryAsync(CancellationToken ct = default)
    {
        var summary = await _conflictService.GetSummaryAsync(ct);
        return Ok(summary);
    }

    [HttpPost]
    [ProducesResponseType(typeof(SyncConflictDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SyncConflictDto>> RecordAsync(
        [FromBody] CreateConflictRequest request,
        CancellationToken ct = default)
    {
        var created = await _conflictService.RecordConflictAsync(request, ct);
        return Created($"/api/v1/conflicts/{created.Id}", created);
    }

    [HttpPost("{id:guid}/resolve")]
    [ProducesResponseType(typeof(SyncConflictDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SyncConflictDto>> ResolveAsync(
        [FromRoute] Guid id,
        [FromBody] ResolveConflictRequest request,
        CancellationToken ct = default)
    {
        var resolved = await _conflictService.ResolveConflictAsync(id, request, ct);
        return Ok(resolved);
    }
}
