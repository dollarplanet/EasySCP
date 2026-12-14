using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EasySCP.Localization;
using EasySCP.Models;
using EasySCP.Services;

namespace EasySCP.ViewModels;

public sealed class RuleItemViewModel : ObservableObject
{
    private readonly Func<RuleItemViewModel, Task> _download;
    private readonly Func<RuleItemViewModel, Task> _edit;
    private readonly Func<RuleItemViewModel, Task> _delete;
    private readonly Action<RuleItemViewModel, bool> _enabledChanged;

    public RuleItemViewModel(
        DownloadRuleConfig rule,
        Func<RuleItemViewModel, Task> download,
        Func<RuleItemViewModel, Task> edit,
        Func<RuleItemViewModel, Task> delete,
        Action<RuleItemViewModel, bool> enabledChanged)
    {
        Rule = rule;
        _download = download;
        _edit = edit;
        _delete = delete;
        _enabledChanged = enabledChanged;

        DownloadCommand = new AsyncRelayCommand(() => _download(this), () => !IsRunning);
        EditCommand = new AsyncRelayCommand(() => _edit(this));
        DeleteCommand = new AsyncRelayCommand(() => _delete(this));
    }

    public DownloadRuleConfig Rule { get; }

    public AsyncRelayCommand DownloadCommand { get; }

    public AsyncRelayCommand EditCommand { get; }

    public AsyncRelayCommand DeleteCommand { get; }

    public string RuleName => Rule.RuleName;

    public string RemoteDirectory => Rule.RemoteDirectory;

    public string FileNamePattern => Rule.FileNamePattern;

    public string LocalDownloadDirectory => Rule.LocalDownloadDirectory;

    public string ScheduleSummary => ScheduleCalculator.Describe(Rule.Schedule);

    public bool OverwriteExisting => Rule.OverwriteExisting;

    public string OverwriteLabel => LocalizationService.Instance[
        OverwriteExisting ? "Main_OverwriteYes" : "Main_OverwriteNo"];

    public string LastStatusLabel => Rule.LastStatusLabel;

    public bool HasLastRun => Rule.LastRunAt is not null;

    public string LastRunLabel => HasLastRun
        ? LocalizationService.Instance["Main_LastRunLabel"]
        : LocalizationService.Instance["Main_LastRunNever"];

    public string LastRunTimestamp => Rule.LastRunAt?.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss")
                                      ?? string.Empty;

    public bool IsRunning => Rule.IsRunning;

    public bool IsSuccess => Rule.IsSuccess;

    public bool IsFailed => Rule.IsFailed;

    public bool IsSkipped => Rule.IsSkipped;

    public bool IsNeutral => !IsRunning && !IsSuccess && !IsFailed && !IsSkipped;

    // Status dot state classes. Mutually exclusive so the XAML can apply exactly one.
    public bool DotRunning => IsEnabled && IsRunning;

    public bool DotFailed => IsEnabled && !IsRunning && IsFailed;

    public bool DotSuccess => IsEnabled && !IsRunning && !IsFailed && IsSuccess;

    public bool DotSkipped => IsEnabled && !IsRunning && !IsFailed && !IsSuccess && IsSkipped;

    public bool DotIdle => !DotRunning && !DotFailed && !DotSuccess && !DotSkipped;

    public bool IsEnabled
    {
        get => Rule.IsEnabled;
        set
        {
            if (Rule.IsEnabled == value)
            {
                return;
            }

            Rule.IsEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EnabledLabel));
            RaiseDotStateChanged();
            _enabledChanged(this, value);
        }
    }

    public string EnabledLabel => LocalizationService.Instance[
        IsEnabled ? "Status_Active" : "Status_Inactive"];

    public void Refresh()
    {
        OnPropertyChanged(nameof(RuleName));
        OnPropertyChanged(nameof(RemoteDirectory));
        OnPropertyChanged(nameof(FileNamePattern));
        OnPropertyChanged(nameof(LocalDownloadDirectory));
        OnPropertyChanged(nameof(ScheduleSummary));
        OnPropertyChanged(nameof(OverwriteExisting));
        OnPropertyChanged(nameof(OverwriteLabel));
        OnPropertyChanged(nameof(LastStatusLabel));
        OnPropertyChanged(nameof(HasLastRun));
        OnPropertyChanged(nameof(LastRunLabel));
        OnPropertyChanged(nameof(LastRunTimestamp));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsSuccess));
        OnPropertyChanged(nameof(IsFailed));
        OnPropertyChanged(nameof(IsSkipped));
        OnPropertyChanged(nameof(IsNeutral));
        OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(EnabledLabel));
        RaiseDotStateChanged();
        DownloadCommand.NotifyCanExecuteChanged();
    }

    private void RaiseDotStateChanged()
    {
        OnPropertyChanged(nameof(DotRunning));
        OnPropertyChanged(nameof(DotFailed));
        OnPropertyChanged(nameof(DotSuccess));
        OnPropertyChanged(nameof(DotSkipped));
        OnPropertyChanged(nameof(DotIdle));
    }
}
