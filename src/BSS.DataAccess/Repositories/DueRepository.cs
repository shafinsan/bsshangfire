using System.Data;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using BSS.Domain.Options;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BSS.DataAccess.Repositories;

public class DueRepository : IDueRepository
{
    private readonly BssDbContext _db;
    private readonly ScaleOptions _scale;
    private readonly DatabaseOptions _dbOptions;

    public DueRepository(BssDbContext db, IOptions<ScaleOptions> scale, IOptions<DatabaseOptions> dbOptions)
    {
        _db = db;
        _scale = scale.Value;
        _dbOptions = dbOptions.Value;
    }

    public async Task<FndPeriod?> GetActivePeriodAsync(CancellationToken ct = default)
        => await _db.Periods.AsNoTracking()
            .Where(p => p.Status == "T" && p.Attribute1 != "0")
            .OrderByDescending(p => p.PeriodId)
            .FirstOrDefaultAsync(ct);

    public async Task<FndPeriod?> GetNextPeriodAsync(string lastPaidMonthName, CancellationToken ct = default)
    {
        var trimmed = lastPaidMonthName.Trim();
        var current = await _db.Periods.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PeriodName == trimmed, ct);

        if (current == null) return null;

        return await _db.Periods.AsNoTracking()
            .Where(p => p.PeriodId > current.PeriodId)
            .OrderBy(p => p.PeriodId)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<BssSession?> GetActiveSessionAsync(CancellationToken ct = default)
        => await _db.Sessions.AsNoTracking()
            .Where(s => s.Status == true)
            .OrderByDescending(s => s.SessionId)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<DueStudentRowDto>> ExecuteAllMonthDueSpAsync(int sessionId, CancellationToken ct = default)
    {
        // ExecuteFullDueListSpAsync uses spTutionFeeDueList (avoids legacy spTutionFeeDueListForAllMonth scalar UDF bug in dbo.removecancelbill)
        var rows = await ExecuteFullDueListSpAsync(sessionId, ct);
        return await EnrichNextDueMonthNamesAsync(rows.ToList(), ct);
    }

    public async Task<IReadOnlyList<DueStudentRowDto>> ExecuteSingleMonthDueSpAsync(CancellationToken ct = default)
    {
        var rows = new List<DueStudentRowDto>();
        var connStr = _db.Database.GetConnectionString() ?? _dbOptions.BssMvc;
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);

        await using var cmd = new SqlCommand("spSingleMonthDueStudents", conn)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = 900
        };

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var lastPaid = reader["LAST_PAID_MONTH"]?.ToString() ?? string.Empty;
            var billAmount = reader["bill_amount"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["bill_amount"]);
            rows.Add(new DueStudentRowDto(
                reader["id"]?.ToString() ?? string.Empty,
                reader["name"]?.ToString() ?? string.Empty,
                reader["mobile"]?.ToString() ?? string.Empty,
                billAmount,
                reader["class_name"]?.ToString() ?? string.Empty,
                lastPaid,
                string.Empty,
                1,
                null,
                null,
                null,
                null,
                billAmount));
        }

        return await EnrichNextDueMonthNamesAsync(rows, ct);
    }

    public async Task<IReadOnlyList<DueStudentRowDto>> ExecuteFullDueListSpAsync(int sessionId, CancellationToken ct = default)
    {
        var rows = new List<DueStudentRowDto>();
        var connStr = _db.Database.GetConnectionString() ?? _dbOptions.BssMvc;
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);

        await using var cmd = new SqlCommand("spTutionFeeDueList", conn)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = 1800
        };
        cmd.Parameters.Add("@session_id", SqlDbType.Int).Value = sessionId;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new DueStudentRowDto(
                reader["STUDENT_ID"]?.ToString() ?? string.Empty,
                reader["STUDENT_NAME"]?.ToString() ?? string.Empty,
                reader["MOBILE"]?.ToString() ?? string.Empty,
                reader["BILL_AMOUNT"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["BILL_AMOUNT"]),
                reader["CLASS_NAME"]?.ToString() ?? string.Empty,
                reader["LAST_PAID_MONTH"]?.ToString() ?? string.Empty,
                string.Empty,
                reader["Due_Month"] == DBNull.Value ? 0 : Convert.ToInt32(reader["Due_Month"]),
                reader["CLASS_ID"] == DBNull.Value ? null : Convert.ToInt32(reader["CLASS_ID"]),
                reader["SECTION_ID"] == DBNull.Value ? null : Convert.ToInt32(reader["SECTION_ID"]),
                reader["SECTION_NAME"]?.ToString(),
                null,
                reader["TOTAL_DUE"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["TOTAL_DUE"])));
        }

        return rows;
    }

    private async Task<IReadOnlyList<DueStudentRowDto>> EnrichNextDueMonthNamesAsync(List<DueStudentRowDto> rows, CancellationToken ct)
    {
        if (rows.Count == 0) return rows;

        var periods = await _db.Periods.AsNoTracking()
            .OrderBy(p => p.PeriodId)
            .Select(p => new { p.PeriodId, p.PeriodName })
            .ToListAsync(ct);

        var nextMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < periods.Count - 1; i++)
        {
            nextMap[periods[i].PeriodName.Trim()] = periods[i + 1].PeriodName.Trim();
        }

        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (nextMap.TryGetValue(r.LastPaidMonth.Trim(), out var nextName))
                rows[i] = r with { DueMonthName = nextName };
        }
        return rows;
    }

    public async Task<IReadOnlyDictionary<string, string>> GetCampusNamesByStudentIdsAsync(IReadOnlyCollection<string> studentIds, CancellationToken ct = default)
    {
        if (studentIds.Count == 0)
            return new Dictionary<string, string>();

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in studentIds.Chunk(1000))
        {
            var idChunk = chunk.ToList();
            var pairs = await (
                from s in _db.Students.AsNoTracking()
                join c in _db.Campuses.AsNoTracking() on s.CampusId equals c.CampusId into cg
                from c in cg.DefaultIfEmpty()
                where idChunk.Contains(s.StudentId)
                select new { s.StudentId, CampusName = c == null ? "" : c.CampusName }
            ).ToListAsync(ct);

            foreach (var p in pairs)
            {
                result[p.StudentId] = p.CampusName;
            }
        }
        return result;
    }

    public async Task<IReadOnlySet<string>> GetSucceededDueStudentIdsForDateAsync(DateTime date, DueTier tier, string successMarker, CancellationToken ct = default)
    {
        var dayStart = date.Date;
        var dayEnd = dayStart.AddDays(1);
        var markerLower = successMarker.ToLower();

        var ids = await _db.DueSmsHistories.AsNoTracking()
            .Where(h => h.SmsSendingDate >= dayStart &&
                        h.SmsSendingDate < dayEnd &&
                        h.DueType == (int)tier &&
                        h.ResponseMessage != null &&
                        h.ResponseMessage.ToLower() == markerLower)
            .Select(h => h.StudentId)
            .ToListAsync(ct);

        return ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<BssDueSmsHistory>> GetFailedDueSmsHistoryForDateAsync(DateTime date, string successMarker, CancellationToken ct = default)
    {
        var dayStart = date.Date;
        var dayEnd = dayStart.AddDays(1);
        var markerLower = successMarker.ToLower();

        return await _db.DueSmsHistories.AsNoTracking()
            .Where(h => h.SmsSendingDate >= dayStart &&
                        h.SmsSendingDate < dayEnd &&
                        (h.IsError == true || h.ResponseMessage == null || h.ResponseMessage.ToLower() != markerLower))
            .OrderBy(h => h.DueSmsHistoryId)
            .ToListAsync(ct);
    }

    public async Task<PagedResult<DueSmsHistoryDto>> GetDueSmsHistoryAsync(DateTime? date, bool? onlyErrors, string? studentSearch, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, _scale.MaxPageSize);

        var query = _db.DueSmsHistories.AsNoTracking();
        if (date.HasValue)
        {
            var d0 = date.Value.Date;
            var d1 = d0.AddDays(1);
            query = query.Where(x => x.SmsSendingDate >= d0 && x.SmsSendingDate < d1);
        }
        if (onlyErrors == true)
            query = query.Where(x => x.IsError == true);
        if (!string.IsNullOrWhiteSpace(studentSearch))
        {
            var term = studentSearch.Trim();
            query = query.Where(x => x.StudentId.Contains(term) || (x.StudentName != null && x.StudentName.Contains(term)));
        }

        var ordered = query.OrderByDescending(x => x.DueSmsHistoryId);
        var total = await ordered.LongCountAsync(ct);
        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new DueSmsHistoryDto(
                x.DueSmsHistoryId,
                x.StudentId,
                x.StudentName,
                x.MobileNumber,
                x.BillAmount,
                x.ClassName,
                x.LastPaidMonth,
                x.DueType,
                x.SmsSendingDate,
                x.MessageId,
                x.ResponseMessage,
                x.IsError,
                x.ErrorCode))
            .ToListAsync(ct);

        return new PagedResult<DueSmsHistoryDto>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task SaveDueSmsHistoryAsync(BssDueSmsHistory history, CancellationToken ct = default)
    {
        _db.DueSmsHistories.Add(history);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<BssSmsGatewaySetup?> GetActiveSmsGatewayAsync(CancellationToken ct = default)
    {
        var connStr = _db.Database.GetConnectionString() ?? _dbOptions.BssMvc;
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);

        await using var cmd = new SqlCommand("""
            SELECT TOP (1)
                SMS_SETUP_ID, GateWayType, URL, USER_ID, PASSWORD, API_TOKEN, SID, STATUS, ATTRIBUTE1, MASK_TYPE
            FROM dbo.BSS_SMS_GATEWAY_SETUP
            WHERE STATUS = 1
            ORDER BY SMS_SETUP_ID DESC;
            """, conn);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;

        return new BssSmsGatewaySetup
        {
            SmsSetupId = r.GetInt32(0),
            GateWayType = r.IsDBNull(1) ? 0 : r.GetInt32(1),
            Url = r.IsDBNull(2) ? null : r.GetString(2),
            UserId = r.IsDBNull(3) ? null : r.GetString(3),
            Password = r.IsDBNull(4) ? null : r.GetString(4),
            ApiToken = r.IsDBNull(5) ? null : r.GetString(5),
            Sid = r.IsDBNull(6) ? null : r.GetString(6),
            Status = !r.IsDBNull(7) && r.GetBoolean(7),
            Attribute1 = r.IsDBNull(8) ? null : r.GetString(8),
            MaskType = r.IsDBNull(9) ? 0 : r.GetInt32(9)
        };
    }

    public async Task<long> GetTodaySmsSentCountAsync(DateTime today, CancellationToken ct = default)
    {
        var d0 = today.Date;
        var d1 = d0.AddDays(1);
        var punchCount = await _db.SmsHistories.AsNoTracking()
            .LongCountAsync(s => s.CreationDate >= d0 && s.CreationDate < d1 && s.IsSend == true, ct);
        var dueCount = await _db.DueSmsHistories.AsNoTracking()
            .LongCountAsync(d => d.SmsSendingDate >= d0 && d.SmsSendingDate < d1 && d.IsError != true, ct);
        return punchCount + dueCount;
    }
}
