using BSS.Domain.Options;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace BSS.Api.Infrastructure;

public class SqlServerHealthCheck : IHealthCheck
{
    private readonly IOptionsMonitor<DatabaseOptions> _dbOpts;

    public SqlServerHealthCheck(IOptionsMonitor<DatabaseOptions> dbOpts)
    {
        _dbOpts = dbOpts;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var connStr = _dbOpts.CurrentValue.BssMvc;
        if (string.IsNullOrWhiteSpace(connStr))
            return HealthCheckResult.Unhealthy("ConnectionStrings:BssMvc is not configured.");

        try
        {
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync(cancellationToken);
            await using var cmd = new SqlCommand("SELECT 1", conn);
            await cmd.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy("SQL Server reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("SQL Server check failed.", ex);
        }
    }
}
