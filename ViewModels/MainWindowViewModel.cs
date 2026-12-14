using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EasySCP.Models;
using EasySCP.Services;

namespace EasySCP.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly IConfigStore _configStore;
    private readonly IScpTransferService _transferService;
    private readonly IDialogService _dialogService;
    private DownloadCoordinator? _coordinator;
    private ISchedulerService? _scheduler;
    private AppSettings? _settings;
    private CancellationTokenSource? _lifetimeCancellation;
    private bool _initialized;
    private bool _shutdownComplete;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedVps))]
    [NotifyPropertyChangedFor(nameof(HasNoSelectedVps))]
    private VpsProfile? _selectedVps;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownloadAll))]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = "Memuat konfigurasi...";

    [ObservableProperty]
    private string _schedulerStatus = "Scheduler belum aktif";

    [ObservableProperty]
    private int _selectedPanelTabIndex;

    public MainWindowViewModel(
        IConfigStore configStore,
        IScpTransferService transferService,
        IDialogService dialogService)
    {
        _configStore = configStore;
        _transferService = transferService;
        _dialogService = dialogService;
    }

    public ObservableCollection<VpsProfile> VpsProfiles { get; } = new();

    public ObservableCollection<RuleItemViewModel> Rules { get; } = new();

    public ObservableCollection<TransferLogRecord> Logs { get; } = new();

    public ObservableCollection<TransferProgressItemViewModel> Transfers { get; } = new();

    public bool HasSelectedVps => SelectedVps is not null;

    public bool HasNoSelectedVps => SelectedVps is null;

    public bool HasVpsProfiles => VpsProfiles.Count > 0;

    public bool HasNoVpsProfiles => VpsProfiles.Count == 0;

    public bool HasRules => Rules.Count > 0;

    public bool HasNoRules => Rules.Count == 0;

    public bool HasEnabledRules => Rules.Any(rule => rule.IsEnabled);

    public bool CanDownloadAll => HasEnabledRules && !IsBusy;

    public bool HasLogs => Logs.Count > 0;

    public bool HasNoLogs => Logs.Count == 0;

    public bool HasTransfers => Transfers.Count > 0;

    public bool HasNoTransfers => Transfers.Count == 0;

    public int RunningTransferCount => Transfers.Count(item => item.IsRunning);

    public string VpsCountText => $"{VpsProfiles.Count} VPS terdaftar";

    public string RuleCountText => $"{Rules.Count(r => r.IsEnabled)} rule aktif";

    public string LogCountText => $"{Logs.Count} log";

    public string TransferCountText => $"{RunningTransferCount} berjalan";

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _lifetimeCancellation = new CancellationTokenSource();

        try
        {
            _settings = await _configStore.LoadAsync(_lifetimeCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _settings = new AppSettings();
            StatusMessage = $"Konfigurasi gagal dimuat, memakai konfigurasi kosong: {ex.Message}";
        }

        if (_lifetimeCancellation.IsCancellationRequested)
        {
            return;
        }

        _coordinator = new DownloadCoordinator(_configStore, _transferService, _settings);
        _coordinator.LogAdded += OnLogAdded;
        _coordinator.RuleStatusChanged += OnRuleStatusChanged;
        _coordinator.TransferProgressChanged += OnTransferProgressChanged;
        _coordinator.PersistenceError += OnCoordinatorError;

        foreach (var profile in _settings.VpsProfiles)
        {
            VpsProfiles.Add(profile);
        }

        foreach (var log in _settings.Logs)
        {
            Logs.Add(log);
        }

        SelectedVps = VpsProfiles.FirstOrDefault();

        _scheduler = new AppOpenSchedulerService(_coordinator, _settings.SchedulerTickSeconds);
        _scheduler.Error += OnSchedulerError;
        _scheduler.Start();
        SchedulerStatus = "Scheduler aktif - hanya berjalan selama aplikasi terbuka";

        NotifyVpsStateChanged();
        NotifyRuleStateChanged();
        NotifyLogStateChanged();

        var warning = _configStore.LastLoadWarning;
        StatusMessage = string.IsNullOrWhiteSpace(warning)
            ? "Siap. Pilih VPS untuk melihat dan menjalankan download rule."
            : warning;
    }

    public async Task ShutdownAsync()
    {
        if (_shutdownComplete)
        {
            return;
        }

        _shutdownComplete = true;
        try
        {
            _lifetimeCancellation?.Cancel();
            if (_scheduler is not null)
            {
                await _scheduler.StopAsync();
            }

            if (_coordinator is not null)
            {
                // Let cancelled transfers unwind so their previous status (not the
                // transient "Running" state) is what gets persisted.
                await _coordinator.WaitForIdleAsync(TimeSpan.FromSeconds(10));
                await _coordinator.SaveAsync();
                _coordinator.Dispose();
            }
        }
        catch (Exception)
        {
            // Shutdown should never block closing the window.
        }
        finally
        {
            _lifetimeCancellation?.Dispose();
            _lifetimeCancellation = null;
        }
    }

    [RelayCommand]
    private async Task AddVpsAsync()
    {
        try
        {
            var profile = await _dialogService.ShowVpsEditorAsync(null);
            if (profile is null || _coordinator is null)
            {
                return;
            }

            _coordinator.AddOrUpdateVps(profile);
            VpsProfiles.Add(profile);
            SelectedVps = profile;
            NotifyVpsStateChanged();
            StatusMessage = $"VPS '{profile.Name}' ditambahkan.";
            await SaveAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Gagal menambah VPS: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task EditVpsAsync()
    {
        if (SelectedVps is null || _coordinator is null)
        {
            return;
        }

        try
        {
            var edited = await _dialogService.ShowVpsEditorAsync(SelectedVps.Clone());
            if (edited is null)
            {
                return;
            }

            _coordinator.AddOrUpdateVps(edited);
            var index = VpsProfiles.IndexOf(SelectedVps);
            if (index >= 0)
            {
                VpsProfiles[index] = edited;
            }

            SelectedVps = edited;
            NotifyVpsStateChanged();
            StatusMessage = $"VPS '{edited.Name}' diperbarui.";
            await SaveAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Gagal mengubah VPS: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DeleteVpsAsync()
    {
        if (SelectedVps is null || _coordinator is null)
        {
            return;
        }

        var target = SelectedVps;
        var confirmed = await _dialogService.ConfirmAsync(
            "Hapus VPS",
            $"Hapus VPS '{target.Name}' beserta seluruh download rule miliknya?");
        if (!confirmed)
        {
            return;
        }

        try
        {
            _coordinator.RemoveVps(target.Id);
            VpsProfiles.Remove(target);
            SelectedVps = VpsProfiles.FirstOrDefault();
            NotifyVpsStateChanged();
            NotifyRuleStateChanged();
            StatusMessage = $"VPS '{target.Name}' dihapus.";
            await SaveAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Gagal menghapus VPS: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task TestConnectionAsync()
    {
        if (SelectedVps is null || _coordinator is null)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = $"Menguji koneksi ke {SelectedVps.Host}...";
        try
        {
            var result = await _coordinator.TestConnectionAsync(SelectedVps, LifetimeToken);
            StatusMessage = result.Message;
            await _dialogService.ShowMessageAsync(
                result.Success ? "Koneksi Berhasil" : "Koneksi Gagal",
                result.Message);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Pengujian koneksi dibatalkan.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Pengujian koneksi gagal: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DownloadAllAsync()
    {
        if (SelectedVps is null || _coordinator is null || _settings is null)
        {
            return;
        }

        var vps = SelectedVps;
        var rules = _settings.DownloadRules
            .Where(rule => rule.VpsId == vps.Id && rule.IsEnabled)
            .ToList();

        if (rules.Count == 0)
        {
            StatusMessage = "Tidak ada rule aktif pada VPS ini.";
            return;
        }

        IsBusy = true;
        StatusMessage = $"Mengunduh {rules.Count} rule dari {vps.Name}...";
        try
        {
            var logs = await _coordinator.RunManyAsync(vps, rules, LifetimeToken);
            var success = logs.Count(log => log.Success);
            var skipped = logs.Count(log => log.Status == TransferStatus.Skipped);
            StatusMessage =
                $"Download semua rule selesai: {success} sukses, {skipped} dilewati, {logs.Count - success - skipped} gagal.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Download dibatalkan.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Download semua rule gagal: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task AddRuleAsync()
    {
        if (SelectedVps is null || _coordinator is null)
        {
            return;
        }

        try
        {
            var rule = await _dialogService.ShowRuleEditorAsync(null, SelectedVps.Id);
            if (rule is null)
            {
                return;
            }

            _coordinator.AddOrUpdateRule(rule);
            RefreshRules();
            StatusMessage = $"Rule '{rule.RuleName}' ditambahkan.";
            await SaveAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Gagal menambah rule: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task OpenLogViewerAsync()
    {
        try
        {
            var logs = _coordinator?.GetLogsSnapshot() ?? Logs.ToList();
            await _dialogService.ShowLogViewerAsync(logs);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Gagal membuka log: {ex.Message}";
        }
    }

    private async Task DownloadRuleAsync(RuleItemViewModel item)
    {
        if (_coordinator is null || _settings is null)
        {
            return;
        }

        var vps = _settings.VpsProfiles.FirstOrDefault(profile => profile.Id == item.Rule.VpsId);
        if (vps is null)
        {
            StatusMessage = "VPS untuk rule ini tidak ditemukan.";
            return;
        }

        StatusMessage = $"Menjalankan rule '{item.RuleName}'...";
        try
        {
            var log = await _coordinator.RunRuleAsync(vps, item.Rule, LifetimeToken);
            if (log is null)
            {
                StatusMessage = $"Rule '{item.RuleName}' sedang berjalan.";
                return;
            }

            StatusMessage = $"{item.RuleName}: {log.StatusLabel} - {log.Message}";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Download dibatalkan.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Rule '{item.RuleName}' gagal: {ex.Message}";
        }
    }

    private async Task EditRuleAsync(RuleItemViewModel item)
    {
        if (_coordinator is null)
        {
            return;
        }

        try
        {
            var edited = await _dialogService.ShowRuleEditorAsync(item.Rule.Clone(), item.Rule.VpsId);
            if (edited is null)
            {
                return;
            }

            _coordinator.AddOrUpdateRule(edited);
            RefreshRules();
            StatusMessage = $"Rule '{edited.RuleName}' diperbarui.";
            await SaveAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Gagal mengubah rule: {ex.Message}";
        }
    }

    private async Task DeleteRuleAsync(RuleItemViewModel item)
    {
        if (_coordinator is null)
        {
            return;
        }

        var confirmed = await _dialogService.ConfirmAsync(
            "Hapus Rule",
            $"Hapus download rule '{item.RuleName}'?");
        if (!confirmed)
        {
            return;
        }

        try
        {
            _coordinator.RemoveRule(item.Rule.Id);
            RefreshRules();
            StatusMessage = $"Rule '{item.RuleName}' dihapus.";
            await SaveAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Gagal menghapus rule: {ex.Message}";
        }
    }

    private void RuleEnabledChanged(RuleItemViewModel item, bool isEnabled)
    {
        _coordinator?.SetRuleEnabled(item.Rule.Id, isEnabled);
        StatusMessage = $"Rule '{item.RuleName}' {(isEnabled ? "diaktifkan" : "dinonaktifkan")}.";
        NotifyRuleStateChanged();
        _ = SaveAsync();
    }

    private async Task SaveAsync()
    {
        if (_coordinator is not null)
        {
            await _coordinator.SaveAsync(LifetimeToken);
        }
    }

    private void RefreshRules()
    {
        Rules.Clear();
        if (_settings is not null && SelectedVps is not null)
        {
            foreach (var rule in _settings.DownloadRules.Where(rule => rule.VpsId == SelectedVps.Id))
            {
                Rules.Add(new RuleItemViewModel(
                    rule,
                    DownloadRuleAsync,
                    EditRuleAsync,
                    DeleteRuleAsync,
                    RuleEnabledChanged));
            }
        }

        NotifyRuleStateChanged();
    }

    private void OnLogAdded(object? sender, TransferLogRecord log)
    {
        Dispatcher.UIThread.Post(() =>
        {
            Logs.Insert(0, log);
            var max = Math.Max(10, _settings?.MaxLogEntries ?? 1000);
            while (Logs.Count > max)
            {
                Logs.RemoveAt(Logs.Count - 1);
            }

            NotifyLogStateChanged();
        });
    }

    private void OnRuleStatusChanged(object? sender, RuleStatusChangedEventArgs args)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var item = Rules.FirstOrDefault(rule => rule.Rule.Id == args.RuleId);
            item?.Refresh();
            OnPropertyChanged(nameof(CanDownloadAll));
        });
    }

    private void OnTransferProgressChanged(object? sender, TransferProgressEventArgs args)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var item = Transfers.FirstOrDefault(candidate => candidate.TransferId == args.TransferId);
            switch (args.Phase)
            {
                case TransferProgressPhase.Queued:
                    if (item is not null)
                    {
                        Transfers.Remove(item);
                    }

                    item = new TransferProgressItemViewModel(
                        args.TransferId,
                        args.VpsName,
                        args.RuleName,
                        CancelTransfer);
                    item.Queue(args);
                    Transfers.Insert(0, item);
                    TrimTransfers();
                    SortTransfers();
                    SelectedPanelTabIndex = 1;
                    NotifyTransferStateChanged();
                    break;

                case TransferProgressPhase.Started:
                    if (item is null)
                    {
                        item = new TransferProgressItemViewModel(
                            args.TransferId,
                            args.VpsName,
                            args.RuleName,
                            CancelTransfer);
                        Transfers.Insert(0, item);
                        TrimTransfers();
                    }

                    item.Start(args);
                    SortTransfers();
                    SelectedPanelTabIndex = 1;
                    NotifyTransferStateChanged();
                    break;

                case TransferProgressPhase.Progress:
                    item?.Apply(new TransferProgressInfo(
                        args.TransferId,
                        args.VpsName,
                        args.RuleName,
                        args.FileName,
                        args.BytesTransferred,
                        args.TotalBytes));
                    break;

                case TransferProgressPhase.Finished:
                    item?.Finish(args);
                    SortTransfers();
                    NotifyTransferStateChanged();
                    break;
            }
        });
    }

    private void CancelTransfer(TransferProgressItemViewModel item)
    {
        if (_coordinator is null)
        {
            item.IsCancelling = false;
            return;
        }

        if (_coordinator.CancelTransfer(item.TransferId))
        {
            StatusMessage = $"Membatalkan transfer '{item.RuleName}'...";
        }
        else
        {
            // The transfer already ended before the click landed; do not leave the
            // row stuck on "Membatalkan".
            item.IsCancelling = false;
        }
    }

    private void TrimTransfers()
    {
        const int maxTransfers = 20;
        while (Transfers.Count > maxTransfers)
        {
            var candidate = Transfers.LastOrDefault(transfer => !transfer.IsRunning && !transfer.IsQueued);
            if (candidate is null)
            {
                break;
            }

            Transfers.Remove(candidate);
        }
    }

    private void SortTransfers()
    {
        // Running transfers stay on top, queued ones in the middle and finished
        // ones at the bottom. OrderBy is stable, so recency is preserved inside
        // each group.
        var targetIndex = 0;
        foreach (var item in Transfers.OrderBy(transfer => transfer.SortRank).ToList())
        {
            var currentIndex = Transfers.IndexOf(item);
            if (currentIndex != targetIndex)
            {
                Transfers.Move(currentIndex, targetIndex);
            }

            targetIndex++;
        }
    }

    private void OnCoordinatorError(object? sender, string message)
    {
        Dispatcher.UIThread.Post(() => StatusMessage = message);
    }

    private void OnSchedulerError(object? sender, string message)
    {
        Dispatcher.UIThread.Post(() => StatusMessage = message);
    }

    partial void OnSelectedVpsChanged(VpsProfile? value)
    {
        RefreshRules();
    }

    private void NotifyVpsStateChanged()
    {
        OnPropertyChanged(nameof(HasVpsProfiles));
        OnPropertyChanged(nameof(HasNoVpsProfiles));
        OnPropertyChanged(nameof(VpsCountText));
    }

    private void NotifyRuleStateChanged()
    {
        OnPropertyChanged(nameof(HasRules));
        OnPropertyChanged(nameof(HasNoRules));
        OnPropertyChanged(nameof(HasEnabledRules));
        OnPropertyChanged(nameof(CanDownloadAll));
        OnPropertyChanged(nameof(RuleCountText));
    }

    private void NotifyLogStateChanged()
    {
        OnPropertyChanged(nameof(HasLogs));
        OnPropertyChanged(nameof(HasNoLogs));
        OnPropertyChanged(nameof(LogCountText));
    }

    private void NotifyTransferStateChanged()
    {
        OnPropertyChanged(nameof(HasTransfers));
        OnPropertyChanged(nameof(HasNoTransfers));
        OnPropertyChanged(nameof(RunningTransferCount));
        OnPropertyChanged(nameof(TransferCountText));
    }

    private CancellationToken LifetimeToken => _lifetimeCancellation?.Token ?? CancellationToken.None;
}
