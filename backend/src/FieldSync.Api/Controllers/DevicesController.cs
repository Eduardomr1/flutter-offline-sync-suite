using FieldSync.Application.Contracts;
using FieldSync.Application.Services;
using FieldSync.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace FieldSync.Api.Controllers;

[ApiController]
[Route("api/v1/devices")]
[Produces("application/json")]
public sealed class DevicesController : ControllerBase
{
    private readonly IDeviceProfileService _deviceProfileService;

    public DevicesController(IDeviceProfileService deviceProfileService)
    {
        _deviceProfileService = deviceProfileService;
    }

    [HttpPost("heartbeat")]
    [ProducesResponseType(typeof(DeviceSyncProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DeviceSyncProfileDto>> RecordHeartbeatAsync(
        [FromBody] DeviceHeartbeatRequest request,
        CancellationToken ct = default)
    {
        var profile = await _deviceProfileService.RecordHeartbeatAsync(request, ct);
        return Ok(profile);
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<DeviceSyncProfileDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DeviceSyncProfileDto>>> ListFleetAsync(
        [FromQuery] DevicePlatform? platform = null,
        CancellationToken ct = default)
    {
        var profiles = await _deviceProfileService.ListFleetAsync(platform, ct);
        return Ok(profiles);
    }
}
