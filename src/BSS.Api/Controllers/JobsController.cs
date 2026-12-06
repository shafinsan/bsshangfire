using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BSS.Api.Controllers;

[ApiController]
[Route("api/jobs")]
[Authorize]
public class JobsController : ControllerBase
{
    private readonly IOutboxRepository _outboxRepo;
    private readonly IOutboxProcessorService _outboxService;
    private readonly IJobSchedulerSync _schedulerSync;

    public JobsController(
        IOutboxRepository outboxRepo,
        IOutboxProcessorService outboxService,
        IJobSchedulerSync schedulerSync)
    {
        _outboxRepo = outboxRepo;
        _outboxService = outboxService;
        _schedulerSync = schedulerSync;
    }

    [HttpGet("executions")]
    public async Task<ActionResult<PagedResult<JobExecutionDto>>> GetExecutions(
        [FromQuery] string? jobKey,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
        => Ok(await _outboxRepo.GetJobExecutionsAsync(jobKey, page, pageSize, ct));

    [HttpPost("{jobKey}/trigger")]
    public async Task<IActionResult> TriggerNow(string jobKey, CancellationToken ct)
    {
        var hangfireJobId = await _schedulerSync.TriggerJobNowAsync(jobKey, ct);
        return Ok(new { jobKey, hangfireJobId });
    }

    [HttpGet("outbox")]
    public async Task<ActionResult<PagedResult<OutboxItemDto>>> GetOutbox(
        [FromQuery] OutboxStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
        => Ok(await _outboxService.GetOutboxItemsAsync(status, page, pageSize, ct));

    [HttpPost("outbox/{outboxId:long}/retry")]
    public async Task<IActionResult> RetryOutbox(long outboxId, CancellationToken ct)
        => Ok(new { retried = await _outboxService.RetryOutboxItemAsync(outboxId, ct) });

    [HttpPost("outbox/process")]
    public async Task<IActionResult> ProcessOutboxNow(CancellationToken ct)
        => Ok(new { processed = await _outboxService.ProcessPendingBatchAsync(ct) });
}
