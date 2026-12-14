namespace EasySCP.Models;

public sealed class ScheduleConfig
{
    public const string TypeIntervalMinutes = "IntervalMinutes";
    public const string TypeDailyAtTime = "DailyAtTime";
    public const string TypeWeeklyAtTime = "WeeklyAtTime";

    public bool IsAutoScheduleEnabled { get; set; }

    public string IntervalType { get; set; } = TypeIntervalMinutes;

    public int? IntervalMinutes { get; set; } = 60;

    public string? DailyTimeOfDay { get; set; } = "01:00";

    public List<DayOfWeek> DaysOfWeek { get; set; } = new();

    public bool CatchUpWhenAppOpens { get; set; } = true;

    public ScheduleConfig Clone()
    {
        return new ScheduleConfig
        {
            IsAutoScheduleEnabled = IsAutoScheduleEnabled,
            IntervalType = IntervalType,
            IntervalMinutes = IntervalMinutes,
            DailyTimeOfDay = DailyTimeOfDay,
            DaysOfWeek = new List<DayOfWeek>(DaysOfWeek),
            CatchUpWhenAppOpens = CatchUpWhenAppOpens
        };
    }
}
