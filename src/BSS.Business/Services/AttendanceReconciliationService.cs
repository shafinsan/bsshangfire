using System.Globalization;
using System.Text.Json;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;

namespace BSS.Business.Services;

public class AttendanceReconciliationService : IAttendanceReconciliationService
{
    private const string JobKey = "attendance-reconciliation";
    private const string ServiceShortName = "attendancedataprocess";

    private readonly IAttendanceRepository _attendanceRepo;
    private readonly ISettingsService _settings;
    private readonly ISettingsRepository _settingsRepo;
    private readonly IOutboxRepository _outboxRepo;

    public AttendanceReconciliationService(
        IAttendanceRepository attendanceRepo,
        ISettingsService settings,
        ISettingsRepository settingsRepo,
        IOutboxRepository outboxRepo)
    {
        _attendanceRepo = attendanceRepo;
        _settings = settings;
        _settingsRepo = settingsRepo;
        _outboxRepo = outboxRepo;
    }

    public async Task<ReconciliationResult> ReconcileAsync(ReconciliationRequest request, string triggerSource = "Scheduler", CancellationToken ct = default)
    {
        var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        var execId = await _outboxRepo.StartJobExecutionAsync(new JobExecutionLog
        {
            JobKey = JobKey,
            IdempotencyKey = $"{JobKey}:{nowLocal:yyyyMMddHHmmss}",
            TriggerSource = triggerSource,
            Status = JobExecutionStatus.Running,
            StartedAt = DateTime.UtcNow
        }, ct);

        try
        {
            if (!await _settings.IsServiceActiveAsync(ServiceShortName, ct))
            {
                const string disabledMsg = "Service 'attendancedataprocess' is turned OFF in BSS_SERVICE_SETTINGS.";
                await CompleteAsync(execId, JobExecutionStatus.SkippedDisabled, 0, 0, 0, 0, disabledMsg, ct);
                return new ReconciliationResult(0, 0, 0, 0, 0, disabledMsg);
            }

            var lookbackDays = await _settings.GetIntSettingAsync("Attendance:ReconciliationLookbackDays", 31, ct);
            var batchSize = await _settings.GetIntSettingAsync("Attendance:ReconciliationBatchSize", 2000, ct);
            var empPrefix = await _settings.GetSettingValueAsync("Attendance:EmployeePrefix", "2200", ct);
            var graceMinutes = await _settings.GetIntSettingAsync("Attendance:LateGraceMinutes", 0, ct);

            var toDate = (request.ToDate ?? nowLocal).Date;
            var fromDate = (request.FromDate ?? new DateTime(toDate.Year, toDate.Month, 1)).Date;
            if (!request.FromDate.HasValue && (toDate - fromDate).TotalDays < 1)
                fromDate = toDate.AddDays(-Math.Max(1, lookbackDays));

            var employees = await _attendanceRepo.GetActiveEmployeesAsync(ct);
            var shifts = await _attendanceRepo.GetActiveShiftsAsync(ct);
            var empShifts = await _attendanceRepo.GetActiveEmployeeShiftsAsync(ct);
            var excepShifts = await _attendanceRepo.GetActiveExceptionShiftsAsync(ct);

            var empBySuffix = employees
                .Where(e => !string.IsNullOrEmpty(e.EmpId))
                .GroupBy(e => e.EmpId.Length >= 4 ? e.EmpId[^4..] : e.EmpId)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var shiftMap = shifts.ToDictionary(s => s.ShiftId);
            var empShiftLookup = empShifts.GroupBy(s => s.EmpHeaderId).ToDictionary(g => g.Key, g => g.ToList());
            var excepShiftLookup = excepShifts.GroupBy(s => s.EmpHeaderId).ToDictionary(g => g.Key, g => g.ToList());

            int totalRead = 0, totalUpserted = 0, totalMarked = 0, totalSkipped = 0;

            // Process in bounded chunks to safely handle millions of historical rows
            for (int iteration = 0; iteration < 100; iteration++)
            {
                var punches = await _attendanceRepo.GetUnsyncedPunchesAsync(fromDate, toDate, empPrefix, batchSize, ct);
                if (punches.Count == 0) break;

                totalRead += punches.Count;
                var rowsToUpsert = new List<BssAttendanceEmployee>();
                var syncedZkIds = new List<int>();

                var grouped = punches.GroupBy(p => (p.EnrollmentNumber, p.PunchDate.Date));
                foreach (var grp in grouped)
                {
                    var enrollStr = grp.Key.EnrollmentNumber.ToString();
                    var suffix = !string.IsNullOrEmpty(empPrefix) && enrollStr.StartsWith(empPrefix, StringComparison.Ordinal)
                        ? enrollStr[empPrefix.Length..]
                        : (enrollStr.Length >= 4 ? enrollStr[^4..] : enrollStr);

                    if (!empBySuffix.TryGetValue(suffix, out var employee))
                    {
                        totalSkipped += grp.Count();
                        continue;
                    }

                    var orderedPunches = grp.OrderBy(p => p.PunchTime).ToList();
                    var firstPunch = orderedPunches[0];
                    var lastPunch = orderedPunches[^1];
                    var punchDate = grp.Key.Date;

                    var (startTimeStr, endTimeStr) = ResolveShiftTimesForDate(
                        employee, punchDate, shiftMap, empShiftLookup, excepShiftLookup);

                    var inTimeStr = firstPunch.PunchTime.ToString(@"hh\:mm");
                    var outTimeStr = orderedPunches.Count > 1 ? lastPunch.PunchTime.ToString(@"hh\:mm") : null;
                    var timeLate = CalculateMinutesLate(startTimeStr, inTimeStr, punchDate, graceMinutes);
                    var earlyLeave = outTimeStr != null ? CalculateEarlyLeave(endTimeStr, outTimeStr, punchDate) : (int?)null;

                    // Create a FRESH entity per employee-date (fixes legacy entity-reuse bug!)
                    rowsToUpsert.Add(new BssAttendanceEmployee
                    {
                        EmpHeaderId = employee.EmpHeaderId,
                        PunchDate = punchDate,
                        CardNumber = employee.PunchCardId ?? string.Empty,
                        StartTime = startTimeStr,
                        EndTime = endTimeStr,
                        InTime = inTimeStr,
                        OutTime = outTimeStr,
                        TimeLate = timeLate,
                        EarlyLeave = earlyLeave,
                        DeviceNumber = firstPunch.MachineNumber,
                        VerifyMethod = firstPunch.VerifyMethod,
                        WorkCode = firstPunch.WorkCode,
                        EmpId = employee.EmpId,
                        Mobile = employee.Mobile,
                        Email = employee.Email ?? string.Empty,
                        SyncStatus = "N"
                    });

                    syncedZkIds.AddRange(orderedPunches.Select(p => p.AttendaceId));
                }

                if (rowsToUpsert.Count == 0 && syncedZkIds.Count == 0)
                    break;

                var upserted = await _attendanceRepo.UpsertEmployeeAttendanceAndMarkSyncedAsync(rowsToUpsert, syncedZkIds, ct);
                totalUpserted += upserted;
                totalMarked += syncedZkIds.Count;

                if (punches.Count < batchSize) break;
            }

            var summaryMsg = $"Processed {totalRead} punches: {totalUpserted} employee-day rows upserted, {totalMarked} punches marked synced, {totalSkipped} unmapped.";
            await CompleteAsync(execId, JobExecutionStatus.Succeeded, totalRead, totalMarked, 0, totalSkipped, summaryMsg, ct);
            return new ReconciliationResult(totalRead, totalUpserted, totalMarked, totalSkipped, 0, summaryMsg);
        }
        catch (Exception ex)
        {
            await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.Failed, 0, 0, 1, 0, null, ex.Message, ct);
            await _settingsRepo.UpdateJobLastRunAsync(JobKey, "Failed", ex.Message, ct);
            throw;
        }
    }

    public static (string StartTime, string EndTime) ResolveShiftTimesForDate(
        HrEmployee employee,
        DateTime punchDate,
        IReadOnlyDictionary<int, HrShift> shiftMap,
        IReadOnlyDictionary<int, List<HrEmployeeShift>> empShiftLookup,
        IReadOnlyDictionary<int, List<HrExcepShift>> excepShiftLookup)
    {
        // 1. Exception shift checked against punchDate (fixes legacy TodaysDate bug!)
        if (excepShiftLookup.TryGetValue(employee.EmpHeaderId, out var excepList))
        {
            var match = excepList.FirstOrDefault(e =>
                (e.EffectiveFrom.HasValue && e.EffectiveTo.HasValue && e.EffectiveFrom.Value.Date <= punchDate.Date && e.EffectiveTo.Value.Date >= punchDate.Date) ||
                e.ShiftDate.Date == punchDate.Date);

            if (match != null && !string.IsNullOrWhiteSpace(match.ShiftStartTime) && !string.IsNullOrWhiteSpace(match.ShiftEndTime))
                return (NormalizeTimeString(match.ShiftStartTime), NormalizeTimeString(match.ShiftEndTime));
        }

        // 2. Assigned Employee Shift matched by punchDate range + DayOfWeek (without clobbering across iterations!)
        if (empShiftLookup.TryGetValue(employee.EmpHeaderId, out var assignedList))
        {
            var dayName = punchDate.DayOfWeek.ToString();
            foreach (var assigned in assignedList)
            {
                var inRange = (!assigned.StartDate.HasValue || assigned.StartDate.Value.Date <= punchDate.Date) &&
                              (!assigned.EndDate.HasValue || assigned.EndDate.Value.Date >= punchDate.Date);
                if (!inRange) continue;

                if (shiftMap.TryGetValue(assigned.ShiftId, out var shift) &&
                    !string.IsNullOrWhiteSpace(shift.DayOfWeek) &&
                    shift.DayOfWeek.Contains(dayName, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(shift.ShiftStartTime) &&
                    !string.IsNullOrWhiteSpace(shift.ShiftEndTime))
                {
                    return (NormalizeTimeString(shift.ShiftStartTime), NormalizeTimeString(shift.ShiftEndTime));
                }
            }
        }

        // 3. Fallback default HR_EMPLOYEE start/end time
        return (NormalizeTimeString(employee.StartTime), NormalizeTimeString(employee.EndTime));
    }

    public static string NormalizeTimeString(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var cleaned = raw.Trim();
        if (DateTime.TryParse(cleaned, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out var dt))
            return dt.ToString("HH:mm", CultureInfo.InvariantCulture);

        cleaned = cleaned.Replace("am", "", StringComparison.OrdinalIgnoreCase)
                         .Replace("pm", "", StringComparison.OrdinalIgnoreCase)
                         .Trim();
        return cleaned.Length > 5 ? cleaned[..5] : cleaned;
    }

    public static int CalculateMinutesLate(string startTime, string inTime, DateTime punchDate, int graceMinutes = 0)
    {
        if (!TimeSpan.TryParse(startTime, out var startSpan) || !TimeSpan.TryParse(inTime, out var inSpan))
            return 0;

        var start = punchDate.Date + startSpan.Add(TimeSpan.FromMinutes(Math.Max(0, graceMinutes)));
        var actualIn = punchDate.Date + inSpan;
        return (int)Math.Round((actualIn - start).TotalMinutes);
    }

    public static int CalculateEarlyLeave(string endTime, string outTime, DateTime punchDate)
    {
        if (!TimeSpan.TryParse(endTime, out var endSpan) || !TimeSpan.TryParse(outTime, out var outSpan))
            return 0;

        var expectedEnd = punchDate.Date + endSpan;
        var actualOut = punchDate.Date + outSpan;
        return actualOut < expectedEnd ? (int)Math.Round((expectedEnd - actualOut).TotalMinutes) : 0;
    }

    private async Task CompleteAsync(long execId, JobExecutionStatus status, int total, int success, int failed, int skipped, string message, CancellationToken ct)
    {
        var summaryJson = JsonSerializer.Serialize(new { message });
        await _outboxRepo.CompleteJobExecutionAsync(execId, status, total, success, failed, skipped, summaryJson, null, ct);
        await _settingsRepo.UpdateJobLastRunAsync(JobKey, status.ToString(), message, ct);
    }
}
