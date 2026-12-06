using System.Text;
using BSS.Business.Services;
using BSS.Business.Services.Sms;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using FluentAssertions;
using NSubstitute;

namespace BSS.UnitTests;

public class DueAlertCsvAndSmsTests
{
    [Fact]
    public void BuildDueListCsv_WritesActualStudentName_NotStudentId()
    {
        var csvSvc = new CsvExportService();
        var bytes = csvSvc.BuildDueListCsv([
            new DueStudentRowDto("STU-1001", "Ayaan Rahman", "01700000000", 4500m, "Class 5", "OCT-26", "NOV-26", 2, 5, 1, "Rose", "Main, Campus", 9000m)
        ]);

        var text = Encoding.UTF8.GetString(bytes);
        text.Should().Contain("STU-1001,Ayaan Rahman,5,Class 5,1,Rose,\"Main, Campus\",OCT-26,2,4500,9000");
        text.Should().NotContain("STU-1001,STU-1001");
    }

    [Fact]
    public async Task DueAlertService_PerStudentIdempotency_ResumesMidBatchWithoutSkippingRemaining()
    {
        var dueRepo = Substitute.For<IDueRepository>();
        var colRepo = Substitute.For<ICollectionRepository>();
        var settings = Substitute.For<ISettingsService>();
        var settingsRepo = Substitute.For<ISettingsRepository>();
        var outboxRepo = Substitute.For<IOutboxRepository>();
        var smsSvc = Substitute.For<ISmsNotificationService>();

        settings.GetSettingValueAsync("System:TimeZoneId", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("UTC");
        settings.GetBoolSettingAsync("Notifications:DryRunMode", Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(true);
        settings.IsServiceActiveAsync("deusms", Arg.Any<CancellationToken>()).Returns(true);
        settings.GetSettingValueAsync("DueAlert:SuccessMarker", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("Success!");
        settings.GetSettingValueAsync("DueAlert:FlexValueSetShortName", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("sma");
        settings.GetSettingValueAsync("DueAlert:SingleMonthFirstFlexKey", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("singlemonth1");
        settings.GetSettingValueAsync("DueAlert:SingleMonthSecondFlexKey", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("singlemonth2");
        settings.GetSettingValueAsync("DueAlert:TwoMonthFlexKey", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("studenttwomonth");
        settings.GetSettingValueAsync("DueAlert:MoreThanTwoMonthFlexKey", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("stdmorethantwomonth");
        settings.GetSettingValueAsync("DueAlert:TriggerDaysAllTiers", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("11");
        settings.GetSettingValueAsync("DueAlert:TriggerDaysSingleFirst", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("14");
        settings.GetSettingValueAsync("DueAlert:TriggerDaysSingleFollowup", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("17,24");
        settings.GetIntSettingAsync("Sms:MaxConcurrency", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(4);

        var periodName = DateTime.UtcNow.ToString("MMM-yy").ToUpperInvariant();
        dueRepo.GetActivePeriodAsync(Arg.Any<CancellationToken>()).Returns(new FndPeriod { PeriodId = 10, PeriodName = periodName, Status = "T", Attribute1 = "1" });
        dueRepo.GetActiveSessionAsync(Arg.Any<CancellationToken>()).Returns(new BssSession { SessionId = 1, SessionName = "2026", Status = true });

        // 2 students due, S1 already succeeded earlier today -> only S2 should be sent!
        dueRepo.ExecuteAllMonthDueSpAsync(1, Arg.Any<CancellationToken>()).Returns([
            new DueStudentRowDto("S1", "Student One", "01711111111", 3000, "One", "OCT-26", "NOV-26", 1),
            new DueStudentRowDto("S2", "Student Two", "01722222222", 3000, "One", "OCT-26", "NOV-26", 1)
        ]);
        dueRepo.GetSucceededDueStudentIdsForDateAsync(Arg.Any<DateTime>(), DueTier.SingleMonth, "Success!", Arg.Any<CancellationToken>())
            .Returns(new HashSet<string>(["S1"]));

        settingsRepo.GetTemplatesAsync("sma", Arg.Any<CancellationToken>()).Returns([
            new TemplateDto(8182, "Single Month 1", "singlemonth1", "d", "Pay fee for {0}.")
        ]);
        colRepo.ResolveAlertRecipientsAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new RecipientResolutionResult([], [], null));
        smsSvc.SendSmsAsync(Arg.Any<SmsSendRequest>(), Arg.Any<CancellationToken>())
            .Returns(new SmsSendResult(true, true, "id-2", "Success!", 0, "AlphaNet"));

        var svc = new DueAlertService(dueRepo, colRepo, settings, settingsRepo, outboxRepo, smsSvc, new TemplateRenderer());
        var res = await svc.RunDueAlertAsync(new DueAlertDispatchRequest(OverrideTier: DueTier.All));

        res.TotalTargeted.Should().Be(2);
        res.SkippedAlreadySent.Should().Be(1);
        res.SentCount.Should().Be(1);
        await smsSvc.Received(1).SendSmsAsync(Arg.Is<SmsSendRequest>(r => r.ReferenceId == "S2"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SmsNotification_DryRunMode_DoesNotCallExternalGateway()
    {
        var dueRepo = Substitute.For<IDueRepository>();
        var settings = Substitute.For<ISettingsService>();
        var logger = Substitute.For<Microsoft.Extensions.Logging.ILogger<SmsNotificationService>>();
        var mockStrategy = Substitute.For<ISmsGatewayStrategy>();

        settings.GetBoolSettingAsync("Notifications:DryRunMode", true, Arg.Any<CancellationToken>()).Returns(true);
        settings.GetSettingValueAsync("DueAlert:SuccessMarker", "Success!", Arg.Any<CancellationToken>()).Returns("Success!");
        dueRepo.GetActiveSmsGatewayAsync(Arg.Any<CancellationToken>()).Returns(new BssSmsGatewaySetup
        {
            SmsSetupId = 5,
            GateWayType = 1,
            Url = "https://api.sms.net.bd/sendsms",
            Status = true
        });
        mockStrategy.CanHandle(Arg.Any<BssSmsGatewaySetup>()).Returns(true);
        mockStrategy.ProviderName.Returns("AlphaNet");

        var svc = new SmsNotificationService(dueRepo, settings, [mockStrategy], logger);
        var res = await svc.SendSmsAsync(new SmsSendRequest("01700000000", "Hello", "Test", "1", "k1"));

        res.Success.Should().BeTrue();
        res.IsDryRun.Should().BeTrue();
        await mockStrategy.DidNotReceive().SendAsync(Arg.Any<BssSmsGatewaySetup>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AlphaNetStrategy_MatchesSmsNetBd_EvenWhenGatewayTypeIs1()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        var settings = Substitute.For<ISettingsService>();
        var alpha = new AlphaNetGatewayStrategy(factory, settings);
        var userBased = new UserBasedGatewayStrategy(factory, settings);

        var gw = new BssSmsGatewaySetup { GateWayType = 1, Url = "https://api.sms.net.bd/sendsms", Status = true };
        alpha.CanHandle(gw).Should().BeTrue();
        userBased.CanHandle(gw).Should().BeFalse();
    }
}
