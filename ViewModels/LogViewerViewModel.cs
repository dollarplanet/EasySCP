using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EasySCP.Models;

namespace EasySCP.ViewModels;

public partial class LogViewerViewModel : ObservableObject
{
    private readonly IReadOnlyList<TransferLogRecord> _allLogs;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _selectedStatus = "Semua";

    public LogViewerViewModel(IReadOnlyList<TransferLogRecord> logs)
    {
        _allLogs = logs;
        Refresh();
    }

    public ObservableCollection<TransferLogRecord> Items { get; } = new();

    public IReadOnlyList<string> StatusOptions { get; } = ["Semua", "Sukses", "Gagal", "Dilewati"];

    public string SummaryText => $"{Items.Count} dari {_allLogs.Count} entri log";

    public bool HasItems => Items.Count > 0;

    public bool HasNoItems => Items.Count == 0;

    partial void OnSearchTextChanged(string value) => Refresh();

    partial void OnSelectedStatusChanged(string value) => Refresh();

    private void Refresh()
    {
        var search = SearchText?.Trim() ?? string.Empty;
        var status = SelectedStatus ?? "Semua";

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

            return status switch
            {
                "Sukses" => log.Status == TransferStatus.Success,
                "Gagal" => log.Status == TransferStatus.Failed,
                "Dilewati" => log.Status == TransferStatus.Skipped,
                _ => true
            };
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
