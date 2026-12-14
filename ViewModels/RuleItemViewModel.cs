using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

    public string OverwriteLabel => OverwriteExisting ? "Overwrite: ya" : "Overwrite: tidak";

    public string LastStatusLabel => Rule.LastStatusLabel;

    public string LastRunText => Rule.LastRunAt is null
        ? "Belum pernah dijalankan"
        : $"Terakhir: {Rule.LastRunAt.Value.LocalDateTime:yyyy-MM-dd HH:mm:ss}";

    public bool IsRunning => Rule.IsRunning;

    public bool IsSuccess => Rule.IsSuccess;

    public bool IsFailed => Rule.IsFailed;

    public bool IsSkipped => Rule.IsSkipped;

    public bool IsNeutral => !IsRunning && !IsSuccess && !IsFailed && !IsSkipped;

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
            _enabledChanged(this, value);
        }
    }

    public string EnabledLabel => IsEnabled ? "Aktif" : "Nonaktif";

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
        OnPropertyChanged(nameof(LastRunText));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsSuccess));
        OnPropertyChanged(nameof(IsFailed));
        OnPropertyChanged(nameof(IsSkipped));
        OnPropertyChanged(nameof(IsNeutral));
        OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(EnabledLabel));
        DownloadCommand.NotifyCanExecuteChanged();
    }
}
