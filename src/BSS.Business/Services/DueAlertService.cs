using System.Text.Json;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;

namespace BSS.Business.Services;

public class DueAlertService : IDueAlertService
{
    private const string JobKey = "due-sms-alert";
    private const string ServiceShortName = "deusms";

    private readonly IDueRepository _dueRepo;
    private readonly ICollectionRepository _collectionRepo;
    private readonly ISettingsService _settings;
    private readonly ISettingsRepository _settingsRepo;
    private readonly IOutboxRepository _outboxRepo;
    private readonly ISmsNotificationService _smsService;
    private readonly ITemplateRenderer _renderer;

    public DueAlertService(
        IDueRepository dueRepo,
        ICollectionRepository collectionRepo,
        ISettingsService settings,
        ISettingsRepository settingsRepo,
        IOutboxRepository outboxRepo,
        ISmsNotificationService smsService,
        ITemplateRenderer renderer)
    {
        _dueRepo = dueRepo;
        _collectionRepo = collectionRepo;
        _settings = settings;
        _settingsRepo = settingsRepo;
        _outboxRepo = outboxRepo;
        _smsService = smsService;
        _renderer = renderer;
    }

    public async Task<DueListReportDto> PreviewDueListByTierAsync(DueTier tier, CancellationToken ct = default)
    {
        var session = await _dueRepo.GetActiveSessionAsync(ct);
        if (session == null)
            return new DueListReportDto(0, "No Active Session", DateTime.UtcNow, 0, 0m, [], []);

        IReadOnlyList<DueStudentRowDto> rows = tier == DueTier.SingleMonth
            ? await _dueRepo.ExecuteSingleMonthDueSpAsync(ct)
            : await _dueRepo.ExecuteAllMonthDueSpAsync(session.SessionId, ct);

        var filtered = tier switch
        {
            DueTier.SingleMonth => rows.Where(r => r.DueMonths == 1).ToList(),
            DueTier.TwoMonths => rows.Where(r => r.DueMonths == 2).ToList(),
            DueTier.MoreThanTwoMonths => rows.Where(r => r.DueMonths >= 3).ToList(),
            _ => rows.ToList()
        };

        var classSummaries = filtered
            .GroupBy(r => r.ClassName)
            .Select(g => new ClassWiseDueSummaryDto(g.Key, g.Count(), g.Sum(x => x.DueMonths), g.Sum(x => x.TotalDue)))
            .OrderBy(c => c.ClassName)
            .ToList();

        return new DueListReportDto(
            session.SessionId,
            session.SessionName,
            DateTime.UtcNow,
            filtered.Count,
            filtered.Sum(x => x.TotalDue),
            classSummaries,
            filtered);
    }

    public async Task<DueAlertDispatchResult> RunDueAlertAsync(DueAlertDispatchRequest request, string triggerSource = "Scheduler", CancellationToken ct = default)
    {
        var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        var today = nowLocal.Date;
        var dryRun = await _settings.GetBoolSettingAsync("Notifications:DryRunMode", true, ct);
        var execId = await _outboxRepo.StartJobExecutionAsync(new JobExecutionLog
        {
            JobKey = JobKey,
            IdempotencyKey = $"{JobKey}:{today:yyyy-MM-dd}:{(request.OverrideTier?.ToString() ?? "Auto")}",
            TriggerSource = triggerSource,
            Status = JobExecutionStatus.Running,
            StartedAt = DateTime.UtcNow
        }, ct);

        try
        {
            if (!await _settings.IsServiceActiveAsync(ServiceShortName, ct))
            {
                const string msg = "Service 'deusms' is inactive in BSS_SERVICE_SETTINGS.";
                await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.SkippedDisabled, 0, 0, 0, 0, msg, null, ct);
                await _settingsRepo.UpdateJobLastRunAsync(JobKey, "SkippedDisabled", msg, ct);
                return new DueAlertDispatchResult(false, "SkippedDisabled", msg, 0, 0, 0, 0, dryRun);
            }

            var activePeriod = await _dueRepo.GetActivePeriodAsync(ct);
            var expectedPeriod = nowLocal.ToString("MMM-yy").ToUpperInvariant();
            if (activePeriod == null || !string.Equals(activePeriod.PeriodName.Trim(), expectedPeriod, StringComparison.OrdinalIgnoreCase))
            {
                var msg = $"Active period mismatch. Expected '{expectedPeriod}', DB active period is '{activePeriod?.PeriodName ?? "None"}'.";
                await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.SkippedInactivePeriod, 0, 0, 0, 0, msg, null, ct);
                await _settingsRepo.UpdateJobLastRunAsync(JobKey, "SkippedInactivePeriod", msg, ct);
                return new DueAlertDispatchResult(false, "SkippedInactivePeriod", msg, 0, 0, 0, 0, dryRun);
            }

            var successMarker = await _settings.GetSettingValueAsync("DueAlert:SuccessMarker", "Success!", ct);
            if (request.RetryFailedOnly)
                return await RetryFailedOnlyAsync(execId, today, successMarker, dryRun, ct);

            var allTiersDays = ParseDays(await _settings.GetSettingValueAsync("DueAlert:TriggerDaysAllTiers", "11", ct));
            var singleFirstDays = ParseDays(await _settings.GetSettingValueAsync("DueAlert:TriggerDaysSingleFirst", "14", ct));
            var singleFollowDays = ParseDays(await _settings.GetSettingValueAsync("DueAlert:TriggerDaysSingleFollowup", "17,24", ct));
            var schedule = await _settingsRepo.GetJobScheduleAsync(JobKey, ct);

            var todayDay = nowLocal.Day;
            var lastDayOfMonth = new DateTime(today.Year, today.Month, 1).AddMonths(1).AddDays(-1);
            bool hasScheduleOverride = schedule != null && (!string.IsNullOrWhiteSpace(schedule.TriggerDaysCsv) || schedule.RunOnMonthEnd);
            bool matchesSchedule = false;
            if (hasScheduleOverride && schedule != null)
            {
                var scheduleDays = ParseDays(schedule.TriggerDaysCsv ?? string.Empty);
                matchesSchedule = scheduleDays.Contains(todayDay) || (schedule.RunOnMonthEnd && today == lastDayOfMonth);
            }

            bool isSingleFirst = request.OverrideTier == DueTier.SingleMonth ||
                                 (!request.OverrideTier.HasValue && singleFirstDays.Contains(todayDay) && (!hasScheduleOverride || matchesSchedule));
            bool isSingleFollow = !request.OverrideTier.HasValue && singleFollowDays.Contains(todayDay) && (!hasScheduleOverride || matchesSchedule);
            bool isAllTiersDay = request.OverrideTier == DueTier.All ||
                                 (!request.OverrideTier.HasValue && (
                                     (allTiersDays.Contains(todayDay) && (!hasScheduleOverride || matchesSchedule)) ||
                                     (matchesSchedule && !isSingleFirst && !isSingleFollow)));

            if (!isAllTiersDay && !isSingleFirst && !isSingleFollow && !request.OverrideTier.HasValue)
            {
                var skipMsg = $"Day {todayDay} is not configured in DueAlert trigger days.";
                await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.SkippedIdempotent, 0, 0, 0, 0, skipMsg, null, ct);
                await _settingsRepo.UpdateJobLastRunAsync(JobKey, "SkippedDay", skipMsg, ct);
                return new DueAlertDispatchResult(false, "SkippedDay", skipMsg, 0, 0, 0, 0, dryRun);
            }

            var flexSet = await _settings.GetSettingValueAsync("DueAlert:FlexValueSetShortName", "sma", ct);
            var templates = await _settingsRepo.GetTemplatesAsync(flexSet, ct);
            var kSingle1 = await _settings.GetSettingValueAsync("DueAlert:SingleMonthFirstFlexKey", "singlemonth1", ct);
            var kSingle2 = await _settings.GetSettingValueAsync("DueAlert:SingleMonthSecondFlexKey", "singlemonth2", ct);
            var kTwo = await _settings.GetSettingValueAsync("DueAlert:TwoMonthFlexKey", "studenttwomonth", ct);
            var kMoreTwo = await _settings.GetSettingValueAsync("DueAlert:MoreThanTwoMonthFlexKey", "stdmorethantwomonth", ct);

            int totalTargeted = 0, sentCount = 0, skippedCount = 0, failedCount = 0;

            if (isAllTiersDay)
            {
                var session = await _dueRepo.GetActiveSessionAsync(ct);
                if (session == null)
                {
                    const string noSess = "No active academic session found in BSS_SESSION.";
                    await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.Failed, 0, 0, 1, 0, null, noSess, ct);
                    return new DueAlertDispatchResult(false, "Failed", noSess, 0, 0, 0, 0, dryRun);
                }

                var allDue = await _dueRepo.ExecuteAllMonthDueSpAsync(session.SessionId, ct);

                await ProcessTierBatchAsync(allDue.Where(x => x.DueMonths == 1).ToList(), DueTier.SingleMonth, kSingle1, true, templates, today, todayDay, successMarker, request.ForceResendToday, dryRun, ct,
                    (t, s, sk, f) => { totalTargeted += t; sentCount += s; skippedCount += sk; failedCount += f; });

                await ProcessTierBatchAsync(allDue.Where(x => x.DueMonths == 2).ToList(), DueTier.TwoMonths, kTwo, false, templates, today, todayDay, successMarker, request.ForceResendToday, dryRun, ct,
                    (t, s, sk, f) => { totalTargeted += t; sentCount += s; skippedCount += sk; failedCount += f; });

                await ProcessTierBatchAsync(allDue.Where(x => x.DueMonths >= 3).ToList(), DueTier.MoreThanTwoMonths, kMoreTwo, false, templates, today, todayDay, successMarker, request.ForceResendToday, dryRun, ct,
                    (t, s, sk, f) => { totalTargeted += t; sentCount += s; skippedCount += sk; failedCount += f; });
            }
            else if (request.OverrideTier == DueTier.TwoMonths || request.OverrideTier == DueTier.MoreThanTwoMonths)
            {
                var session = await _dueRepo.GetActiveSessionAsync(ct);
                if (session != null)
                {
                    var allDue = await _dueRepo.ExecuteAllMonthDueSpAsync(session.SessionId, ct);
                    var tier = request.OverrideTier.Value;
                    var list = tier == DueTier.TwoMonths ? allDue.Where(x => x.DueMonths == 2).ToList() : allDue.Where(x => x.DueMonths >= 3).ToList();
                    var key = tier == DueTier.TwoMonths ? kTwo : kMoreTwo;
                    await ProcessTierBatchAsync(list, tier, key, false, templates, today, todayDay, successMarker, request.ForceResendToday, dryRun, ct,
                        (t, s, sk, f) => { totalTargeted += t; sentCount += s; skippedCount += sk; failedCount += f; });
                }
            }
            else
            {
                var singleDue = await _dueRepo.ExecuteSingleMonthDueSpAsync(ct);
                var flexKey = isSingleFollow ? kSingle2 : kSingle1;
                await ProcessTierBatchAsync(singleDue, DueTier.SingleMonth, flexKey, true, templates, today, todayDay, successMarker, request.ForceResendToday, dryRun, ct,
                    (t, s, sk, f) => { totalTargeted += t; sentCount += s; skippedCount += sk; failedCount += f; });
            }

            var finalStatus = failedCount > 0 && sentCount > 0 ? JobExecutionStatus.PartialSuccess :
                              failedCount > 0 && sentCount == 0 ? JobExecutionStatus.Failed : JobExecutionStatus.Succeeded;

            var summary = $"DueAlert: Targeted={totalTargeted}, Sent={sentCount}, SkippedAlreadySent={skippedCount}, Failed={failedCount}, DryRun={dryRun}";
            await _outboxRepo.CompleteJobExecutionAsync(execId, finalStatus, totalTargeted, sentCount, failedCount, skippedCount, summary, null, ct);
            await _settingsRepo.UpdateJobLastRunAsync(JobKey, finalStatus.ToString(), summary, ct);

            return new DueAlertDispatchResult(true, finalStatus.ToString(), summary, totalTargeted, sentCount, skippedCount, failedCount, dryRun);
        }
        catch (Exception ex)
        {
            await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.Failed, 0, 0, 1, 0, null, ex.Message, ct);
            await _settingsRepo.UpdateJobLastRunAsync(JobKey, "Failed", ex.Message, ct);
            throw;
        }
    }

    private async Task ProcessTierBatchAsync(
        IReadOnlyList<DueStudentRowDto> students,
        DueTier tier,
        string flexKey,
        bool formatWithMonthName,
        IReadOnlyList<TemplateDto> templates,
        DateTime today,
        int todayDay,
        string successMarker,
        bool forceResend,
        bool dryRun,
        CancellationToken ct,
        Action<int, int, int, int> reportCounts)
    {
        if (students.Count == 0)
        {
            reportCounts(0, 0, 0, 0);
            return;
        }

        var tmpl = templates.FirstOrDefault(t => string.Equals(t.FlexShortValue, flexKey, StringComparison.OrdinalIgnoreCase))?.TemplateText;
        if (string.IsNullOrWhiteSpace(tmpl))
        {
            reportCounts(students.Count, 0, students.Count, 0);
            return;
        }

        // Per-student idempotency: skip ONLY students who already succeeded today for this tier!
        var alreadySent = forceResend
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : await _dueRepo.GetSucceededDueStudentIdsForDateAsync(today, tier, successMarker, ct);

        var pending = students
            .Where(s => !string.IsNullOrWhiteSpace(s.Mobile) && !alreadySent.Contains(s.StudentId))
            .ToList();

        int skipped = students.Count - pending.Count;
        int maxConcurrency = Math.Clamp(await _settings.GetIntSettingAsync("Sms:MaxConcurrency", 8, ct), 1, 32);

        int sent = 0, failed = 0;
        using var sem = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        var historiesToSave = new System.Collections.Concurrent.ConcurrentBag<BssDueSmsHistory>();

        var tasks = pending.Select(async student =>
        {
            await sem.WaitAsync(ct);
            try
            {
                var body = formatWithMonthName
                    ? _renderer.Render(tmpl, student.DueMonthName)
                    : tmpl;

                var idempKey = $"due-sms:{today:yyyy-MM-dd}:{(int)tier}:{student.StudentId}";
                var res = await _smsService.SendSmsAsync(new SmsSendRequest(student.Mobile, body, "Due Alert", student.StudentId, idempKey), ct);

                historiesToSave.Add(new BssDueSmsHistory
                {
                    StudentId = student.StudentId,
                    StudentName = student.StudentName.Length > 50 ? student.StudentName[..50] : student.StudentName,
                    MobileNumber = student.Mobile,
                    BillAmount = student.BillAmount,
                    ClassName = student.ClassName,
                    LastPaidMonth = string.IsNullOrWhiteSpace(student.LastPaidMonth) ? "-" : student.LastPaidMonth,
                    DueType = (int)tier,
                    SmsSendingDate = DateTime.Now,
                    SyncStatus = dryRun ? "DRYRUN" : "N",
                    MessageId = res.MessageId,
                    ResponseMessage = res.ResponseMessage,
                    IsError = !res.Success,
                    ErrorCode = res.ErrorCode,
                    CreatedBy = 0,
                    CreationDate = DateTime.Now
                });

                if (res.Success) Interlocked.Increment(ref sent);
                else Interlocked.Increment(ref failed);
            }
            finally
            {
                sem.Release();
            }
        });

        await Task.WhenAll(tasks);

        foreach (var historyRow in historiesToSave)
        {
            await _dueRepo.SaveDueSmsHistoryAsync(historyRow, ct);
        }

        // Recipient group summary SMS (clean per-alert isolation, no string accumulation bug!)
        var groupInfo = await _collectionRepo.ResolveAlertRecipientsAsync(flexKey, emailOnly: false, smsOnly: true, targetDayOfMonth: todayDay, ct: ct);
        if (groupInfo.Mobiles.Count > 0 && !string.IsNullOrWhiteSpace(groupInfo.MessageTemplate))
        {
            var groupMsg = _renderer.Render(groupInfo.MessageTemplate, students.Count);
            await _smsService.SendSmsAsync(new SmsSendRequest(
                string.Join(",", groupInfo.Mobiles),
                groupMsg,
                "Due Group Summary",
                flexKey,
                $"due-group:{today:yyyy-MM-dd}:{flexKey}"), ct);
        }

        reportCounts(students.Count, sent, skipped, failed);
    }

    private async Task<DueAlertDispatchResult> RetryFailedOnlyAsync(long execId, DateTime today, string successMarker, bool dryRun, CancellationToken ct)
    {
        var failedRows = await _dueRepo.GetFailedDueSmsHistoryForDateAsync(today, successMarker, ct);
        if (failedRows.Count == 0)
        {
            const string noneMsg = "No failed due SMS records found for today to retry.";
            await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.Succeeded, 0, 0, 0, 0, noneMsg, null, ct);
            return new DueAlertDispatchResult(true, "Succeeded", noneMsg, 0, 0, 0, 0, dryRun);
        }

        var flexSet = await _settings.GetSettingValueAsync("DueAlert:FlexValueSetShortName", "sma", ct);
        var templates = await _settingsRepo.GetTemplatesAsync(flexSet, ct);
        var kSingle1 = await _settings.GetSettingValueAsync("DueAlert:SingleMonthFirstFlexKey", "singlemonth1", ct);
        var kTwo = await _settings.GetSettingValueAsync("DueAlert:TwoMonthFlexKey", "studenttwomonth", ct);
        var kMoreTwo = await _settings.GetSettingValueAsync("DueAlert:MoreThanTwoMonthFlexKey", "stdmorethantwomonth", ct);

        int sent = 0, failed = 0;
        foreach (var row in failedRows)
        {
            if (string.IsNullOrWhiteSpace(row.MobileNumber)) { failed++; continue; }

            var key = row.DueType switch
            {
                (int)DueTier.TwoMonths => kTwo,
                (int)DueTier.MoreThanTwoMonths => kMoreTwo,
                _ => kSingle1
            };
            var tmpl = templates.FirstOrDefault(t => string.Equals(t.FlexShortValue, key, StringComparison.OrdinalIgnoreCase))?.TemplateText ?? "Tuition fee due reminder.";
            var nextPeriod = await _dueRepo.GetNextPeriodAsync(row.LastPaidMonth, ct);
            var body = row.DueType == (int)DueTier.SingleMonth ? _renderer.Render(tmpl, nextPeriod?.PeriodName ?? string.Empty) : tmpl;

            var res = await _smsService.SendSmsAsync(new SmsSendRequest(row.MobileNumber, body, "Due Alert Retry", row.StudentId, $"due-retry:{row.DueSmsHistoryId}:{DateTime.UtcNow:HHmmss}"), ct);
            await _dueRepo.SaveDueSmsHistoryAsync(new BssDueSmsHistory
            {
                StudentId = row.StudentId,
                StudentName = row.StudentName,
                MobileNumber = row.MobileNumber,
                BillAmount = row.BillAmount,
                ClassName = row.ClassName,
                LastPaidMonth = row.LastPaidMonth,
                DueType = row.DueType,
                SmsSendingDate = DateTime.Now,
                SyncStatus = dryRun ? "DRYRUN" : "RETRY",
                MessageId = res.MessageId,
                ResponseMessage = res.ResponseMessage,
                IsError = !res.Success,
                ErrorCode = res.ErrorCode,
                CreatedBy = 0,
                CreationDate = DateTime.Now
            }, ct);

            if (res.Success) sent++;
            else failed++;
        }

        var msg = $"Retried {failedRows.Count} failed due SMS: Sent={sent}, Failed={failed}";
        await _outboxRepo.CompleteJobExecutionAsync(execId, failed > 0 ? JobExecutionStatus.PartialSuccess : JobExecutionStatus.Succeeded, failedRows.Count, sent, failed, 0, msg, null, ct);
        return new DueAlertDispatchResult(true, "Succeeded", msg, failedRows.Count, sent, 0, failed, dryRun);
    }

    public Task<PagedResult<DueSmsHistoryDto>> GetDueSmsHistoryAsync(DateTime? date, bool? onlyErrors, string? studentSearch, int page, int pageSize, CancellationToken ct = default)
        => _dueRepo.GetDueSmsHistoryAsync(date, onlyErrors, studentSearch, page, pageSize, ct);

    private static HashSet<int> ParseDays(string csv)
        => csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
              .Select(s => int.TryParse(s, out var n) ? n : -1)
              .Where(n => n > 0)
              .ToHashSet();
}
