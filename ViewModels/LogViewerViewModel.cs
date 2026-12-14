using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EasySCP.Localization;
using EasySCP.Models;

namespace EasySCP.ViewModels;

public sealed record LogStatusFilter(string? Status, string Label)
{
    public override string ToString() => Label;
}

public partial class LogViewerViewModel : ObservableObject
{
    private readonly IReadOnlyList<TransferLogRecord> _allLogs;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private LogStatusFilter _selectedStatus;

    public LogViewerViewModel(IReadOnlyList<TransferLogRecord> logs)
    {
        _allLogs = logs;
        StatusOptions =
        [
            new(null, LocalizationService.Instance["LogViewer_FilterAll"]),
            new(TransferStatus.Success, LocalizationService.Instance["Status_Success"]),
            new(TransferStatus.Failed, LocalizationService.Instance["Status_Failed"]),
            new(TransferStatus.Skipped, LocalizationService.Instance["Status_Skipped"])
        ];
        _selectedStatus = StatusOptions[0];
        Refresh();
    }

    public ObservableCollection<TransferLogRecord> Items { get; } = new();

    public IReadOnlyList<LogStatusFilter> StatusOptions { get; }

    public string SummaryText => LocalizationService.Instance.Format(
        "LogViewer_Summary",
        Items.Count,
        _allLogs.Count);

    public bool HasItems => Items.Count > 0;

    public bool HasNoItems => Items.Count == 0;

    partial void OnSearchTextChanged(string value) => Refresh();

    partial void OnSelectedStatusChanged(LogStatusFilter value) => Refresh();

    private void Refresh()
    {
        var search = SearchText?.Trim() ?? string.Empty;
        var status = SelectedStatus?.Status;

        var filtered = _allLogs.Where(log =>
        {
            if (!string.IsNullOrEmpty(search) &&
                !Contains(log.VpsName, search) &&
                !Contains(log.RuleName, search) &&
                !Contains(log.RemoteFilePath, search) &&
                !Contains(log.LocalFilePath, search) &&
                !Contains(log.Message, search))
            {
                return false;
            }

            return status is null || log.Status == status;
        });

        Items.Clear();
        foreach (var log in filtered)
        {
            Items.Add(log);
        }

        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(HasNoItems));
    }

    private static bool Contains(string? value, string search)
    {
        return value?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
    }
}
