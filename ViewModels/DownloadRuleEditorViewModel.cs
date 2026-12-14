using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EasySCP.Localization;
using EasySCP.Models;
using EasySCP.Services;

namespace EasySCP.ViewModels;

public sealed record ScheduleTypeOption(string Value, string Label)
{
    public override string ToString() => Label;
}

public partial class DownloadRuleEditorViewModel : ObservableObject
{
    private readonly string _id;
    private readonly string _vpsId;
    private readonly DateTimeOffset? _lastRunAt;
    private readonly string? _lastStatus;

    [ObservableProperty]
    private string _ruleName;

    [ObservableProperty]
    private string _remoteDirectory;

    [ObservableProperty]
    private string _fileNamePattern;

    [ObservableProperty]
    private string _localDownloadDirectory;

    [ObservableProperty]
    private bool _overwriteExisting;

    [ObservableProperty]
    private bool _isEnabled;

    [ObservableProperty]
    private bool _isAutoScheduleEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIntervalSchedule))]
    [NotifyPropertyChangedFor(nameof(IsDailySchedule))]
    [NotifyPropertyChangedFor(nameof(IsWeeklySchedule))]
    private ScheduleTypeOption _selectedScheduleType;

    [ObservableProperty]
    private string _intervalMinutesText;

    [ObservableProperty]
    private string _dailyTimeOfDay;

    [ObservableProperty]
    private bool _monday;

    [ObservableProperty]
    private bool _tuesday;

    [ObservableProperty]
    private bool _wednesday;

    [ObservableProperty]
    private bool _thursday;

    [ObservableProperty]
    private bool _friday;

    [ObservableProperty]
    private bool _saturday;

    [ObservableProperty]
    private bool _sunday;

    [ObservableProperty]
    private bool _catchUpWhenAppOpens;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    public DownloadRuleEditorViewModel(DownloadRuleConfig? existing, string vpsId)
    {
        _id = existing?.Id ?? Guid.NewGuid().ToString("N");
        _vpsId = existing?.VpsId ?? vpsId;
        _lastRunAt = existing?.LastRunAt;
        _lastStatus = existing?.LastStatus;

        _ruleName = existing?.RuleName ?? string.Empty;
        _remoteDirectory = existing?.RemoteDirectory ?? string.Empty;
        _fileNamePattern = existing?.FileNamePattern ?? string.Empty;
        _localDownloadDirectory = existing?.LocalDownloadDirectory ?? string.Empty;
        _overwriteExisting = existing?.OverwriteExisting ?? false;
        _isEnabled = existing?.IsEnabled ?? true;

        var schedule = existing?.Schedule ?? new ScheduleConfig();
        _isAutoScheduleEnabled = schedule.IsAutoScheduleEnabled;
        _intervalMinutesText = (schedule.IntervalMinutes ?? 60).ToString();
        _dailyTimeOfDay = schedule.DailyTimeOfDay ?? "01:00";
        _catchUpWhenAppOpens = schedule.CatchUpWhenAppOpens;
        _monday = schedule.DaysOfWeek.Contains(DayOfWeek.Monday);
        _tuesday = schedule.DaysOfWeek.Contains(DayOfWeek.Tuesday);
        _wednesday = schedule.DaysOfWeek.Contains(DayOfWeek.Wednesday);
        _thursday = schedule.DaysOfWeek.Contains(DayOfWeek.Thursday);
        _friday = schedule.DaysOfWeek.Contains(DayOfWeek.Friday);
        _saturday = schedule.DaysOfWeek.Contains(DayOfWeek.Saturday);
        _sunday = schedule.DaysOfWeek.Contains(DayOfWeek.Sunday);

        var type = string.IsNullOrWhiteSpace(schedule.IntervalType)
            ? ScheduleConfig.TypeIntervalMinutes
            : schedule.IntervalType;
        _selectedScheduleType = ScheduleTypes.FirstOrDefault(option => option.Value == type)
                                ?? ScheduleTypes[0];
    }

    public event EventHandler<bool>? CloseRequested;

    public IReadOnlyList<ScheduleTypeOption> ScheduleTypes { get; } =
    [
        new(ScheduleConfig.TypeIntervalMinutes, LocalizationService.Instance["Schedule_TypeInterval"]),
        new(ScheduleConfig.TypeDailyAtTime, LocalizationService.Instance["Schedule_TypeDaily"]),
        new(ScheduleConfig.TypeWeeklyAtTime, LocalizationService.Instance["Schedule_TypeWeekly"])
    ];

    public bool IsIntervalSchedule => SelectedScheduleType.Value == ScheduleConfig.TypeIntervalMinutes;

    public bool IsDailySchedule => SelectedScheduleType.Value == ScheduleConfig.TypeDailyAtTime;

    public bool IsWeeklySchedule => SelectedScheduleType.Value == ScheduleConfig.TypeWeeklyAtTime;

    public bool IsEditing => !string.IsNullOrWhiteSpace(RuleName);

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public DownloadRuleConfig BuildRule()
    {
        return new DownloadRuleConfig
        {
            Id = _id,
            VpsId = _vpsId,
            RuleName = RuleName.Trim(),
            RemoteDirectory = RemoteDirectory.Trim(),
            FileNamePattern = FileNamePattern.Trim(),
            LocalDownloadDirectory = PathHelper.ExpandUserHome(LocalDownloadDirectory),
            OverwriteExisting = OverwriteExisting,
            IsEnabled = IsEnabled,
            Schedule = BuildSchedule(),
            LastRunAt = _lastRunAt,
            LastStatus = _lastStatus
        };
    }

    [RelayCommand]
    private void Save()
    {
        ErrorMessage = Validate();
        if (ErrorMessage is not null)
        {
            return;
        }

        CloseRequested?.Invoke(this, true);
    }

    private ScheduleConfig BuildSchedule()
    {
        return new ScheduleConfig
        {
            IsAutoScheduleEnabled = IsAutoScheduleEnabled,
            IntervalType = SelectedScheduleType.Value,
            IntervalMinutes = int.TryParse(IntervalMinutesText.Trim(), out var interval) ? interval : 60,
            DailyTimeOfDay = DailyTimeOfDay.Trim(),
            DaysOfWeek = BuildSelectedDays(),
            CatchUpWhenAppOpens = CatchUpWhenAppOpens
        };
    }

    private List<DayOfWeek> BuildSelectedDays()
    {
        var days = new List<DayOfWeek>();
        if (Monday) days.Add(DayOfWeek.Monday);
        if (Tuesday) days.Add(DayOfWeek.Tuesday);
        if (Wednesday) days.Add(DayOfWeek.Wednesday);
        if (Thursday) days.Add(DayOfWeek.Thursday);
        if (Friday) days.Add(DayOfWeek.Friday);
        if (Saturday) days.Add(DayOfWeek.Saturday);
        if (Sunday) days.Add(DayOfWeek.Sunday);
        return days;
    }

    private string? Validate()
    {
        if (string.IsNullOrWhiteSpace(RuleName))
        {
            return LocalizationService.Instance["RuleEditor_ErrorNameRequired"];
        }

        if (string.IsNullOrWhiteSpace(RemoteDirectory))
        {
            return LocalizationService.Instance["RuleEditor_ErrorRemoteRequired"];
        }

        if (string.IsNullOrWhiteSpace(FileNamePattern))
        {
            return LocalizationService.Instance["RuleEditor_ErrorPatternRequired"];
        }

        if (string.IsNullOrWhiteSpace(LocalDownloadDirectory))
        {
            return LocalizationService.Instance["RuleEditor_ErrorLocalFolderRequired"];
        }

        if (!IsAutoScheduleEnabled)
        {
            return null;
        }

        if (IsIntervalSchedule &&
            (!int.TryParse(IntervalMinutesText.Trim(), out var minutes) || minutes < 1))
        {
            return LocalizationService.Instance["RuleEditor_ErrorIntervalMin"];
        }

        if ((IsDailySchedule || IsWeeklySchedule) &&
            ScheduleCalculator.ParseTimeOfDay(DailyTimeOfDay) is null)
        {
            return LocalizationService.Instance["RuleEditor_ErrorTimeFormat"];
        }

        if (IsWeeklySchedule && BuildSelectedDays().Count == 0)
        {
            return LocalizationService.Instance["RuleEditor_ErrorSelectDay"];
        }

        return null;
    }
}
