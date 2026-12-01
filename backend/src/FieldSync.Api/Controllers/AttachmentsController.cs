using FieldSync.Application.Contracts;
using FieldSync.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FieldSync.Api.Controllers;

[ApiController]
[Route("api/v1/attachments")]
[Produces("application/json")]
public sealed class AttachmentsController : ControllerBase
{
    private readonly IAttachmentService _attachmentService;

    public AttachmentsController(IAttachmentService attachmentService)
    {
        _attachmentService = attachmentService;
    }

    [HttpPost("register")]
    [ProducesResponseType(typeof(OrderAttachmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(OrderAttachmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrderAttachmentDto>> RegisterAsync(
        [FromBody] RegisterAttachmentRequest request,
        CancellationToken ct = default)
    {
        var result = await _attachmentService.RegisterAsync(request, ct);
        if (result.Created)
        {
            return Created(
                $"/api/v1/attachments/order/{result.Attachment.WorkOrderId}",
                result.Attachment);
        }

        return Ok(result.Attachment);
    }

    [HttpGet("order/{workOrderId:guid}")]
    [ProducesResponseType(typeof(IReadOnlyList<OrderAttachmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<OrderAttachmentDto>>> GetByOrderAsync(
        [FromRoute] Guid workOrderId,
        CancellationToken ct = default)
    {
        var items = await _attachmentService.GetByWorkOrderIdAsync(workOrderId, ct);
        return Ok(items);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAsync(
        [FromRoute] Guid id,
        CancellationToken ct = default)
    {
        await _attachmentService.DeleteAsync(id, ct);
        return NoContent();
    }
}
