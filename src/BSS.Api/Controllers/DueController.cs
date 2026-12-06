using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BSS.Api.Controllers;

[ApiController]
[Route("api/due")]
[Authorize]
public class DueController : ControllerBase
{
    private readonly IDueAlertService _dueAlerts;
    private readonly IDueListReportService _dueReports;
    private readonly ISettingsService _settings;

    public DueController(
        IDueAlertService dueAlerts,
        IDueListReportService dueReports,
        ISettingsService settings)
    {
        _dueAlerts = dueAlerts;
        _dueReports = dueReports;
        _settings = settings;
    }

    [HttpGet("preview")]
    public async Task<ActionResult<DueListReportDto>> PreviewByTier([FromQuery] DueTier tier = DueTier.All, CancellationToken ct = default)
        => Ok(await _dueAlerts.PreviewDueListByTierAsync(tier, ct));

    [HttpGet("report")]
    public async Task<ActionResult<DueListReportDto>> GetFullReport(CancellationToken ct)
        => Ok(await _dueReports.GenerateReportAsync(ct));

    [HttpGet("report/csv")]
    public async Task<IActionResult> DownloadCsv(CancellationToken ct)
    {
        var bytes = await _dueReports.ExportCsvAsync(ct);
        var fileName = await _settings.GetSettingValueAsync("DueList:CsvFileName", "DueList.csv", ct);
        return File(bytes, "text/csv", fileName);
    }

    [HttpPost("alerts/run")]
    public async Task<ActionResult<DueAlertDispatchResult>> RunDueAlerts([FromBody] DueAlertDispatchRequest request, CancellationToken ct)
        => Ok(await _dueAlerts.RunDueAlertAsync(request, "ManualAPI", ct));

    [HttpPost("report/send")]
    public async Task<ActionResult<DueListDispatchResult>> SendDueReport([FromQuery] bool force = false, CancellationToken ct = default)
        => Ok(await _dueReports.RunAndEmailReportAsync(force, "ManualAPI", ct));

    [HttpGet("history")]
    public async Task<ActionResult<PagedResult<DueSmsHistoryDto>>> GetHistory(
        [FromQuery] DateTime? date,
        [FromQuery] bool? onlyErrors,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
        => Ok(await _dueAlerts.GetDueSmsHistoryAsync(date, onlyErrors, search, page, pageSize, ct));
}
