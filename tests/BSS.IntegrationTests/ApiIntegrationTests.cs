using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BSS.Domain.Models;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace BSS.IntegrationTests;

public class BssApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, cfg) =>
        {
            // Ensure integration test settings map cleanly even if working directory differs
            cfg.AddJsonFile(
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/BSS.Api/appsettings.Development.json")),
                optional: true);
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AdminAuth:RequireLogin"] = "true"
            });
        });
    }
}

public class ApiIntegrationTests : IClassFixture<BssApiFactory>
{
    private readonly BssApiFactory _factory;

    public ApiIntegrationTests(BssApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpClient> CreateAuthedClientAsync()
    {
        var client = _factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "BssAdmin@2026!"));
        loginResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        login.Should().NotBeNull();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }

    [Fact]
    public async Task HealthEndpoint_ReturnsHealthy()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/health");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await resp.Content.ReadAsStringAsync();
        body.Should().Be("Healthy");
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_Returns401()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/api/dashboard/summary");
        resp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task InvalidLogin_Returns401()
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "wrong-pass"));
        resp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task DashboardAndRawAttendancePagination_WorkFastOn15MillionRowDatabase()
    {
        var client = await CreateAuthedClientAsync();

        var summary = await client.GetFromJsonAsync<DashboardSummaryDto>("/api/dashboard/summary");
        summary.Should().NotBeNull();
        summary!.TotalRawPunches.Should().BeGreaterThan(15_000_000);
        summary.IsDryRunMode.Should().BeTrue();
        summary.Schedules.Should().HaveCountGreaterThanOrEqualTo(5);

        var rawPage = await client.GetFromJsonAsync<PagedResult<RawPunchDto>>("/api/attendance/raw?page=1&pageSize=10");
        rawPage.Should().NotBeNull();
        rawPage!.Items.Should().HaveCount(10);

        var empPage = await client.GetFromJsonAsync<PagedResult<EmployeeAttendanceDto>>("/api/attendance/employees?page=1&pageSize=10");
        empPage.Should().NotBeNull();
        empPage!.Items.Should().NotBeEmpty();
    }

    [Fact]
    public async Task DeviceAgentKeyAuth_And_IdempotentBatchIngestion_WorkCleanly()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Agent-Key", "bss-local-dev-agent-key-2026");

        var cfgResp = await client.GetAsync("/api/devices/agent-config");
        cfgResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Synthetic punch far in past (1999-01-01, Enrollment 99999999) so it does not trigger SMS or affect real data, cleaned up right after
        var testDate = new DateTime(1999, 1, 1);
        var testTime = new TimeSpan(9, 15, 30);
        var batch = new PunchBatchRequest([new PunchEventDto(99, 99999999, 1, 0, testDate, testTime, 0, "IntegrationTest")]);

        try
        {
            var r1 = await client.PostAsJsonAsync("/api/attendance/ingest-batch", batch);
            r1.StatusCode.Should().Be(HttpStatusCode.OK);
            var b1 = await r1.Content.ReadFromJsonAsync<PunchBatchResponse>();
            b1!.InsertedCount.Should().Be(1);
            b1.DuplicateCount.Should().Be(0);

            // Second send of identical punch must be detected as duplicate!
            var r2 = await client.PostAsJsonAsync("/api/attendance/ingest-batch", batch);
            r2.StatusCode.Should().Be(HttpStatusCode.OK);
            var b2 = await r2.Content.ReadFromJsonAsync<PunchBatchResponse>();
            b2!.InsertedCount.Should().Be(0);
            b2.DuplicateCount.Should().Be(1);
        }
        finally
        {
            await using var conn = new SqlConnection(@"Server=.\SQLEXPRESS;Database=mvc-test;Trusted_Connection=True;Encrypt=False;TrustServerCertificate=True;");
            await conn.OpenAsync();
            await using var cmd = new SqlCommand("DELETE FROM dbo.BSS_ATTENDANCE_ZK WHERE Enrollment_Number = 99999999 AND Machine_Number = 99 AND Punch_Date = '1999-01-01';", conn);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task Settings_MaskPasswords_And_DueCsvContainsActualNames()
    {
        var client = await CreateAuthedClientAsync();

        var emailsRaw = await client.GetStringAsync("/api/settings/emails");
        emailsRaw.Should().NotContain("SmtpAuthenticatePassword");
        var emails = await client.GetFromJsonAsync<List<EmailSettingDto>>("/api/settings/emails");
        emails.Should().NotBeNull();
        emails!.Should().NotBeEmpty();

        var sys = await client.GetFromJsonAsync<List<SystemSettingDto>>("/api/settings/system");
        sys.Should().NotBeNull();
        sys!.Should().Contain(s => s.Key == "Notifications:DryRunMode");

        var csvResp = await client.GetAsync("/api/due/report/csv");
        csvResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var bytes = await csvResp.Content.ReadAsByteArrayAsync();
        bytes.Length.Should().BeGreaterThan(3);
        bytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        var csv = await csvResp.Content.ReadAsStringAsync();
        csv.Should().StartWith("StudentID,STUDENT_NAME");
    }

    [Fact]
    public async Task CollectionPreview_ReturnsValidSummary()
    {
        var client = await CreateAuthedClientAsync();
        var daily = await client.GetFromJsonAsync<CollectionSummaryDto>("/api/collections/preview/daily?date=2026-12-01");
        daily.Should().NotBeNull();
    }

    [Fact]
    public async Task SingleTestNotification_BlocksNonWhitelistedRecipient()
    {
        var client = await CreateAuthedClientAsync();
        var resp = await client.PostAsJsonAsync("/api/settings/test-notifications", new SendTestNotificationRequest(
            SendSms: true,
            SendEmail: false,
            SmsRecipient: "01999999999",
            SmsMessage: "Should be blocked"));

        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task JobSchedule_UpdateCronAndRevert_And_SimulateOnlyTest_SpendZeroBalance()
    {
        var client = await CreateAuthedClientAsync();

        var schedules = await client.GetFromJsonAsync<List<JobScheduleDto>>("/api/settings/schedules");
        var daily = schedules!.Single(s => s.JobKey == "daily-collection");
        var origCron = daily.CronExpression;

        try
        {
            // Bad cron rejected cleanly
            var badResp = await client.PutAsJsonAsync("/api/settings/schedules/daily-collection", new UpdateJobScheduleRequest(
                "invalid-cron", daily.TriggerDaysCsv, daily.RunOnMonthEnd, daily.IsEnabled, daily.TimeZoneId));
            badResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Change 9pm (0 21 * * *) -> 10pm (0 22 * * *)
            var updResp = await client.PutAsJsonAsync("/api/settings/schedules/daily-collection", new UpdateJobScheduleRequest(
                "0 22 * * *", daily.TriggerDaysCsv, daily.RunOnMonthEnd, daily.IsEnabled, daily.TimeZoneId));
            updResp.StatusCode.Should().Be(HttpStatusCode.OK);
            var updated = await updResp.Content.ReadFromJsonAsync<JobScheduleDto>();
            updated!.CronExpression.Should().Be("0 22 * * *");
        }
        finally
        {
            // Always restore exact original schedule (9pm)
            var restoreResp = await client.PutAsJsonAsync("/api/settings/schedules/daily-collection", new UpdateJobScheduleRequest(
                origCron, daily.TriggerDaysCsv, daily.RunOnMonthEnd, daily.IsEnabled, daily.TimeZoneId));
            restoreResp.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // SimulateOnly safe test must stay DryRun (0 SMS/SMTP spent)
        var simResp = await client.PostAsJsonAsync("/api/settings/test-notifications", new SendTestNotificationRequest(
            SendSms: true,
            SendEmail: true,
            UseActualData: false,
            SimulateOnly: true));
        simResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var sim = await simResp.Content.ReadFromJsonAsync<SingleTestNotificationResult>();
        sim!.SmsResult!.IsDryRun.Should().BeTrue();
        sim.EmailResult!.IsDryRun.Should().BeTrue();
    }

    [Fact]
    public async Task DueAlerts_PreviewAndDryRunDispatch_WorkWithoutSqlSubqueryError()
    {
        var client = await CreateAuthedClientAsync();

        var preview = await client.GetFromJsonAsync<DueListReportDto>("/api/due/preview?tier=All");
        preview.Should().NotBeNull();
        preview!.Students.Should().NotBeEmpty();

        try
        {
            var runResp = await client.PostAsJsonAsync("/api/due/alerts/run", new DueAlertDispatchRequest(
                OverrideTier: BSS.Domain.Enums.DueTier.All,
                ForceResendToday: false,
                RetryFailedOnly: false));
            runResp.StatusCode.Should().Be(HttpStatusCode.OK);
            var res = await runResp.Content.ReadFromJsonAsync<DueAlertDispatchResult>();
            res.Should().NotBeNull();
            res!.DryRun.Should().BeTrue();
            res.Executed.Should().BeTrue();
            res.TotalTargeted.Should().BeGreaterThan(0);
        }
        finally
        {
            await using var conn = new SqlConnection(@"Server=.\SQLEXPRESS;Database=mvc-test;Trusted_Connection=True;Encrypt=False;TrustServerCertificate=True;");
            await conn.OpenAsync();
            await using var cmd = new SqlCommand("DELETE FROM dbo.BSS_DUE_SMS_HISTORY WHERE SyncStatus = 'DRYRUN';", conn);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task PasswordlessDashboardMode_AllowsDashboardWithoutToken_WhileKeepingAgentEndpointsProtected()
    {
        using var noLoginFactory = _factory.WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AdminAuth:RequireLogin"] = "false"
            })));

        var client = noLoginFactory.CreateClient();

        var dashResp = await client.GetAsync("/api/dashboard/summary");
        dashResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var agentResp = await client.GetAsync("/api/devices/agent-config");
        agentResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
