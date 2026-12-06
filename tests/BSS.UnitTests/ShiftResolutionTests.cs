using BSS.Business.Services;
using BSS.Domain.Entities;
using FluentAssertions;

namespace BSS.UnitTests;

public class ShiftResolutionTests
{
    private static HrEmployee MakeEmployee(string start = "08:00", string end = "16:00") => new()
    {
        EmpHeaderId = 10,
        EmpId = "BSS2201",
        EmpFirstName = "Test",
        StartTime = start,
        EndTime = end,
        Status = true
    };

    [Fact]
    public void ResolveShift_UsesPunchDate_NotTodaysDate_ForExceptionShift()
    {
        var emp = MakeEmployee();
        var punchDate = new DateTime(2026, 11, 10);
        var excepLookup = new Dictionary<int, List<HrExcepShift>>
        {
            [10] =
            [
                new HrExcepShift
                {
                    EmpHeaderId = 10,
                    ShiftDate = punchDate,
                    EffectiveFrom = new DateTime(2026, 11, 9),
                    EffectiveTo = new DateTime(2026, 11, 12),
                    ShiftStartTime = "09:30am",
                    ShiftEndTime = "17:30pm",
                    Status = true
                }
            ]
        };

        var (start, end) = AttendanceReconciliationService.ResolveShiftTimesForDate(
            emp,
            punchDate,
            new Dictionary<int, HrShift>(),
            new Dictionary<int, List<HrEmployeeShift>>(),
            excepLookup);

        start.Should().Be("09:30");
        end.Should().Be("17:30");
    }

    [Fact]
    public void ResolveShift_MultipleAssignedShifts_DoesNotClobberMatchedDay()
    {
        var emp = MakeEmployee("08:00", "16:00");
        var monday = new DateTime(2026, 11, 30); // Monday

        var shiftMap = new Dictionary<int, HrShift>
        {
            [1] = new HrShift { ShiftId = 1, DayOfWeek = "Monday,Tuesday", ShiftStartTime = "07:45", ShiftEndTime = "14:45", Status = true },
            [2] = new HrShift { ShiftId = 2, DayOfWeek = "Friday", ShiftStartTime = "10:00", ShiftEndTime = "13:00", Status = true }
        };
        var empShiftLookup = new Dictionary<int, List<HrEmployeeShift>>
        {
            [10] =
            [
                new HrEmployeeShift { EmpHeaderId = 10, ShiftId = 1, StartDate = monday.AddDays(-5), EndDate = monday.AddDays(5), Status = true },
                new HrEmployeeShift { EmpHeaderId = 10, ShiftId = 2, StartDate = monday.AddDays(-5), EndDate = monday.AddDays(5), Status = true }
            ]
        };

        var (start, end) = AttendanceReconciliationService.ResolveShiftTimesForDate(
            emp, monday, shiftMap, empShiftLookup, new Dictionary<int, List<HrExcepShift>>());

        start.Should().Be("07:45");
        end.Should().Be("14:45");
    }

    [Fact]
    public void CalculateMinutesLate_RespectsGraceMinutes()
    {
        var date = new DateTime(2026, 12, 1);
        AttendanceReconciliationService.CalculateMinutesLate("08:00", "08:12", date, graceMinutes: 5).Should().Be(7);
        AttendanceReconciliationService.CalculateMinutesLate("08:00", "07:50", date, graceMinutes: 0).Should().Be(-10);
    }

    [Fact]
    public void CalculateEarlyLeave_ComputesPositiveMinutesWhenEarly()
    {
        var date = new DateTime(2026, 12, 1);
        AttendanceReconciliationService.CalculateEarlyLeave("16:00", "15:40", date).Should().Be(20);
        AttendanceReconciliationService.CalculateEarlyLeave("16:00", "16:15", date).Should().Be(0);
    }
}
