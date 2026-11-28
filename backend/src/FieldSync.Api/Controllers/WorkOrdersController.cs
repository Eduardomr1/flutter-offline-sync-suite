using FieldSync.Application.Contracts;
using FieldSync.Application.Services;
using FieldSync.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace FieldSync.Api.Controllers;

[ApiController]
[Route("api/v1/orders")]
[Produces("application/json")]
public sealed class WorkOrdersController : ControllerBase
{
    private readonly IWorkOrderService _workOrderService;

    public WorkOrdersController(IWorkOrderService workOrderService)
    {
        _workOrderService = workOrderService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedWorkOrdersResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedWorkOrdersResponse>> ListAsync(
        [FromQuery] WorkOrderStatus? status = null,
        [FromQuery] bool includeDeleted = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var response = await _workOrderService.ListAsync(status, includeDeleted, page, pageSize, ct);
        return Ok(response);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(FieldWorkOrderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FieldWorkOrderDto>> GetById(
        [FromRoute] Guid id,
        CancellationToken ct = default)
    {
        var order = await _workOrderService.GetByIdAsync(id, ct);
        return Ok(order);
    }

    [HttpPost]
    [ProducesResponseType(typeof(FieldWorkOrderDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<FieldWorkOrderDto>> Create(
        [FromBody] CreateWorkOrderRequest request,
        CancellationToken ct = default)
    {
        var created = await _workOrderService.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(FieldWorkOrderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FieldWorkOrderDto>> UpdateAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateWorkOrderRequest request,
        CancellationToken ct = default)
    {
        var updated = await _workOrderService.UpdateAsync(id, request, ct);
        return Ok(updated);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(FieldWorkOrderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FieldWorkOrderDto>> SoftDeleteAsync(
        [FromRoute] Guid id,
        [FromQuery] long expectedVersion,
        CancellationToken ct = default)
    {
        var deleted = await _workOrderService.SoftDeleteAsync(id, expectedVersion, ct);
        return Ok(deleted);
    }
}
