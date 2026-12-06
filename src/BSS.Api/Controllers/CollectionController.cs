using BSS.Business.Services;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BSS.Api.Controllers;

[ApiController]
[Route("api/collections")]
[Authorize]
public class CollectionController : ControllerBase
{
    private readonly ICollectionReportService _collections;
    private readonly ISettingsService _settings;

    public CollectionController(ICollectionReportService collections, ISettingsService settings)
    {
        _collections = collections;
        _settings = settings;
    }

    [HttpGet("preview/daily")]
    public async Task<ActionResult<CollectionSummaryDto>> PreviewDaily([FromQuery] DateTime? date, CancellationToken ct)
    {
        var target = date ?? (await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct)).Date;
        return Ok(await _collections.PreviewDailyAsync(target, ct));
    }

    [HttpGet("preview/monthly")]
    public async Task<ActionResult<CollectionSummaryDto>> PreviewMonthly([FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
    {
        var now = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        return Ok(await _collections.PreviewMonthlyAsync(year ?? now.Year, month ?? now.Month, ct));
    }

    [HttpPost("run/daily")]
    public async Task<ActionResult<CollectionDispatchResult>> RunDaily([FromQuery] DateTime? date, [FromQuery] bool force = false, CancellationToken ct = default)
    {
        var target = date ?? (await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct)).Date;
        return Ok(await _collections.RunDailyAndNotifyAsync(target, force, "ManualAPI", ct));
    }

    [HttpPost("run/monthly")]
    public async Task<ActionResult<CollectionDispatchResult>> RunMonthly([FromQuery] int? year, [FromQuery] int? month, [FromQuery] bool force = false, CancellationToken ct = default)
    {
        var now = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        return Ok(await _collections.RunMonthlyAndNotifyAsync(year ?? now.Year, month ?? now.Month, force, "ManualAPI", ct));
    }
}
