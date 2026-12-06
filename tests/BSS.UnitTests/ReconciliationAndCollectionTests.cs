using BSS.Business.Services;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using FluentAssertions;
using NSubstitute;

namespace BSS.UnitTests;

public class ReconciliationAndCollectionTests
{
    [Fact]
    public async Task ReconcileAsync_CreatesFreshRowsPerDay_WithInAndOutTimes()
    {
        var attRepo = Substitute.For<IAttendanceRepository>();
        var settings = Substitute.For<ISettingsService>();
        var settingsRepo = Substitute.For<ISettingsRepository>();
        var outboxRepo = Substitute.For<IOutboxRepository>();

        settings.GetSettingValueAsync("System:TimeZoneId", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("UTC");
        settings.IsServiceActiveAsync("attendancedataprocess", Arg.Any<CancellationToken>()).Returns(true);
        settings.GetIntSettingAsync("Attendance:ReconciliationLookbackDays", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(31);
        settings.GetIntSettingAsync("Attendance:ReconciliationBatchSize", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(2000);
        settings.GetSettingValueAsync("Attendance:EmployeePrefix", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("2200");
        settings.GetIntSettingAsync("Attendance:LateGraceMinutes", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(0);

        attRepo.GetActiveEmployeesAsync(Arg.Any<CancellationToken>()).Returns([
            new HrEmployee { EmpHeaderId = 5, EmpId = "EMP0123", EmpFirstName = "A", StartTime = "08:00", EndTime = "16:00", Status = true }
        ]);
        attRepo.GetActiveShiftsAsync(Arg.Any<CancellationToken>()).Returns([]);
        attRepo.GetActiveEmployeeShiftsAsync(Arg.Any<CancellationToken>()).Returns([]);
        attRepo.GetActiveExceptionShiftsAsync(Arg.Any<CancellationToken>()).Returns([]);

        var d1 = new DateTime(2026, 11, 20);
        var d2 = new DateTime(2026, 11, 21);
        attRepo.GetUnsyncedPunchesAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), "2200", 2000, Arg.Any<CancellationToken>())
            .Returns([
                new BssAttendanceZk { AttendaceId = 1, EnrollmentNumber = 22000123, MachineNumber = 1, PunchDate = d1, PunchTime = new TimeSpan(8, 10, 0), VerifyMethod = 1 },
                new BssAttendanceZk { AttendaceId = 2, EnrollmentNumber = 22000123, MachineNumber = 1, PunchDate = d1, PunchTime = new TimeSpan(16, 5, 0), VerifyMethod = 1 },
                new BssAttendanceZk { AttendaceId = 3, EnrollmentNumber = 22000123, MachineNumber = 1, PunchDate = d2, PunchTime = new TimeSpan(7, 55, 0), VerifyMethod = 1 }
            ]);

        IReadOnlyList<BssAttendanceEmployee>? captured = null;
        attRepo.UpsertEmployeeAttendanceAndMarkSyncedAsync(
            Arg.Do<IReadOnlyList<BssAttendanceEmployee>>(r => captured = r),
            Arg.Any<IReadOnlyList<int>>(),
            Arg.Any<CancellationToken>())
            .Returns(2);

        var svc = new AttendanceReconciliationService(attRepo, settings, settingsRepo, outboxRepo);
        var res = await svc.ReconcileAsync(new ReconciliationRequest(d1, d2));

        res.EmployeeRowsUpserted.Should().Be(2);
        res.PunchesMarkedSynced.Should().Be(3);
        captured.Should().NotBeNull();
        captured!.Should().HaveCount(2);
        captured![0].InTime.Should().Be("08:10");
        captured[0].OutTime.Should().Be("16:05");
        captured[1].InTime.Should().Be("07:55");
        captured[1].OutTime.Should().BeNull();
    }

    [Fact]
    public void CollectionAggregate_FiltersZeroRowsInMonthlyAndDaily()
    {
        var raw = new List<RawCollectionRow>
        {
            new("361", "Tuition Fee", 5000m, 500m, 101),
            new("362", "Zero Entry", 0m, 0m, 102),
            new("361", "Tuition Fee", 3000m, 0m, 103)
        };

        var summary = CollectionReportService.Aggregate("Monthly", "November-2026", raw);

        summary.Breakdown.Should().HaveCount(1);
        summary.Breakdown[0].ReceiveTypeName.Should().Be("Tuition Fee");
        summary.TotalBillAmount.Should().Be(8000m);
        summary.TotalDiscountAmount.Should().Be(500m);
        summary.TotalNetReceived.Should().Be(7500m);
        summary.UniqueStudentCount.Should().Be(3);
    }

    [Fact]
    public async Task CollectionReport_WhenServiceDisabled_DoesNotThrowNullReference()
    {
        var colRepo = Substitute.For<ICollectionRepository>();
        var settings = Substitute.For<ISettingsService>();
        var settingsRepo = Substitute.For<ISettingsRepository>();
        var outboxRepo = Substitute.For<IOutboxRepository>();
        var emailSvc = Substitute.For<IEmailService>();
        var smsSvc = Substitute.For<ISmsNotificationService>();

        settings.GetServiceSettingByShortNameAsync("dailymonthlycollection", Arg.Any<CancellationToken>())
            .Returns((BssServiceSetting?)null);

        var svc = new CollectionReportService(colRepo, settings, settingsRepo, outboxRepo, emailSvc, smsSvc, new TemplateRenderer());
        var res = await svc.RunDailyAndNotifyAsync(DateTime.Today);

        res.Executed.Should().BeFalse();
        res.Status.Should().Be("SkippedDisabled");
    }
}
