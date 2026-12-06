using BSS.Api.Security;
using BSS.Api.Services;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BSS.Api.Controllers;

[ApiController]
[Route("api/attendance")]
public class AttendanceController : ControllerBase
{
    private readonly IAttendanceIngestionService _ingestion;
    private readonly IAttendanceReconciliationService _reconciler;
    private readonly PunchIngestionChannel _channel;

    public AttendanceController(
        IAttendanceIngestionService ingestion,
        IAttendanceReconciliationService reconciler,
        PunchIngestionChannel channel)
    {
        _ingestion = ingestion;
        _reconciler = reconciler;
        _channel = channel;
    }

    [HttpPost("ingest-batch")]
    [Authorize(Policy = AgentApiKeyAuthHandler.PolicyName)]
    [EnableRateLimiting("device-ingest")]
    public async Task<ActionResult<PunchBatchResponse>> IngestBatch([FromBody] PunchBatchRequest request, CancellationToken ct)
    {
        if (request?.Punches == null || request.Punches.Count == 0)
            return BadRequest(new { message = "At least one punch is required." });

        return Ok(await _ingestion.IngestBatchAsync(request, ct));
    }

    [HttpPost("ingest-queued")]
    [Authorize(Policy = AgentApiKeyAuthHandler.PolicyName)]
    [EnableRateLimiting("device-ingest")]
    public async Task<IActionResult> IngestQueued([FromBody] PunchBatchRequest request, CancellationToken ct)
    {
        if (request?.Punches == null || request.Punches.Count == 0)
            return BadRequest(new { message = "At least one punch is required." });

        foreach (var punch in request.Punches)
            await _channel.EnqueueAsync(punch, ct);

        return Accepted(new { queued = request.Punches.Count });
    }

    [HttpGet("raw")]
    [Authorize]
    public async Task<ActionResult<PagedResult<RawPunchDto>>> GetRaw(
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] int? enrollmentNumber,
        [FromQuery] bool? syncStatus,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
        => Ok(await _ingestion.GetRawPunchesAsync(fromDate, toDate, enrollmentNumber, syncStatus, page, pageSize, ct));

    [HttpGet("employees")]
    [Authorize]
    public async Task<ActionResult<PagedResult<EmployeeAttendanceDto>>> GetEmployees(
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
        => Ok(await _ingestion.GetEmployeeAttendanceAsync(fromDate, toDate, search, page, pageSize, ct));

    [HttpPost("reconcile")]
    [Authorize]
    public async Task<ActionResult<ReconciliationResult>> Reconcile([FromBody] ReconciliationRequest request, CancellationToken ct)
        => Ok(await _reconciler.ReconcileAsync(request, "ManualAPI", ct));
}
