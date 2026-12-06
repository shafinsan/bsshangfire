using BSS.Domain.Models;
using Microsoft.Data.Sqlite;

namespace BSS.DeviceAgent.x86.Services;

public sealed record BufferedPunch(long Id, PunchEventDto Punch);

public class SqlitePunchBuffer
{
    private readonly string _connStr;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public SqlitePunchBuffer(string dbPath)
    {
        var fullPath = Path.GetFullPath(dbPath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connStr = $"Data Source={fullPath};Cache=Shared";
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connStr);
        await conn.OpenAsync(ct);
        const string sql = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS PunchBuffer (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                MachineNumber INTEGER NOT NULL,
                EnrollmentNumber INTEGER NOT NULL,
                VerifyMethod INTEGER NOT NULL,
                InOutMode INTEGER NOT NULL,
                PunchDate TEXT NOT NULL,
                PunchTime TEXT NOT NULL,
                WorkCode INTEGER NOT NULL,
                Source TEXT NOT NULL,
                Synced INTEGER NOT NULL DEFAULT 0,
                CreatedAtUtc TEXT NOT NULL,
                UNIQUE(MachineNumber, EnrollmentNumber, PunchDate, PunchTime)
            );
            CREATE INDEX IF NOT EXISTS IX_PunchBuffer_Synced ON PunchBuffer(Synced, Id);
            """;
        await using var cmd = new SqliteCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<int> EnqueueAsync(IEnumerable<PunchEventDto> punches, CancellationToken ct = default)
    {
        var list = punches.ToList();
        if (list.Count == 0) return 0;

        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = new SqliteConnection(_connStr);
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            int inserted = 0;

            await using var cmd = conn.CreateCommand();
            cmd.Transaction = (SqliteTransaction)tx;
            cmd.CommandText = """
                INSERT OR IGNORE INTO PunchBuffer
                    (MachineNumber, EnrollmentNumber, VerifyMethod, InOutMode, PunchDate, PunchTime, WorkCode, Source, Synced, CreatedAtUtc)
                VALUES
                    ($m, $e, $v, $io, $d, $t, $w, $s, 0, $utc);
                """;

            var pM = cmd.Parameters.Add("$m", SqliteType.Integer);
            var pE = cmd.Parameters.Add("$e", SqliteType.Integer);
            var pV = cmd.Parameters.Add("$v", SqliteType.Integer);
            var pIo = cmd.Parameters.Add("$io", SqliteType.Integer);
            var pD = cmd.Parameters.Add("$d", SqliteType.Text);
            var pT = cmd.Parameters.Add("$t", SqliteType.Text);
            var pW = cmd.Parameters.Add("$w", SqliteType.Integer);
            var pS = cmd.Parameters.Add("$s", SqliteType.Text);
            var pUtc = cmd.Parameters.Add("$utc", SqliteType.Text);

            var nowUtc = DateTime.UtcNow.ToString("O");
            foreach (var p in list)
            {
                pM.Value = p.MachineNumber;
                pE.Value = p.EnrollmentNumber;
                pV.Value = p.VerifyMethod;
                pIo.Value = p.InOutMode;
                pD.Value = p.PunchDate.ToString("yyyy-MM-dd");
                pT.Value = p.PunchTime.ToString(@"hh\:mm\:ss");
                pW.Value = p.WorkCode;
                pS.Value = p.Source;
                pUtc.Value = nowUtc;
                inserted += await cmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            return inserted;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<IReadOnlyList<BufferedPunch>> GetPendingBatchAsync(int batchSize, CancellationToken ct = default)
    {
        var results = new List<BufferedPunch>();
        await using var conn = new SqliteConnection(_connStr);
        await conn.OpenAsync(ct);

        await using var cmd = new SqliteCommand("""
            SELECT Id, MachineNumber, EnrollmentNumber, VerifyMethod, InOutMode, PunchDate, PunchTime, WorkCode, Source
            FROM PunchBuffer
            WHERE Synced = 0
            ORDER BY Id ASC
            LIMIT $lim;
            """, conn);
        cmd.Parameters.AddWithValue("$lim", batchSize);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var id = r.GetInt64(0);
            var punch = new PunchEventDto(
                r.GetInt32(1),
                r.GetInt32(2),
                r.GetInt32(3),
                r.GetInt32(4),
                DateTime.Parse(r.GetString(5)),
                TimeSpan.Parse(r.GetString(6)),
                r.GetInt32(7),
                r.GetString(8));
            results.Add(new BufferedPunch(id, punch));
        }

        return results;
    }

    public async Task MarkSyncedAsync(IReadOnlyCollection<long> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0) return;

        await _writeLock.WaitAsync(ct);
        try
        {
            await using var conn = new SqliteConnection(_connStr);
            await conn.OpenAsync(ct);
            var idCsv = string.Join(",", ids);
            await using var cmd = new SqliteCommand($"UPDATE PunchBuffer SET Synced = 1 WHERE Id IN ({idCsv});", conn);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
