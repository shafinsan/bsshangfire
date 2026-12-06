using System.Data;
using BSS.Domain.Entities;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using BSS.Domain.Options;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BSS.DataAccess.Repositories;

public class AttendanceRepository : IAttendanceRepository
{
    private readonly BssDbContext _db;
    private readonly ScaleOptions _scale;
    private readonly DatabaseOptions _dbOptions;

    public AttendanceRepository(BssDbContext db, IOptions<ScaleOptions> scale, IOptions<DatabaseOptions> dbOptions)
    {
        _db = db;
        _scale = scale.Value;
        _dbOptions = dbOptions.Value;
    }

    public async Task<(int Inserted, int Duplicates)> BulkInsertPunchesIdempotentAsync(IReadOnlyList<PunchEventDto> punches, CancellationToken ct = default)
    {
        if (punches.Count == 0) return (0, 0);

        // Deduplicate within incoming batch first
        var distinct = punches
            .GroupBy(p => (p.MachineNumber, p.EnrollmentNumber, p.PunchDate.Date, p.PunchTime))
            .Select(g => g.First())
            .ToList();

        var connStr = _db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connStr)) connStr = _dbOptions.BssMvc;

        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);

        const string createTempSql = """
            CREATE TABLE #PunchStage (
                Enrollment_Number INT NOT NULL,
                Machine_Number INT NOT NULL,
                InOut_Mode INT NULL,
                Verify_Method INT NOT NULL,
                Punch_Date DATE NOT NULL,
                Punch_Time TIME(7) NOT NULL,
                Work_Code INT NULL
            );
            """;

        await using (var cmd = new SqlCommand(createTempSql, conn))
            await cmd.ExecuteNonQueryAsync(ct);

        var dt = new DataTable();
        dt.Columns.Add("Enrollment_Number", typeof(int));
        dt.Columns.Add("Machine_Number", typeof(int));
        dt.Columns.Add("InOut_Mode", typeof(int));
        dt.Columns.Add("Verify_Method", typeof(int));
        dt.Columns.Add("Punch_Date", typeof(DateTime));
        dt.Columns.Add("Punch_Time", typeof(TimeSpan));
        dt.Columns.Add("Work_Code", typeof(int));

        foreach (var p in distinct)
        {
            dt.Rows.Add(p.EnrollmentNumber, p.MachineNumber, p.InOutMode, p.VerifyMethod, p.PunchDate.Date, p.PunchTime, p.WorkCode);
        }

        using (var bulk = new SqlBulkCopy(conn))
        {
            bulk.DestinationTableName = "#PunchStage";
            bulk.BatchSize = distinct.Count;
            await bulk.WriteToServerAsync(dt, ct);
        }

        const string mergeSql = """
            INSERT INTO [dbo].[BSS_ATTENDANCE_ZK] (
                [Enrollment_Number], [Machine_Number], [InOut_Mode], [Verify_Method],
                [Punch_Date], [Punch_Time], [Work_Code], [Sync_Status]
            )
            SELECT
                s.[Enrollment_Number], s.[Machine_Number], s.[InOut_Mode], s.[Verify_Method],
                s.[Punch_Date], s.[Punch_Time], s.[Work_Code], CAST(0 AS BIT)
            FROM #PunchStage s
            WHERE NOT EXISTS (
                SELECT 1
                FROM [dbo].[BSS_ATTENDANCE_ZK] z
                WHERE z.[Punch_Date] = s.[Punch_Date]
                  AND z.[Enrollment_Number] = s.[Enrollment_Number]
                  AND z.[Machine_Number] = s.[Machine_Number]
                  AND z.[Punch_Time] = s.[Punch_Time]
            );
            SELECT @@ROWCOUNT;
            """;

        await using var insertCmd = new SqlCommand(mergeSql, conn);
        var inserted = Convert.ToInt32(await insertCmd.ExecuteScalarAsync(ct));
        var duplicates = punches.Count - inserted;
        return (inserted, Math.Max(0, duplicates));
    }

    public async Task<PagedResult<RawPunchDto>> GetRawPunchesAsync(DateTime? fromDate, DateTime? toDate, int? enrollmentNumber, bool? syncStatus, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, _scale.MaxPageSize);

        var query = _db.AttendanceZk.AsNoTracking();
        if (fromDate.HasValue)
            query = query.Where(x => x.PunchDate >= fromDate.Value.Date);
        if (toDate.HasValue)
            query = query.Where(x => x.PunchDate <= toDate.Value.Date);
        if (enrollmentNumber.HasValue)
            query = query.Where(x => x.EnrollmentNumber == enrollmentNumber.Value);
        if (syncStatus.HasValue)
        {
            if (syncStatus.Value)
                query = query.Where(x => x.SyncStatus == true);
            else
                query = query.Where(x => x.SyncStatus == false || x.SyncStatus == null);
        }

        long total;
        if (!fromDate.HasValue && !toDate.HasValue && !enrollmentNumber.HasValue && !syncStatus.HasValue)
        {
            total = await GetApproximateTableRowsAsync("BSS_ATTENDANCE_ZK", ct);
        }
        else
        {
            total = await query.LongCountAsync(ct);
        }

        var items = await query
            .OrderByDescending(x => x.AttendaceId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new RawPunchDto(
                x.AttendaceId,
                x.EnrollmentNumber,
                x.MachineNumber,
                x.VerifyMethod,
                x.PunchDate,
                x.PunchTime,
                x.SyncStatus))
            .ToListAsync(ct);

        return new PagedResult<RawPunchDto>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task<PagedResult<EmployeeAttendanceDto>> GetEmployeeAttendanceAsync(DateTime? fromDate, DateTime? toDate, string? empIdSearch, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, _scale.MaxPageSize);

        var query = from a in _db.AttendanceEmployees.AsNoTracking()
                    join emp in _db.Employees.AsNoTracking() on a.EmpHeaderId equals emp.EmpHeaderId into empGroup
                    from emp in empGroup.DefaultIfEmpty()
                    select new { a, emp };

        if (fromDate.HasValue)
            query = query.Where(x => x.a.PunchDate >= fromDate.Value.Date);
        if (toDate.HasValue)
            query = query.Where(x => x.a.PunchDate <= toDate.Value.Date.AddDays(1).AddTicks(-1));
        if (!string.IsNullOrWhiteSpace(empIdSearch))
        {
            var term = empIdSearch.Trim();
            query = query.Where(x => (x.a.EmpId != null && x.a.EmpId.Contains(term)) ||
                                     (x.emp != null && (x.emp.EmpFirstName.Contains(term) || (x.emp.EmpLastName != null && x.emp.EmpLastName.Contains(term)))));
        }

        var total = await query.LongCountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.a.PunchDate)
            .ThenBy(x => x.a.EmpId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new EmployeeAttendanceDto(
                x.a.EmpHeaderId,
                x.a.EmpId,
                x.emp == null ? null : (x.emp.EmpFirstName + " " + (x.emp.EmpMiddleName ?? "") + " " + (x.emp.EmpLastName ?? "")).Trim(),
                x.a.PunchDate,
                x.a.StartTime,
                x.a.EndTime,
                x.a.InTime,
                x.a.OutTime,
                x.a.TimeLate,
                x.a.EarlyLeave,
                x.a.DeviceNumber,
                x.a.Mobile,
                x.a.SyncStatus))
            .ToListAsync(ct);

        return new PagedResult<EmployeeAttendanceDto>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task<IReadOnlyList<BssAttendanceZk>> GetUnsyncedPunchesAsync(DateTime fromDate, DateTime toDate, string enrollmentPrefix, int batchSize, CancellationToken ct = default)
    {
        var query = _db.AttendanceZk.AsNoTracking()
            .Where(w => (w.SyncStatus == false || w.SyncStatus == null) &&
                        w.PunchDate >= fromDate.Date &&
                        w.PunchDate <= toDate.Date);

        if (!string.IsNullOrWhiteSpace(enrollmentPrefix) && int.TryParse(enrollmentPrefix, out var prefixNum))
        {
            // Fast range query when prefix is numeric (e.g., 2200 -> 22000000..22009999 or string fallback)
            var min4 = prefixNum * 10000;
            var max4 = min4 + 9999;
            query = query.Where(w => (w.EnrollmentNumber >= min4 && w.EnrollmentNumber <= max4) ||
                                     w.EnrollmentNumber.ToString().StartsWith(enrollmentPrefix));
        }

        return await query
            .OrderBy(w => w.PunchDate)
            .ThenBy(w => w.PunchTime)
            .Take(batchSize)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<HrEmployee>> GetActiveEmployeesAsync(CancellationToken ct = default)
        => await _db.Employees.AsNoTracking().Where(e => e.Status == true).ToListAsync(ct);

    public async Task<IReadOnlyList<HrShift>> GetActiveShiftsAsync(CancellationToken ct = default)
        => await _db.Shifts.AsNoTracking().Where(s => s.Status).ToListAsync(ct);

    public async Task<IReadOnlyList<HrEmployeeShift>> GetActiveEmployeeShiftsAsync(CancellationToken ct = default)
        => await _db.EmployeeShifts.AsNoTracking().Where(s => s.Status == true).ToListAsync(ct);

    public async Task<IReadOnlyList<HrExcepShift>> GetActiveExceptionShiftsAsync(CancellationToken ct = default)
        => await _db.ExceptionShifts.AsNoTracking().Where(s => s.Status).ToListAsync(ct);

    public async Task<int> UpsertEmployeeAttendanceAndMarkSyncedAsync(
        IReadOnlyList<BssAttendanceEmployee> processedRows,
        IReadOnlyList<int> zkAttendanceIds,
        CancellationToken ct = default)
    {
        if (processedRows.Count == 0 && zkAttendanceIds.Count == 0)
            return 0;

        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            if (processedRows.Count > 0)
            {
                var empIds = processedRows.Select(r => r.EmpHeaderId).Distinct().ToList();
                var minDate = processedRows.Min(r => r.PunchDate.Date);
                var maxDate = processedRows.Max(r => r.PunchDate.Date);

                var existing = await _db.AttendanceEmployees
                    .Where(e => empIds.Contains(e.EmpHeaderId) && e.PunchDate >= minDate && e.PunchDate <= maxDate)
                    .ToListAsync(ct);

                var existingMap = existing.ToDictionary(e => (e.EmpHeaderId, e.PunchDate.Date));

                foreach (var row in processedRows)
                {
                    var key = (row.EmpHeaderId, row.PunchDate.Date);
                    if (existingMap.TryGetValue(key, out var cur))
                    {
                        if (!string.IsNullOrEmpty(row.InTime) && (string.IsNullOrEmpty(cur.InTime) || string.CompareOrdinal(row.InTime, cur.InTime) < 0))
                        {
                            cur.InTime = row.InTime;
                            cur.TimeLate = row.TimeLate;
                        }
                        if (!string.IsNullOrEmpty(row.OutTime) && (string.IsNullOrEmpty(cur.OutTime) || string.CompareOrdinal(row.OutTime, cur.OutTime) > 0))
                        {
                            cur.OutTime = row.OutTime;
                            cur.EarlyLeave = row.EarlyLeave;
                        }
                    }
                    else
                    {
                        _db.AttendanceEmployees.Add(row);
                        existingMap[key] = row;
                    }
                }

                await _db.SaveChangesAsync(ct);
            }

            // Batch mark ZK rows synced only inside the same committed transaction
            foreach (var chunk in zkAttendanceIds.Chunk(1000))
            {
                var idList = chunk.ToList();
                await _db.AttendanceZk
                    .Where(z => idList.Contains(z.AttendaceId))
                    .ExecuteUpdateAsync(s => s.SetProperty(z => z.SyncStatus, true), ct);
            }

            await tx.CommitAsync(ct);
            return processedRows.Count;
        });
    }

    public async Task<PersonContactInfo?> FindPersonContactByEnrollmentAsync(string enrollmentNumber, string studentPrefix, string employeePrefix, CancellationToken ct = default)
    {
        if (enrollmentNumber.Length < 4) return null;
        var suffix = enrollmentNumber[^4..];

        if (!string.IsNullOrEmpty(studentPrefix) && enrollmentNumber.StartsWith(studentPrefix, StringComparison.Ordinal))
        {
            var stu = await _db.StudentViews.AsNoTracking()
                .Where(s => s.Status == true && s.StudentId.EndsWith(suffix))
                .Select(s => new { s.StudentName, s.Mobile, s.Email })
                .FirstOrDefaultAsync(ct);

            return stu == null ? null : new PersonContactInfo(enrollmentNumber, "Student", stu.StudentName ?? "Student", stu.Mobile ?? "", stu.Email);
        }

        var emp = await _db.EmployeeViews.AsNoTracking()
            .Where(e => e.Status == true && e.EmpId.EndsWith(suffix))
            .Select(e => new { e.Name, e.Mobile, e.Email })
            .FirstOrDefaultAsync(ct);

        return emp == null ? null : new PersonContactInfo(enrollmentNumber, "Employee", emp.Name ?? "Employee", emp.Mobile ?? "", emp.Email);
    }

    public async Task<bool> HasDailyPunchSmsBeenSentAsync(string enrollmentNumber, DateTime date, int maxDailyCount, CancellationToken ct = default)
    {
        var dayStart = date.Date;
        var dayEnd = dayStart.AddDays(1);
        var sentCount = await _db.SmsHistories.AsNoTracking()
            .Where(s => s.SentTo == enrollmentNumber && s.CreationDate >= dayStart && s.CreationDate < dayEnd && s.SendCount > 0)
            .SumAsync(s => s.SendCount ?? 0, ct);

        return sentCount >= maxDailyCount;
    }

    public async Task LogPunchSmsHistoryAsync(BssSmsHistory history, CancellationToken ct = default)
    {
        _db.SmsHistories.Add(history);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<(long TotalRaw, long UnsyncedRaw, long TodayRaw, long TodayEmployee)> GetAttendanceCountsAsync(DateTime today, CancellationToken ct = default)
    {
        var totalRaw = await GetApproximateTableRowsAsync("BSS_ATTENDANCE_ZK", ct);
        var unsyncedFalse = await _db.AttendanceZk.AsNoTracking().LongCountAsync(x => x.SyncStatus == false, ct);
        var unsyncedNull = await _db.AttendanceZk.AsNoTracking().LongCountAsync(x => x.SyncStatus == null, ct);
        var todayRaw = await _db.AttendanceZk.AsNoTracking().LongCountAsync(x => x.PunchDate == today.Date, ct);
        var todayEnd = today.Date.AddDays(1);
        var todayEmp = await _db.AttendanceEmployees.AsNoTracking().LongCountAsync(x => x.PunchDate >= today.Date && x.PunchDate < todayEnd, ct);
        return (totalRaw, unsyncedFalse + unsyncedNull, todayRaw, todayEmp);
    }

    private async Task<long> GetApproximateTableRowsAsync(string tableName, CancellationToken ct)
    {
        var connStr = _db.Database.GetConnectionString() ?? _dbOptions.BssMvc;
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT ISNULL(SUM(row_count), 0)
            FROM sys.dm_db_partition_stats
            WHERE object_id = OBJECT_ID(@table) AND index_id IN (0, 1);
            """, conn);
        cmd.Parameters.AddWithValue("@table", $"[dbo].[{tableName}]");
        var res = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt64(res);
    }
}
