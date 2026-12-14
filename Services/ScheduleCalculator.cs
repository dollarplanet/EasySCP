using System.Globalization;
using EasySCP.Models;

namespace EasySCP.Services;

public static class ScheduleCalculator
{
    private static readonly DayOfWeek[] OrderedDays =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    ];

    private static readonly Dictionary<DayOfWeek, string> DayLabels = new()
    {
        [DayOfWeek.Monday] = "Sen",
        [DayOfWeek.Tuesday] = "Sel",
        [DayOfWeek.Wednesday] = "Rab",
        [DayOfWeek.Thursday] = "Kam",
        [DayOfWeek.Friday] = "Jum",
        [DayOfWeek.Saturday] = "Sab",
        [DayOfWeek.Sunday] = "Min"
    };

    public static bool IsDue(
        ScheduleConfig schedule,
        DateTimeOffset? lastRunAt,
        DateTimeOffset now,
        DateTimeOffset appStartedAt)
    {
        if (schedule is null || !schedule.IsAutoScheduleEnabled)
        {
            return false;
        }

        return schedule.IntervalType switch
        {
            ScheduleConfig.TypeDailyAtTime => IsCalendarScheduleDue(
                GetLatestDailyOccurrence(schedule, now),
                lastRunAt,
                schedule.CatchUpWhenAppOpens,
                appStartedAt),
            ScheduleConfig.TypeWeeklyAtTime => IsCalendarScheduleDue(
                GetLatestWeeklyOccurrence(schedule, now),
                lastRunAt,
                schedule.CatchUpWhenAppOpens,
                appStartedAt),
            _ => IsIntervalDue(schedule, lastRunAt, now)
        };
    }

    public static DateTimeOffset? GetLatestDailyOccurrence(ScheduleConfig schedule, DateTimeOffset now)
    {
        var time = ParseTimeOfDay(schedule.DailyTimeOfDay);
        if (time is null)
        {
            return null;
        }

        var todayTarget = CreateAtTime(now, time.Value);
        return now >= todayTarget ? todayTarget : todayTarget.AddDays(-1);
    }

    public static DateTimeOffset? GetLatestWeeklyOccurrence(ScheduleConfig schedule, DateTimeOffset now)
    {
        var time = ParseTimeOfDay(schedule.DailyTimeOfDay);
        if (time is null || schedule.DaysOfWeek.Count == 0)
        {
            return null;
        }

        for (var offset = 0; offset <= 7; offset++)
        {
            var day = now.AddDays(-offset);
            if (!schedule.DaysOfWeek.Contains(day.DayOfWeek))
            {
                continue;
            }

            var candidate = CreateAtTime(day, time.Value);
            if (candidate <= now)
            {
                return candidate;
            }
        }

        return null;
    }

    public static TimeSpan? ParseTimeOfDay(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (TimeOnly.TryParseExact(value.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return time.ToTimeSpan();
        }

        if (TimeOnly.TryParseExact(value.Trim(), "H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
        {
            return time.ToTimeSpan();
        }

        return null;
    }

    public static string Describe(ScheduleConfig? schedule)
    {
        if (schedule is null || !schedule.IsAutoScheduleEnabled)
        {
            return "Manual";
        }

        var description = schedule.IntervalType switch
        {
            ScheduleConfig.TypeDailyAtTime =>
                $"Harian {schedule.DailyTimeOfDay ?? "-"}",
            ScheduleConfig.TypeWeeklyAtTime =>
                $"Mingguan {DescribeDays(schedule.DaysOfWeek)} {schedule.DailyTimeOfDay ?? "-"}".Trim(),
            _ => $"Setiap {Math.Max(1, schedule.IntervalMinutes ?? 60)} menit"
        };

        if (schedule.CatchUpWhenAppOpens)
        {
            description += " (catch-up)";
        }

        return description;
    }

    public static string DescribeDays(IEnumerable<DayOfWeek> days)
    {
        var selected = days.Distinct().OrderBy(day => Array.IndexOf(OrderedDays, day)).ToList();
        if (selected.Count == 0)
        {
            return string.Empty;
        }

        if (selected.Count == 7)
        {
            return "setiap hari";
        }

        return string.Join(", ", selected.Select(day => DayLabels[day]));
    }

    private static bool IsIntervalDue(ScheduleConfig schedule, DateTimeOffset? lastRunAt, DateTimeOffset now)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(1, schedule.IntervalMinutes ?? 60));
        return lastRunAt is null || now - lastRunAt.Value >= interval;
    }

    private static bool IsCalendarScheduleDue(
        DateTimeOffset? latestOccurrence,
        DateTimeOffset? lastRunAt,
        bool catchUpWhenAppOpens,
        DateTimeOffset appStartedAt)
    {
        if (latestOccurrence is null)
        {
            return false;
        }

        var missedWhileClosed = latestOccurrence.Value < appStartedAt;
        if (missedWhileClosed && !catchUpWhenAppOpens)
        {
            return false;
        }

        if (lastRunAt is null)
        {
            return true;
        }

        return lastRunAt.Value < latestOccurrence.Value;
    }

    private static DateTimeOffset CreateAtTime(DateTimeOffset reference, TimeSpan time)
    {
        return new DateTimeOffset(
            reference.Year,
            reference.Month,
            reference.Day,
            time.Hours,
            time.Minutes,
            0,
            reference.Offset);
    }
}
