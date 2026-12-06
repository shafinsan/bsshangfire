using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BSS.Api.Controllers;

[ApiController]
[Route("api/settings")]
[Authorize]
public class SettingsController : ControllerBase
{
    private readonly ISettingsService _settings;
    private readonly IJobSchedulerSync _schedulerSync;
    private readonly INotificationTestService _testNotifications;

    public SettingsController(
        ISettingsService settings,
        IJobSchedulerSync schedulerSync,
        INotificationTestService testNotifications)
    {
        _settings = settings;
        _schedulerSync = schedulerSync;
        _testNotifications = testNotifications;
    }

    private string Actor => User.Identity?.Name ?? "admin";

    [HttpGet("system")]
    public async Task<ActionResult<IReadOnlyList<SystemSettingDto>>> GetSystemSettings(CancellationToken ct)
        => Ok(await _settings.GetSystemSettingsAsync(ct));

    [HttpPut("system")]
    public async Task<IActionResult> UpdateSystemSettings([FromBody] UpdateSystemSettingsRequest request, CancellationToken ct)
    {
        await _settings.UpdateSystemSettingsAsync(request, Actor, ct);
        return Ok(new { updated = request.Items.Count });
    }

    [HttpGet("services")]
    public async Task<ActionResult<IReadOnlyList<ServiceSettingDto>>> GetServices(CancellationToken ct)
        => Ok(await _settings.GetServiceSettingsAsync(ct));

    [HttpPatch("services/{serviceId:int}")]
    public async Task<IActionResult> ToggleService(int serviceId, [FromQuery] bool enabled, CancellationToken ct)
    {
        var ok = await _settings.ToggleServiceStatusAsync(serviceId, enabled, Actor, ct);
        return ok ? Ok(new { serviceId, enabled }) : NotFound();
    }

    [HttpGet("emails")]
    public async Task<ActionResult<IReadOnlyList<EmailSettingDto>>> GetEmails(CancellationToken ct)
        => Ok(await _settings.GetEmailSettingsAsync(ct));

    [HttpPost("emails")]
    public async Task<ActionResult<EmailSettingDto>> CreateEmail([FromBody] UpdateEmailSettingRequest request, CancellationToken ct)
        => Ok(await _settings.UpsertEmailSettingAsync(null, request, Actor, ct));

    [HttpPut("emails/{emailId:int}")]
    public async Task<ActionResult<EmailSettingDto>> UpdateEmail(int emailId, [FromBody] UpdateEmailSettingRequest request, CancellationToken ct)
        => Ok(await _settings.UpsertEmailSettingAsync(emailId, request, Actor, ct));

    [HttpGet("schedules")]
    public async Task<ActionResult<IReadOnlyList<JobScheduleDto>>> GetSchedules(CancellationToken ct)
        => Ok(await _settings.GetJobSchedulesAsync(ct));

    [HttpPut("schedules/{jobKey}")]
    public async Task<ActionResult<JobScheduleDto>> UpdateSchedule(string jobKey, [FromBody] UpdateJobScheduleRequest request, CancellationToken ct)
    {
        if (!IsValidCron(request.CronExpression))
            return BadRequest(new { message = $"Invalid Cron expression: '{request.CronExpression}'." });

        var updated = await _settings.UpdateJobScheduleAsync(jobKey, request, Actor, ct);
        if (updated == null) return NotFound();

        await _schedulerSync.SyncAllRecurringJobsAsync(ct);
        return Ok(updated);
    }

    private static bool IsValidCron(string? expr)
    {
        if (string.IsNullOrWhiteSpace(expr)) return false;
        var fields = expr.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length is not (5 or 6)) return false;

        return fields.All(f => f.All(c => char.IsLetterOrDigit(c) || c is '*' or '/' or ',' or '-' or '?' or '#'));
    }

    [HttpGet("templates")]
    public async Task<ActionResult<IReadOnlyList<TemplateDto>>> GetTemplates([FromQuery] string? setShortName, CancellationToken ct)
        => Ok(await _settings.GetTemplatesAsync(setShortName, ct));

    [HttpPut("templates/{flexValueId:int}")]
    public async Task<IActionResult> UpdateTemplate(int flexValueId, [FromBody] UpdateTemplateRequest request, CancellationToken ct)
    {
        var ok = await _settings.UpdateTemplateAsync(flexValueId, request.TemplateText, Actor, ct);
        return ok ? Ok(new { flexValueId }) : NotFound();
    }

    [HttpGet("audit")]
    public async Task<ActionResult<PagedResult<AuditTrailDto>>> GetAudit([FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default)
        => Ok(await _settings.GetAuditTrailsAsync(page, pageSize, ct));

    [HttpPost("test-notifications")]
    public async Task<ActionResult<SingleTestNotificationResult>> SendSingleTest([FromBody] SendTestNotificationRequest request, CancellationToken ct)
    {
        var result = await _testNotifications.SendSingleTestAsync(request, Actor, ct);
        return string.IsNullOrWhiteSpace(result.ErrorMessage) ? Ok(result) : BadRequest(result);
    }
}
