using EasySCP.Models;
using EasySCP.Services;

namespace EasySCP.Tests;

public sealed class ScheduleCalculatorTests
{
    private static readonly DateTimeOffset MondayMorning =
        new(2026, 12, 14, 8, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public void Interval_RunsImmediatelyWhenNeverRun()
    {
        var schedule = new ScheduleConfig
        {
            IsAutoScheduleEnabled = true,
            IntervalType = ScheduleConfig.TypeIntervalMinutes,
            IntervalMinutes = 60
        };

        Assert.True(ScheduleCalculator.IsDue(schedule, null, MondayMorning, MondayMorning));
    }

    [Fact]
    public void Interval_WaitsUntilIntervalElapsed()
    {
        var schedule = new ScheduleConfig
        {
            IsAutoScheduleEnabled = true,
            IntervalType = ScheduleConfig.TypeIntervalMinutes,
            IntervalMinutes = 60
        };
        var lastRun = MondayMorning.AddMinutes(-30);

        Assert.False(ScheduleCalculator.IsDue(schedule, lastRun, MondayMorning, MondayMorning));
        Assert.True(ScheduleCalculator.IsDue(
            schedule,
            lastRun,
            MondayMorning.AddMinutes(31),
            MondayMorning));
    }

    [Fact]
    public void DisabledSchedule_IsNeverDue()
    {
        var schedule = new ScheduleConfig { IsAutoScheduleEnabled = false };

        Assert.False(ScheduleCalculator.IsDue(schedule, null, MondayMorning, MondayMorning));
    }

    [Fact]
    public void Daily_RunsWhenOccurrenceHappensWhileAppIsOpen()
    {
        var schedule = new ScheduleConfig
        {
            IsAutoScheduleEnabled = true,
            IntervalType = ScheduleConfig.TypeDailyAtTime,
            DailyTimeOfDay = "09:00",
            CatchUpWhenAppOpens = false
        };

        var now = MondayMorning.AddHours(2);
        var appStarted = MondayMorning.AddMinutes(30);

        Assert.True(ScheduleCalculator.IsDue(schedule, null, now, appStarted));
    }

    [Fact]
    public void Daily_DoesNotCatchUpWhenDisabled()
    {
        var schedule = new ScheduleConfig
        {
            IsAutoScheduleEnabled = true,
            IntervalType = ScheduleConfig.TypeDailyAtTime,
            DailyTimeOfDay = "02:00",
            CatchUpWhenAppOpens = false
        };

        var now = MondayMorning.AddHours(3);
        var appStarted = MondayMorning.AddHours(1);

        Assert.False(ScheduleCalculator.IsDue(schedule, null, now, appStarted));
    }

    [Fact]
    public void Daily_CatchesUpWhenEnabled()
    {
        var schedule = new ScheduleConfig
        {
            IsAutoScheduleEnabled = true,
            IntervalType = ScheduleConfig.TypeDailyAtTime,
            DailyTimeOfDay = "02:00",
            CatchUpWhenAppOpens = true
        };

        var now = MondayMorning.AddHours(3);
        var appStarted = MondayMorning.AddHours(1);

        Assert.True(ScheduleCalculator.IsDue(schedule, null, now, appStarted));
    }

    [Fact]
    public void Daily_DoesNotRunTwiceForTheSameOccurrence()
    {
        var schedule = new ScheduleConfig
        {
            IsAutoScheduleEnabled = true,
            IntervalType = ScheduleConfig.TypeDailyAtTime,
            DailyTimeOfDay = "02:00",
            CatchUpWhenAppOpens = true
        };

        var now = MondayMorning.AddHours(4);
        var appStarted = MondayMorning.AddHours(1);
        var alreadyRanToday = MondayMorning.AddHours(2).AddMinutes(1);

        Assert.False(ScheduleCalculator.IsDue(schedule, alreadyRanToday, now, appStarted));
    }

    [Fact]
    public void Weekly_RunsOnSelectedDay()
    {
        var schedule = new ScheduleConfig
        {
            IsAutoScheduleEnabled = true,
            IntervalType = ScheduleConfig.TypeWeeklyAtTime,
            DailyTimeOfDay = "07:30",
            DaysOfWeek = [DayOfWeek.Monday],
            CatchUpWhenAppOpens = false
        };

        var now = MondayMorning.AddHours(1);
        var appStarted = MondayMorning.AddHours(-1);

        Assert.True(ScheduleCalculator.IsDue(schedule, null, now, appStarted));
    }

    [Fact]
    public void Weekly_IgnoresUnselectedDays()
    {
        var schedule = new ScheduleConfig
        {
            IsAutoScheduleEnabled = true,
            IntervalType = ScheduleConfig.TypeWeeklyAtTime,
            DailyTimeOfDay = "07:30",
            DaysOfWeek = [DayOfWeek.Friday],
            CatchUpWhenAppOpens = false
        };

        var now = MondayMorning.AddHours(1);
        var appStarted = MondayMorning;

        Assert.False(ScheduleCalculator.IsDue(schedule, null, now, appStarted));
    }

    [Theory]
    [InlineData("01:15", 1, 15)]
    [InlineData("1:15", 1, 15)]
    [InlineData("23:59", 23, 59)]
    public void ParseTimeOfDay_AcceptsExpectedFormats(string value, int hours, int minutes)
    {
        var parsed = ScheduleCalculator.ParseTimeOfDay(value);

        Assert.Equal(new TimeSpan(hours, minutes, 0), parsed);
    }

    [Theory]
    [InlineData("24:00")]
    [InlineData("1:5:2")]
    [InlineData("abc")]
    [InlineData("")]
    public void ParseTimeOfDay_RejectsInvalidValues(string value)
    {
        Assert.Null(ScheduleCalculator.ParseTimeOfDay(value));
    }
}
