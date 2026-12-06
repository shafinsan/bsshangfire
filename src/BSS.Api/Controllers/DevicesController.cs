using BSS.Api.Security;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BSS.Api.Controllers;

[ApiController]
[Route("api/devices")]
public class DevicesController : ControllerBase
{
    private readonly IDeviceManagementService _devices;

    public DevicesController(IDeviceManagementService devices)
    {
        _devices = devices;
    }

    [HttpGet]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<DeviceRuntimeConfigDto>>> GetAll([FromQuery] bool activeOnly = false, CancellationToken ct = default)
        => Ok(await _devices.GetDevicesWithRuntimeConfigAsync(activeOnly, ct));

    [HttpGet("agent-config")]
    [Authorize(Policy = AgentApiKeyAuthHandler.PolicyName)]
    public async Task<ActionResult<IReadOnlyList<DeviceRuntimeConfigDto>>> GetAgentConfig(CancellationToken ct)
        => Ok(await _devices.GetDevicesWithRuntimeConfigAsync(activeOnly: true, ct));

    [HttpPost]
    [Authorize]
    public async Task<ActionResult<DeviceRuntimeConfigDto>> Create([FromBody] UpsertDeviceRequest request, CancellationToken ct)
        => Ok(await _devices.UpsertDeviceAsync(null, request, User.Identity?.Name ?? "admin", ct));

    [HttpPut("{deviceId:int}")]
    [Authorize]
    public async Task<ActionResult<DeviceRuntimeConfigDto>> Update(int deviceId, [FromBody] UpsertDeviceRequest request, CancellationToken ct)
        => Ok(await _devices.UpsertDeviceAsync(deviceId, request, User.Identity?.Name ?? "admin", ct));

    [HttpPost("{deviceId:int}/mark-synced")]
    [Authorize(Policy = AgentApiKeyAuthHandler.PolicyName)]
    public async Task<IActionResult> MarkSynced(int deviceId, CancellationToken ct)
    {
        await _devices.MarkDeviceSyncedAsync(deviceId, ct);
        return Ok(new { deviceId, syncedAt = DateTime.UtcNow });
    }
}
