using BSS.Business.Services;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using FluentAssertions;
using NSubstitute;

namespace BSS.UnitTests;

public class ExtraEdgeCaseUnitTests
{
    [Fact]
    public void TemplateRenderer_RendersNamedAndPositionalSafely()
    {
        var r = new TemplateRenderer();
        r.Render("Pay for {0} Tk {1}", "NOV-26", 5000).Should().Be("Pay for NOV-26 Tk 5000");
        r.Render("Malformed {0} {99}", "NOV-26").Should().Be("Malformed NOV-26 {99}");
        r.RenderNamed("Hello {Name} (ID: {ShortId})", new Dictionary<string, string?>
        {
            ["Name"] = "Karim",
            ["ShortId"] = "1234"
        }).Should().Be("Hello Karim (ID: 1234)");
    }

    [Fact]
    public async Task DueListReportService_EnrichesCampusInBatchAndPreservesStudentName()
    {
        var dueRepo = Substitute.For<IDueRepository>();
        var colRepo = Substitute.For<ICollectionRepository>();
        var settings = Substitute.For<ISettingsService>();
        var settingsRepo = Substitute.For<ISettingsRepository>();
        var outboxRepo = Substitute.For<IOutboxRepository>();
        var emailSvc = Substitute.For<IEmailService>();

        dueRepo.GetActiveSessionAsync(Arg.Any<CancellationToken>()).Returns(new BssSession { SessionId = 9, SessionName = "2026", Status = true });
        dueRepo.ExecuteFullDueListSpAsync(9, Arg.Any<CancellationToken>()).Returns([
            new DueStudentRowDto("STU-201", "Zara Khan", "01700000001", 4000m, "Five", "OCT-26", "", 2, 5, 1, "A", null, 8000m)
        ]);
        dueRepo.GetCampusNamesByStudentIdsAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string> { ["STU-201"] = "Uttara Main" });

        var svc = new DueListReportService(dueRepo, colRepo, settings, settingsRepo, outboxRepo, new CsvExportService(), emailSvc);
        var report = await svc.GenerateReportAsync();

        report.Students.Should().ContainSingle();
        report.Students[0].StudentName.Should().Be("Zara Khan");
        report.Students[0].CampusName.Should().Be("Uttara Main");
        report.ClassSummaries.Should().ContainSingle(c => c.ClassName == "Five" && c.TotalDueAmount == 8000m);
    }

    [Fact]
    public async Task AttendanceIngestion_DoesNotSpamParentsForOldOfflinePunches_QueuesTodayOnly()
    {
        var attRepo = Substitute.For<IAttendanceRepository>();
        var outboxRepo = Substitute.For<IOutboxRepository>();
        var settings = Substitute.For<ISettingsService>();

        settings.GetBoolSettingAsync("Sms:EnableRealtimePunchSms", true, Arg.Any<CancellationToken>()).Returns(true);
        settings.GetSettingValueAsync("System:TimeZoneId", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("UTC");
        settings.GetIntSettingAsync("Sms:PunchDailyCap", 1, Arg.Any<CancellationToken>()).Returns(1);
        settings.GetIntSettingAsync("System:OutboxMaxRetries", 5, Arg.Any<CancellationToken>()).Returns(5);
        settings.GetSettingValueAsync("Attendance:StudentPrefix", "1100", Arg.Any<CancellationToken>()).Returns("1100");
        settings.GetSettingValueAsync("Attendance:EmployeePrefix", "2200", Arg.Any<CancellationToken>()).Returns("2200");
        settings.GetSettingValueAsync("Attendance:StudentPunchSmsTemplate", "", Arg.Any<CancellationToken>()).Returns("Child {Name} present {Time}");
        settings.GetSettingValueAsync("Attendance:EmployeePunchSmsTemplate", "", Arg.Any<CancellationToken>()).Returns("Emp {Name} present {Time}");
        settings.GetSettingValueAsync("Attendance:FallbackPunchSmsTemplate", "", Arg.Any<CancellationToken>()).Returns("Present {Time}");

        attRepo.BulkInsertPunchesIdempotentAsync(Arg.Any<IReadOnlyList<PunchEventDto>>(), Arg.Any<CancellationToken>())
            .Returns((2, 0));
        attRepo.HasDailyPunchSmsBeenSentAsync("11005555", Arg.Any<DateTime>(), 1, Arg.Any<CancellationToken>()).Returns(false);
        attRepo.FindPersonContactByEnrollmentAsync("11005555", "1100", "2200", Arg.Any<CancellationToken>())
            .Returns(new PersonContactInfo("11005555", "Student", "Rayan", "01799999999", null));

        var today = DateTime.UtcNow.Date;
        var oldDate = today.AddDays(-10);

        var svc = new AttendanceIngestionService(attRepo, outboxRepo, settings, new TemplateRenderer());
        var res = await svc.IngestBatchAsync(new PunchBatchRequest([
            new PunchEventDto(1, 11004444, 1, 0, oldDate, new TimeSpan(8, 0, 0), 0),
            new PunchEventDto(1, 11005555, 1, 0, today, new TimeSpan(8, 5, 0), 0)
        ]));

        res.InsertedCount.Should().Be(2);
        res.QueuedSmsCount.Should().Be(1);
        await outboxRepo.Received(1).EnqueueAsync(Arg.Is<NotificationOutbox>(o => o.Recipient == "01799999999"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OutboxProcessor_MarksFailedWithBackoff_WhenSmsFails()
    {
        var outboxRepo = Substitute.For<IOutboxRepository>();
        var attRepo = Substitute.For<IAttendanceRepository>();
        var smsSvc = Substitute.For<ISmsNotificationService>();
        var emailSvc = Substitute.For<IEmailService>();
        var settings = Substitute.For<ISettingsService>();

        settings.GetIntSettingAsync("System:OutboxBatchSize", 100, Arg.Any<CancellationToken>()).Returns(100);
        outboxRepo.DequeuePendingBatchAsync(100, Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns([
            new NotificationOutbox
            {
                OutboxId = 77,
                Channel = NotificationChannel.Sms,
                Recipient = "01700000000",
                Body = "Test",
                RetryCount = 0,
                MaxRetries = 5,
                IdempotencyKey = "k77"
            }
        ]);
        smsSvc.SendSmsAsync(Arg.Any<SmsSendRequest>(), Arg.Any<CancellationToken>())
            .Returns(new SmsSendResult(false, false, null, "Gateway Timeout", 504, "AlphaNet"));

        var proc = new OutboxProcessorService(outboxRepo, attRepo, smsSvc, emailSvc, settings);
        var count = await proc.ProcessPendingBatchAsync();

        count.Should().Be(1);
        await outboxRepo.Received(1).MarkCompletedAsync(77, OutboxStatus.Failed, "Gateway Timeout", Arg.Is<DateTime?>(d => d.HasValue), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void NotificationSafetyGuard_NormalizesBangladeshiNumbers_AndRejectsUnlisted()
    {
        NotificationSafetyGuard.IsSmsAllowed("01670319232", "8801670319232").Should().BeTrue();
        NotificationSafetyGuard.IsSmsAllowed("+8801670319232", "01670319232").Should().BeTrue();
        NotificationSafetyGuard.IsSmsAllowed("01711000000", "01670319232").Should().BeFalse();

        NotificationSafetyGuard.IsEmailAllowed("EliasJaberShafin599@gmail.com", "eliasjabershafin599@gmail.com").Should().BeTrue();
        NotificationSafetyGuard.IsEmailAllowed("parent@example.com", "eliasjabershafin599@gmail.com").Should().BeFalse();
    }

    [Fact]
    public async Task SmsNotificationService_WhitelistOnlyMode_BlocksUnlistedEvenWhenLiveOrBypassed()
    {
        var dueRepo = Substitute.For<IDueRepository>();
        var settings = Substitute.For<ISettingsService>();
        var strategy = Substitute.For<ISmsGatewayStrategy>();
        var logger = Substitute.For<Microsoft.Extensions.Logging.ILogger<BSS.Business.Services.Sms.SmsNotificationService>>();

        settings.GetBoolSettingAsync("Notifications:DryRunMode", true, Arg.Any<CancellationToken>()).Returns(false);
        settings.GetBoolSettingAsync("Notifications:WhitelistOnlyMode", true, Arg.Any<CancellationToken>()).Returns(true);
        settings.GetSettingValueAsync("Notifications:TestSmsRecipient", string.Empty, Arg.Any<CancellationToken>()).Returns("01670319232");
        dueRepo.GetActiveSmsGatewayAsync(Arg.Any<CancellationToken>()).Returns(new BssSmsGatewaySetup { SmsSetupId = 5, GateWayType = 1, Status = true });
        strategy.CanHandle(Arg.Any<BssSmsGatewaySetup>()).Returns(true);
        strategy.SendAsync(Arg.Any<BssSmsGatewaySetup>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new SmsSendResult(true, false, "m1", "Success!", 0, "AlphaNet"));

        var svc = new BSS.Business.Services.Sms.SmsNotificationService(dueRepo, settings, [strategy], logger);

        var blocked = await svc.SendSmsAsync(new SmsSendRequest("01800000000", "Parent msg", "Due", "S1", "k1"));
        blocked.Success.Should().BeFalse();
        blocked.ErrorCode.Should().Be(403);
        await strategy.DidNotReceive().SendAsync(Arg.Any<BssSmsGatewaySetup>(), "01800000000", Arg.Any<string>(), Arg.Any<CancellationToken>());

        var allowed = await svc.SendSmsAsync(new SmsSendRequest("01670319232", "Test msg", "Test", "T1", "k2", BypassDryRun: true));
        allowed.Success.Should().BeTrue();
        await strategy.Received(1).SendAsync(Arg.Any<BssSmsGatewaySetup>(), "01670319232", "Test msg", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NotificationTestService_UseActualData_BuildsRealTablesAndCsv_AndDispatchesOncePerChannel()
    {
        var settings = Substitute.For<ISettingsService>();
        var smsSvc = Substitute.For<ISmsNotificationService>();
        var emailSvc = Substitute.For<IEmailService>();
        var colReports = Substitute.For<ICollectionReportService>();
        var dueReports = Substitute.For<IDueListReportService>();
        var colRepo = Substitute.For<ICollectionRepository>();
        var csv = new CsvExportService();
        var renderer = new TemplateRenderer();
        var logger = Substitute.For<Microsoft.Extensions.Logging.ILogger<NotificationTestService>>();

        settings.GetSettingValueAsync("Notifications:TestSmsRecipient", string.Empty, Arg.Any<CancellationToken>()).Returns("01670319232");
        settings.GetSettingValueAsync("Notifications:TestEmailRecipient", string.Empty, Arg.Any<CancellationToken>()).Returns("eliasjabershafin599@gmail.com");
        settings.GetSettingValueAsync("System:TimeZoneId", "Asia/Dhaka", Arg.Any<CancellationToken>()).Returns("Asia/Dhaka");
        settings.GetSettingValueAsync("Collection:DailyAlertFlexShortValue", "dailycollectionalert", Arg.Any<CancellationToken>()).Returns("dailycollectionalert");
        settings.GetSettingValueAsync("Collection:MonthlyAlertFlexShortValue", "monthlycollectionalert", Arg.Any<CancellationToken>()).Returns("monthlycollectionalert");
        settings.GetSettingValueAsync("DueList:CsvFileName", "DueList.csv", Arg.Any<CancellationToken>()).Returns("DueList.csv");

        colReports.PreviewDailyAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(
            new CollectionSummaryDto("Daily", "02-Dec-2026", 162680m, 11008m, 151672m, 15, 14,
                [new CollectionLineDto("TF", "Tuition Fee", 162680m, 11008m, 151672m, 15)]));
        colReports.PreviewMonthlyAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
            new CollectionSummaryDto("Monthly", "December-2026", 940450m, 39645m, 900805m, 86, 58,
                [new CollectionLineDto("TF", "Tuition Fee", 940450m, 39645m, 900805m, 86)]));
        dueReports.GenerateReportAsync(Arg.Any<CancellationToken>()).Returns(
            new DueListReportDto(1, "July 2026-June 2027", DateTime.UtcNow, 1, 10620m,
                [new ClassWiseDueSummaryDto("Nursery", 1, 1, 10620m)],
                [new DueStudentRowDto("2601", "Ayzal", "01711000000", 10620m, "Nursery", "NOV-26", "DEC-26", 1, 3, 9, "Pearl", "Campus 3", 10620m)]));
        colRepo.ResolveAlertRecipientsAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>(), null, Arg.Any<CancellationToken>())
            .Returns(new RecipientResolutionResult([], [], "Collection ({0}): {1} BDT"));

        smsSvc.SendSmsAsync(Arg.Any<SmsSendRequest>(), Arg.Any<CancellationToken>())
            .Returns(new SmsSendResult(true, false, "99", "Success!", 0, "AlphaNet"));
        emailSvc.SendEmailAsync(Arg.Any<EmailSendRequest>(), Arg.Any<CancellationToken>())
            .Returns(new EmailSendResult(true, false, false, null, "admission@britishstandardschool.edu.bd"));

        var svc = new NotificationTestService(settings, smsSvc, emailSvc, colReports, dueReports, colRepo, csv, renderer, logger);
        var res = await svc.SendSingleTestAsync(new SendTestNotificationRequest(
            SendSms: true, SendEmail: true, UseActualData: true), "admin");

        res.ErrorMessage.Should().BeNull();
        res.AttachmentBytes.Should().BeGreaterThan(50);
        res.SmsTextSent.Should().Contain("151672").And.Contain("900,805").And.Contain("10,620");

        await smsSvc.Received(1).SendSmsAsync(
            Arg.Is<SmsSendRequest>(r => r.RecipientNumber == "01670319232" && r.BypassDryRun),
            Arg.Any<CancellationToken>());
        await emailSvc.Received(1).SendEmailAsync(
            Arg.Is<EmailSendRequest>(r =>
                r.To.Single() == "eliasjabershafin599@gmail.com" &&
                r.Cc.Count == 0 &&
                r.BypassDryRun &&
                r.Attachments != null &&
                r.Attachments.Single().FileName == "DueList.csv" &&
                r.HtmlBody.Contains("Daily Collection") &&
                r.HtmlBody.Contains("Tuition Fee Due Summary")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NotificationTestService_SimulateOnly_DoesNotBypassDryRun()
    {
        var settings = Substitute.For<ISettingsService>();
        var smsSvc = Substitute.For<ISmsNotificationService>();
        var emailSvc = Substitute.For<IEmailService>();
        var colReports = Substitute.For<ICollectionReportService>();
        var dueReports = Substitute.For<IDueListReportService>();
        var colRepo = Substitute.For<ICollectionRepository>();
        var csv = new CsvExportService();
        var renderer = new TemplateRenderer();
        var logger = Substitute.For<Microsoft.Extensions.Logging.ILogger<NotificationTestService>>();

        settings.GetSettingValueAsync("Notifications:TestSmsRecipient", string.Empty, Arg.Any<CancellationToken>()).Returns("01670319232");
        settings.GetSettingValueAsync("Notifications:TestEmailRecipient", string.Empty, Arg.Any<CancellationToken>()).Returns("eliasjabershafin599@gmail.com");
        settings.GetSettingValueAsync("System:TimeZoneId", "Asia/Dhaka", Arg.Any<CancellationToken>()).Returns("Asia/Dhaka");

        smsSvc.SendSmsAsync(Arg.Any<SmsSendRequest>(), Arg.Any<CancellationToken>())
            .Returns(new SmsSendResult(true, true, "dry-1", "Success!", 0, "AlphaNet"));
        emailSvc.SendEmailAsync(Arg.Any<EmailSendRequest>(), Arg.Any<CancellationToken>())
            .Returns(new EmailSendResult(true, false, true, null));

        var svc = new NotificationTestService(settings, smsSvc, emailSvc, colReports, dueReports, colRepo, csv, renderer, logger);
        var res = await svc.SendSingleTestAsync(new SendTestNotificationRequest(
            SendSms: true, SendEmail: true, UseActualData: false, SimulateOnly: true), "admin");

        res.ErrorMessage.Should().BeNull();
        res.SmsResult!.IsDryRun.Should().BeTrue();
        res.EmailResult!.IsDryRun.Should().BeTrue();
        await smsSvc.Received(1).SendSmsAsync(Arg.Is<SmsSendRequest>(r => !r.BypassDryRun), Arg.Any<CancellationToken>());
        await emailSvc.Received(1).SendEmailAsync(Arg.Is<EmailSendRequest>(r => !r.BypassDryRun), Arg.Any<CancellationToken>());
    }
}
