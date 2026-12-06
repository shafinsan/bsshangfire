using System.Data;
using BSS.Domain.Interfaces;
using BSS.Domain.Options;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BSS.DataAccess.Repositories;

public class CollectionRepository : ICollectionRepository
{
    private readonly BssDbContext _db;
    private readonly DatabaseOptions _dbOptions;

    public CollectionRepository(BssDbContext db, IOptions<DatabaseOptions> dbOptions)
    {
        _db = db;
        _dbOptions = dbOptions.Value;
    }

    public async Task<IReadOnlyList<RawCollectionRow>> ExecuteDailyCollectionSpAsync(DateTime start, DateTime end, CancellationToken ct = default)
        => await ExecuteCollectionSpAsync(
            "spDailyBillCollection",
            "@Start_Bill_Date", start.ToString("yyyy-MM-dd 00:00:00.000"),
            "@End_Bill_Date", end.ToString("yyyy-MM-dd 23:59:59.000"),
            ct);

    public async Task<IReadOnlyList<RawCollectionRow>> ExecuteMonthlyCollectionSpAsync(DateTime firstDay, DateTime lastDay, CancellationToken ct = default)
        => await ExecuteCollectionSpAsync(
            "spMonthlyBillCollection",
            "@First_Day_Of_Month", firstDay.ToString("yyyy-MM-dd 00:00:00.000"),
            "@Last_Day_Of_Month", lastDay.ToString("yyyy-MM-dd 23:59:59.000"),
            ct);

    private async Task<IReadOnlyList<RawCollectionRow>> ExecuteCollectionSpAsync(
        string procName,
        string param1, string val1,
        string param2, string val2,
        CancellationToken ct)
    {
        var results = new List<RawCollectionRow>();
        var connStr = _db.Database.GetConnectionString() ?? _dbOptions.BssMvc;
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);

        await using var cmd = new SqlCommand(procName, conn)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = 900
        };
        cmd.Parameters.Add(param1, SqlDbType.NVarChar, 50).Value = val1;
        cmd.Parameters.Add(param2, SqlDbType.NVarChar, 50).Value = val2;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new RawCollectionRow(
                reader["rcv_type"]?.ToString() ?? string.Empty,
                reader["RECEIVE_TYPE"]?.ToString() ?? string.Empty,
                reader["bill_amount"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["bill_amount"]),
                reader["disc_amount"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["disc_amount"]),
                reader["StuHeaderId"] == DBNull.Value ? 0 : Convert.ToInt32(reader["StuHeaderId"])));
        }
        return results;
    }

    public async Task<RecipientResolutionResult> ResolveAlertRecipientsAsync(
        string flexShortValue,
        bool emailOnly,
        bool smsOnly,
        int? targetDayOfMonth = null,
        CancellationToken ct = default)
    {
        var alertTypeId = await _db.FlexValues.AsNoTracking()
            .Where(f => f.FlexShortValue == flexShortValue)
            .Select(f => (int?)f.FlexValueId)
            .FirstOrDefaultAsync(ct);

        if (!alertTypeId.HasValue)
            return new RecipientResolutionResult([], [], null);

        var groupsQuery = _db.RecipientGroups.AsNoTracking()
            .Where(g => g.Status && g.Attribute4 == "1");

        if (emailOnly) groupsQuery = groupsQuery.Where(g => g.AllowEmail == true);
        if (smsOnly) groupsQuery = groupsQuery.Where(g => g.AllowSms == true);

        var groups = await groupsQuery.ToListAsync(ct);
        if (groups.Count == 0)
            return new RecipientResolutionResult([], [], null);

        var groupIds = groups.Select(g => (int?)g.GroupId).ToList();
        var alerts = await _db.Alerts.AsNoTracking()
            .Where(a => a.Status == true && groupIds.Contains(a.AlertGroup))
            .ToListAsync(ct);

        var empHeaderIds = new HashSet<int>();
        string? messageTemplate = null;

        foreach (var alert in alerts)
        {
            if (!int.TryParse(alert.Attribute1, out var parsedTypeId) || parsedTypeId != alertTypeId.Value)
                continue;

            if (targetDayOfMonth.HasValue)
            {
                var days = (alert.AlertDate ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (!days.Contains(targetDayOfMonth.Value.ToString()))
                    continue;
            }

            messageTemplate ??= alert.AlertMessage;
            var group = groups.FirstOrDefault(g => g.GroupId == alert.AlertGroup);
            if (!string.IsNullOrWhiteSpace(group?.Attribute1))
            {
                foreach (var idToken in group.Attribute1.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (int.TryParse(idToken, out var empHeaderId))
                        empHeaderIds.Add(empHeaderId);
                }
            }
        }

        if (empHeaderIds.Count == 0)
            return new RecipientResolutionResult([], [], messageTemplate);

        var employees = await _db.Employees.AsNoTracking()
            .Where(e => e.Status == true && empHeaderIds.Contains(e.EmpHeaderId))
            .Select(e => new { e.Email, e.Mobile })
            .ToListAsync(ct);

        var emails = employees
            .Select(e => e.Email?.Trim())
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Cast<string>()
            .ToList();

        var mobiles = employees
            .Select(e => e.Mobile?.Trim())
            .Where(m => !string.IsNullOrWhiteSpace(m))
            .Distinct()
            .Cast<string>()
            .ToList();

        return new RecipientResolutionResult(emails, mobiles, messageTemplate);
    }
}
