using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EasySCP.Localization;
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
    private bool _schedulerActive;
    private string? _statusKey;
    private object?[] _statusArgs = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedVps))]
    [NotifyPropertyChangedFor(nameof(HasNoSelectedVps))]
    private VpsProfile? _selectedVps;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownloadAll))]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage;

    [ObservableProperty]
    private LanguageOption _selectedLanguage;

    [ObservableProperty]
    private int _selectedPanelTabIndex;

    public MainWindowViewModel(
        IConfigStore configStore,
        IScpTransferService transferService,
        IDialogService dialogService,
        AppSettings? initialSettings = null)
    {
        _configStore = configStore;
        _transferService = transferService;
        _dialogService = dialogService;
        _settings = initialSettings;
        _selectedLanguage = LocalizationService.Instance.CurrentLanguage;
        _statusKey = "Status_LoadingConfig";
        _statusMessage = LocalizationService.Instance["Status_LoadingConfig"];
        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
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

    public IReadOnlyList<LanguageOption> Languages => LocalizationService.Instance.Languages;

    public string CurrentTheme => ThemeService.Normalize(_settings?.Theme);

    public string SchedulerStatus => LocalizationService.Instance[
        _schedulerActive ? "Main_SchedulerActive" : "Main_SchedulerInactive"];

    public string VpsCountText => LocalizationService.Instance.Format("Main_CountVps", VpsProfiles.Count);

    public string RuleCountText => LocalizationService.Instance.Format(
        "Main_CountRules",
        Rules.Count(rule => rule.IsEnabled));

    public string LogCountText => LocalizationService.Instance.Format("Main_CountLogs", Logs.Count);

    public string TransferCountText => LocalizationService.Instance.Format(
        "Main_CountRunning",
        RunningTransferCount);

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _lifetimeCancellation = new CancellationTokenSource();

        if (_settings is null)
        {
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
                SetStatus("Status_ConfigLoadFailed", ex.Message);
            }
        }

        if (_lifetimeCancellation.IsCancellationRequested || _settings is null)
        {
            return;
        }

        LocalizationService.Instance.SetLanguage(_settings.Language);
        ThemeService.Apply(_settings.Theme);
        if (!string.Equals(
                _settings.Language,
                LocalizationService.Instance.CurrentLanguage.Code,
                StringComparison.OrdinalIgnoreCase))
        {
            // The saved language no longer exists (for example "ar"); fall back
            // to English and normalize the persisted value on the next save.
            _settings.Language = LocalizationService.Instance.CurrentLanguage.Code;
        }

        if (!string.Equals(
                SelectedLanguage.Code,
                LocalizationService.Instance.CurrentLanguage.Code,
                StringComparison.Ordinal))
        {
            SelectedLanguage = LocalizationService.Instance.CurrentLanguage;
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
        _schedulerActive = true;
        OnPropertyChanged(nameof(SchedulerStatus));

        NotifyVpsStateChanged();
        NotifyRuleStateChanged();
        NotifyLogStateChanged();

        var warning = _configStore.LastLoadWarning;
        if (string.IsNullOrWhiteSpace(warning))
        {
            SetStatus("Status_Ready");
        }
        else
        {
            SetStatusText(warning);
        }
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
            SetStatus("Status_VpsAdded", profile.Name);
            await SaveAsync();
        }
        catch (Exception ex)
        {
            SetStatus("Status_VpsAddFailed", ex.Message);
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
            SetStatus("Status_VpsUpdated", edited.Name);
            await SaveAsync();
        }
        catch (Exception ex)
        {
            SetStatus("Status_VpsUpdateFailed", ex.Message);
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
            LocalizationService.Instance["Dialog_DeleteVpsTitle"],
            LocalizationService.Instance.Format("Dialog_DeleteVpsMessage", target.Name));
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
            SetStatus("Status_VpsDeleted", target.Name);
            await SaveAsync();
        }
        catch (Exception ex)
        {
            SetStatus("Status_VpsDeleteFailed", ex.Message);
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
        SetStatus("Status_TestingConnection", SelectedVps.Host);
        try
        {
            var result = await _coordinator.TestConnectionAsync(SelectedVps, LifetimeToken);
            SetStatusText(result.Message);
            await _dialogService.ShowMessageAsync(
                LocalizationService.Instance[result.Success
                    ? "Dialog_ConnectionSuccessTitle"
                    : "Dialog_ConnectionFailedTitle"],
                result.Message);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Status_ConnectionCancelled");
        }
        catch (Exception ex)
        {
            SetStatus("Status_ConnectionTestFailed", ex.Message);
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
            SetStatus("Status_NoActiveRules");
            return;
        }

        IsBusy = true;
        SetStatus("Status_DownloadingRules", rules.Count, vps.Name);
        try
        {
            var logs = await _coordinator.RunManyAsync(vps, rules, LifetimeToken);
            var success = logs.Count(log => log.Success);
            var skipped = logs.Count(log => log.Status == TransferStatus.Skipped);
            SetStatus(
                "Status_DownloadAllDone",
                success,
                skipped,
                logs.Count - success - skipped);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Status_DownloadCancelled");
        }
        catch (Exception ex)
        {
            SetStatus("Status_DownloadAllFailed", ex.Message);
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
            SetStatus("Status_RuleAdded", rule.RuleName);
            await SaveAsync();
        }
        catch (Exception ex)
        {
            SetStatus("Status_RuleAddFailed", ex.Message);
        }
    }

    [RelayCommand]
    private async Task OpenUsageGuideAsync()
    {
        try
        {
            await _dialogService.ShowUsageGuideAsync();
        }
        catch (Exception ex)
        {
            SetStatus("Status_OpenUsageGuideFailed", ex.Message);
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
            SetStatus("Status_OpenLogsFailed", ex.Message);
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
            SetStatus("Status_VpsForRuleNotFound");
            return;
        }

        SetStatus("Status_RunningRule", item.RuleName);
        try
        {
            var log = await _coordinator.RunRuleAsync(vps, item.Rule, LifetimeToken);
            if (log is null)
            {
                SetStatus("Status_RuleAlreadyRunning", item.RuleName);
                return;
            }

            SetStatusText($"{item.RuleName}: {log.StatusLabel} - {log.Message}");
        }
        catch (OperationCanceledException)
        {
            SetStatus("Status_DownloadCancelled");
        }
        catch (Exception ex)
        {
            SetStatus("Status_RuleRunFailed", item.RuleName, ex.Message);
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
            SetStatus("Status_RuleUpdated", edited.RuleName);
            await SaveAsync();
        }
        catch (Exception ex)
        {
            SetStatus("Status_RuleUpdateFailed", ex.Message);
        }
    }

    private async Task DeleteRuleAsync(RuleItemViewModel item)
    {
        if (_coordinator is null)
        {
            return;
        }

        var confirmed = await _dialogService.ConfirmAsync(
            LocalizationService.Instance["Dialog_DeleteRuleTitle"],
            LocalizationService.Instance.Format("Dialog_DeleteRuleMessage", item.RuleName));
        if (!confirmed)
        {
            return;
        }

        try
        {
            _coordinator.RemoveRule(item.Rule.Id);
            RefreshRules();
            SetStatus("Status_RuleDeleted", item.RuleName);
            await SaveAsync();
        }
        catch (Exception ex)
        {
            SetStatus("Status_RuleDeleteFailed", ex.Message);
        }
    }

    private void RuleEnabledChanged(RuleItemViewModel item, bool isEnabled)
    {
        _coordinator?.SetRuleEnabled(item.Rule.Id, isEnabled);
        SetStatus(
            isEnabled ? "Status_RuleEnabled" : "Status_RuleDisabled",
            item.RuleName);
        NotifyRuleStateChanged();
        _ = SaveAsync();
    }

    public void ApplyWindowPlacement(WindowPlacement placement)
    {
        if (_settings is null)
        {
            return;
        }

        var normalized = WindowPlacementService.Normalize(placement);
        if (_coordinator is not null)
        {
            _coordinator.SetWindowPlacement(normalized);
        }
        else
        {
            _settings.Window = normalized;
        }
    }

    public async Task SaveWindowPlacementAsync(WindowPlacement placement)
    {
        ApplyWindowPlacement(placement);
        await SaveAsync();
    }

    private async Task SaveAsync()
    {
        if (_settings is null)
        {
            return;
        }

        if (_coordinator is not null)
        {
            await _coordinator.SaveAsync(LifetimeToken);
            return;
        }

        try
        {
            await _configStore.SaveConfigAsync(_settings, LifetimeToken);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                SetStatusText(LocalizationService.Instance.Format("Coord_SaveFailed", ex.Message)));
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
            SetStatus("Status_CancellingTransfer", item.RuleName);
        }
        else
        {
            // The transfer already ended before the click landed; do not leave the
            // row stuck on "Cancelling".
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
        Dispatcher.UIThread.Post(() => SetStatusText(message));
    }

    private void OnSchedulerError(object? sender, string message)
    {
        Dispatcher.UIThread.Post(() => SetStatusText(message));
    }

    partial void OnSelectedVpsChanged(VpsProfile? value)
    {
        RefreshRules();
    }

    public void SelectLanguage(string code)
    {
        var language = Languages.FirstOrDefault(candidate =>
            string.Equals(candidate.Code, code, StringComparison.OrdinalIgnoreCase));

        if (language is not null)
        {
            SelectedLanguage = language;
        }
    }

    public void SetTheme(string theme)
    {
        if (_settings is null)
        {
            return;
        }

        var normalized = ThemeService.Normalize(theme);
        if (string.Equals(_settings.Theme, normalized, StringComparison.Ordinal))
        {
            return;
        }

        _settings.Theme = normalized;
        OnPropertyChanged(nameof(CurrentTheme));
        _ = SaveAsync();
    }

    partial void OnSelectedLanguageChanged(LanguageOption value)
    {
        if (value is null)
        {
            return;
        }

        LocalizationService.Instance.SetLanguage(value.Code);

        if (_settings is not null &&
            !string.Equals(_settings.Language, value.Code, StringComparison.Ordinal))
        {
            _settings.Language = value.Code;
            _ = SaveAsync();
        }
    }

    private void SetStatus(string key, params object?[] args)
    {
        _statusKey = key;
        _statusArgs = args;
        StatusMessage = LocalizationService.Instance.Format(key, args);
    }

    private void SetStatusText(string message)
    {
        _statusKey = null;
        _statusArgs = [];
        StatusMessage = message;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(RefreshLocalization);
            return;
        }

        RefreshLocalization();
    }

    private void RefreshLocalization()
    {
        if (!ReferenceEquals(SelectedLanguage, LocalizationService.Instance.CurrentLanguage))
        {
            SelectedLanguage = LocalizationService.Instance.CurrentLanguage;
        }

        if (_statusKey is not null)
        {
            StatusMessage = LocalizationService.Instance.Format(_statusKey, _statusArgs);
        }

        OnPropertyChanged(nameof(SchedulerStatus));
        OnPropertyChanged(nameof(VpsCountText));
        OnPropertyChanged(nameof(RuleCountText));
        OnPropertyChanged(nameof(LogCountText));
        OnPropertyChanged(nameof(TransferCountText));

        foreach (var profile in VpsProfiles)
        {
            profile.RefreshLocalization();
        }

        foreach (var rule in Rules)
        {
            rule.Refresh();
        }

        foreach (var transfer in Transfers)
        {
            transfer.RefreshLocalization();
        }

        // TransferLogRecord is not observable; rebuilding the collection forces
        // every row template to re-evaluate its localized status label.
        var logs = Logs.ToList();
        Logs.Clear();
        foreach (var log in logs)
        {
            Logs.Add(log);
        }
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
