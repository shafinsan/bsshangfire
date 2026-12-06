using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BSS.Domain.Models;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace BSS.LoadTests;

public class LoadTestFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, cfg) =>
        {
            cfg.AddJsonFile(
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/BSS.Api/appsettings.Development.json")),
                optional: true);
        });
    }
}

public class HighConcurrencyLoadTests : IClassFixture<LoadTestFactory>
{
    private readonly LoadTestFactory _factory;

    public HighConcurrencyLoadTests(LoadTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ParallelDashboardAndPaginatedReads_100ConcurrentRequests_SucceedUnderLoad()
    {
        var authClient = _factory.CreateClient();
        var login = await (await authClient.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "BssAdmin@2026!")))
            .Content.ReadFromJsonAsync<LoginResponse>();

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);

        var sw = Stopwatch.StartNew();
        var tasks = Enumerable.Range(0, 100).Select(async i =>
        {
            var path = i % 2 == 0
                ? "/api/attendance/raw?page=1&pageSize=25"
                : "/api/dashboard/summary";
            var resp = await client.GetAsync(path);
            return resp.StatusCode;
        });

        var results = await Task.WhenAll(tasks);
        sw.Stop();

        results.Should().OnlyContain(code => code == HttpStatusCode.OK);
        sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task ParallelPunchIngestion_2000PunchesAcross20ConcurrentWorkers_IdempotentAndClean()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Agent-Key", "bss-local-dev-agent-key-2026");

        var testDate = new DateTime(1998, 12, 31);
        try
        {
            var sw = Stopwatch.StartNew();
            var tasks = Enumerable.Range(0, 20).Select(workerIdx => Task.Run(async () =>
            {
                var punches = Enumerable.Range(0, 100).Select(i => new PunchEventDto(
                    98,
                    98000000 + workerIdx * 1000 + i,
                    1,
                    0,
                    testDate,
                    TimeSpan.FromSeconds(i + 1),
                    0,
                    "LoadTest")).ToList();

                var resp = await client.PostAsJsonAsync("/api/attendance/ingest-batch", new PunchBatchRequest(punches));
                resp.StatusCode.Should().Be(HttpStatusCode.OK);
                var body = await resp.Content.ReadFromJsonAsync<PunchBatchResponse>();
                return body!.InsertedCount;
            }));

            var insertedCounts = await Task.WhenAll(tasks);
            sw.Stop();

            insertedCounts.Sum().Should().Be(2000);
            sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(15));
        }
        finally
        {
            await using var conn = new SqlConnection(@"Server=.\SQLEXPRESS;Database=mvc-test;Trusted_Connection=True;Encrypt=False;TrustServerCertificate=True;");
            await conn.OpenAsync();
            await using var cmd = new SqlCommand("DELETE FROM dbo.BSS_ATTENDANCE_ZK WHERE Machine_Number = 98 AND Punch_Date = '1998-12-31';", conn);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
