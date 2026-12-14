using EasySCP.Localization;
using EasySCP.Models;

namespace EasySCP.Services;

public sealed record ScheduledRuleEntry(VpsProfile Vps, DownloadRuleConfig Rule);

public sealed record RuleStatusChangedEventArgs(string RuleId, string VpsId, string? Status);

public enum TransferProgressPhase
{
    Queued,
    Started,
    Progress,
    Finished
}

public sealed record TransferProgressEventArgs(
    string TransferId,
    TransferProgressPhase Phase,
    string VpsName,
    string RuleName,
    string FileName,
    long BytesTransferred,
    long TotalBytes,
    string Status,
    string Message);

public sealed class DownloadCoordinator : IDisposable
{
    private readonly IConfigStore _configStore;
    private readonly IScpTransferService _transferService;
    private readonly object _settingsLock = new();
    private readonly SemaphoreSlim _persistLock = new(1, 1);
    private readonly Dictionary<string, SemaphoreSlim> _ruleLocks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SemaphoreSlim> _vpsLocks = new(StringComparer.Ordinal);
    private readonly HashSet<string> _runningRuleIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _fileCancellations = new(StringComparer.Ordinal);
    private int _activeTransferCount;
    private TaskCompletionSource _idleTransfers = CreateCompletedIdleSource();

    public DownloadCoordinator(
        IConfigStore configStore,
        IScpTransferService transferService,
        AppSettings settings)
    {
        _configStore = configStore;
        _transferService = transferService;
        Settings = settings;
    }

    public AppSettings Settings { get; }

    public event EventHandler<TransferLogRecord>? LogAdded;

    public event EventHandler<RuleStatusChangedEventArgs>? RuleStatusChanged;

    public event EventHandler<TransferProgressEventArgs>? TransferProgressChanged;

    public event EventHandler<string>? PersistenceError;

    public bool IsRuleRunning(string ruleId)
    {
        lock (_settingsLock)
        {
            return _runningRuleIds.Contains(ruleId);
        }
    }

    public IReadOnlyList<ScheduledRuleEntry> GetScheduledRules()
    {
        lock (_settingsLock)
        {
            var entries = new List<ScheduledRuleEntry>();
            foreach (var rule in Settings.DownloadRules)
            {
                if (!rule.IsEnabled || rule.Schedule is null || !rule.Schedule.IsAutoScheduleEnabled)
                {
                    continue;
                }

                var vps = Settings.VpsProfiles.FirstOrDefault(candidate => candidate.Id == rule.VpsId);
                if (vps is null || !vps.IsEnabled)
                {
                    continue;
                }

                entries.Add(new ScheduledRuleEntry(vps, rule));
            }

            return entries;
        }
    }

    public IReadOnlyList<TransferLogRecord> GetLogsSnapshot()
    {
        lock (_settingsLock)
        {
            return Settings.Logs.ToList();
        }
    }

    public async Task<ConnectionTestResult> TestConnectionAsync(
        VpsProfile vps,
        CancellationToken cancellationToken = default)
    {
        return await _transferService.TestConnectionAsync(vps, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TransferLogRecord?> RunRuleAsync(
        VpsProfile vps,
        DownloadRuleConfig rule,
        CancellationToken cancellationToken = default)
    {
        SemaphoreSlim ruleLock;
        lock (_settingsLock)
        {
            if (!_ruleLocks.TryGetValue(rule.Id, out ruleLock!))
            {
                ruleLock = new SemaphoreSlim(1, 1);
                _ruleLocks[rule.Id] = ruleLock;
            }
        }

        if (!await ruleLock.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        using var ruleCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var runToken = ruleCancellation.Token;

        DownloadRuleConfig? activeRule;
        string? previousStatus;
        lock (_settingsLock)
        {
            activeRule = Settings.DownloadRules.FirstOrDefault(candidate => candidate.Id == rule.Id) ?? rule;
            previousStatus = activeRule.LastStatus;
            _runningRuleIds.Add(rule.Id);
            if (_activeTransferCount == 0)
            {
                _idleTransfers = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            _activeTransferCount++;
            activeRule.LastStatus = TransferStatus.Running;
        }

        RaiseRuleStatusChanged(activeRule);

        var batchTransferIds = new List<string>();
        var finishedTransferIds = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<TransferResult>();

        try
        {
            var listing = await _transferService
                .ListMatchingFilesAsync(vps, activeRule, runToken)
                .ConfigureAwait(false);

            if (!listing.Success)
            {
                return await CompleteWithoutFilesAsync(
                        vps,
                        activeRule,
                        TransferResult.Failed(listing.Message),
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            if (listing.Files.Count == 0)
            {
                return await CompleteWithoutFilesAsync(
                        vps,
                        activeRule,
                        TransferResult.Skipped(
                            LocalizationService.Instance.Format(
                                "Coord_NoMatchingFiles",
                                activeRule.FileNamePattern,
                                activeRule.RemoteDirectory)),
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            // Queue every match up front so the Progress tab shows the whole batch.
            // Events are raised in reverse download order because the view inserts
            // each new row at the top.
            for (var index = listing.Files.Count - 1; index >= 0; index--)
            {
                var file = listing.Files[index];
                var transferId = BuildFileTransferId(activeRule.Id, file.FileName);
                batchTransferIds.Add(transferId);

                var fileCancellation = CancellationTokenSource.CreateLinkedTokenSource(runToken);
                lock (_settingsLock)
                {
                    _fileCancellations[transferId] = fileCancellation;
                }

                RaiseTransferProgress(
                    transferId,
                    TransferProgressPhase.Queued,
                    vps,
                    activeRule,
                    file.FileName,
                    0,
                    file.Length,
                    TransferStatus.Queued,
                    string.Empty);
            }

            // A VPS may only transfer one file at a time. Rules on different VPS
            // profiles use different locks and therefore download in parallel.
            var vpsLock = GetVpsLock(vps.Id);

            foreach (var file in listing.Files)
            {
                var transferId = BuildFileTransferId(activeRule.Id, file.FileName);
                CancellationTokenSource? fileCancellation;
                lock (_settingsLock)
                {
                    _fileCancellations.TryGetValue(transferId, out fileCancellation);
                }

                if (fileCancellation is null)
                {
                    continue;
                }

                var fileToken = fileCancellation.Token;
                var lockTaken = false;
                TransferResult result;

                try
                {
                    await vpsLock.WaitAsync(fileToken).ConfigureAwait(false);
                    lockTaken = true;
                    fileToken.ThrowIfCancellationRequested();

                    RaiseTransferProgress(
                        transferId,
                        TransferProgressPhase.Started,
                        vps,
                        activeRule,
                        file.FileName,
                        0,
                        file.Length,
                        TransferStatus.Running,
                        string.Empty);

                    var progress = new CallbackProgress<TransferProgressInfo>(info =>
                        RaiseTransferProgress(
                            transferId,
                            TransferProgressPhase.Progress,
                            vps,
                            activeRule,
                            info.FileName,
                            info.BytesTransferred,
                            info.TotalBytes,
                            TransferStatus.Running,
                            string.Empty));

                    result = await _transferService
                        .DownloadFileAsync(vps, activeRule, file, progress, fileToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (runToken.IsCancellationRequested)
                {
                    MarkFileFinished(transferId, finishedTransferIds);
                    RaiseTransferProgress(
                        transferId,
                        TransferProgressPhase.Finished,
                        vps,
                        activeRule,
                        file.FileName,
                        0,
                        file.Length,
                        TransferStatus.Cancelled,
                        LocalizationService.Instance["Transfer_CancelledMessage"]);
                    throw;
                }
                catch (OperationCanceledException)
                {
                    // The user cancelled this file from the Progress tab; keep
                    // downloading the rest of the queue.
                    MarkFileFinished(transferId, finishedTransferIds);
                    RaiseTransferProgress(
                        transferId,
                        TransferProgressPhase.Finished,
                        vps,
                        activeRule,
                        file.FileName,
                        0,
                        file.Length,
                        TransferStatus.Cancelled,
                        LocalizationService.Instance["Transfer_CancelledMessage"]);
                    continue;
                }
                catch (Exception ex)
                {
                    var message = SecretRedactor.Redact(
                        LocalizationService.Instance.Format("Coord_UnexpectedError", ex.Message),
                        vps.Password,
                        vps.KeyPassphrase);
                    result = new TransferResult(
                        TransferStatus.Failed,
                        message,
                        file.FileName,
                        string.Empty,
                        0);
                }
                finally
                {
                    if (lockTaken)
                    {
                        vpsLock.Release();
                    }

                    RemoveFileCancellation(transferId);
                }

                results.Add(result);

                var log = new TransferLogRecord
                {
                    Timestamp = DateTimeOffset.Now,
                    VpsName = vps.Name,
                    RuleName = activeRule.RuleName,
                    RemoteFilePath = result.RemoteFilePath,
                    LocalFilePath = result.LocalFilePath,
                    FileSizeBytes = result.FileSizeBytes,
                    Success = result.Success,
                    Status = result.Status,
                    Message = result.Message
                };

                lock (_settingsLock)
                {
                    activeRule = Settings.DownloadRules.FirstOrDefault(candidate => candidate.Id == rule.Id)
                                 ?? activeRule;
                    Settings.Logs.Insert(0, log);
                    TrimLogsLocked();
                }

                MarkFileFinished(transferId, finishedTransferIds);
                RaiseTransferProgress(
                    transferId,
                    TransferProgressPhase.Finished,
                    vps,
                    activeRule,
                    string.IsNullOrWhiteSpace(result.LocalFilePath)
                        ? file.FileName
                        : GetFileName(result.LocalFilePath),
                    result.FileSizeBytes,
                    file.Length,
                    result.Status,
                    result.Message);
                LogAdded?.Invoke(this, log);
            }

            var cancelledCount = listing.Files.Count - results.Count;
            var finalStatus = DetermineFinalStatus(results, previousStatus);
            var aggregate = CreateAggregateLog(
                vps,
                activeRule,
                finalStatus,
                results,
                cancelledCount);

            lock (_settingsLock)
            {
                activeRule = Settings.DownloadRules.FirstOrDefault(candidate => candidate.Id == rule.Id)
                             ?? activeRule;
                if (results.Count > 0)
                {
                    activeRule.LastRunAt = aggregate.Timestamp;
                    activeRule.LastStatus = finalStatus;
                }
                else
                {
                    activeRule.LastStatus = previousStatus;
                }
            }

            RaiseRuleStatusChanged(activeRule);
            await SaveAsync(cancellationToken).ConfigureAwait(false);
            return aggregate;
        }
        catch (OperationCanceledException) when (runToken.IsCancellationRequested)
        {
            // Files that never got their turn are reported as cancelled too.
            foreach (var transferId in batchTransferIds)
            {
                if (!finishedTransferIds.Add(transferId))
                {
                    continue;
                }

                RaiseTransferProgress(
                    transferId,
                    TransferProgressPhase.Finished,
                    vps,
                    activeRule,
                    string.Empty,
                    0,
                    0,
                    TransferStatus.Cancelled,
                    LocalizationService.Instance["Transfer_CancelledMessage"]);
            }

            lock (_settingsLock)
            {
                activeRule.LastStatus = previousStatus;
            }

            RaiseRuleStatusChanged(activeRule);
            throw;
        }
        catch (Exception ex)
        {
            var message = SecretRedactor.Redact(
                LocalizationService.Instance.Format("Coord_UnexpectedError", ex.Message),
                vps.Password,
                vps.KeyPassphrase);

            var log = new TransferLogRecord
            {
                Timestamp = DateTimeOffset.Now,
                VpsName = vps.Name,
                RuleName = activeRule.RuleName,
                Status = TransferStatus.Failed,
                Success = false,
                Message = message
            };

            lock (_settingsLock)
            {
                activeRule = Settings.DownloadRules.FirstOrDefault(candidate => candidate.Id == rule.Id)
                             ?? activeRule;
                activeRule.LastRunAt = log.Timestamp;
                activeRule.LastStatus = TransferStatus.Failed;
                Settings.Logs.Insert(0, log);
                TrimLogsLocked();
            }

            foreach (var transferId in batchTransferIds)
            {
                if (!finishedTransferIds.Add(transferId))
                {
                    continue;
                }

                RaiseTransferProgress(
                    transferId,
                    TransferProgressPhase.Finished,
                    vps,
                    activeRule,
                    string.Empty,
                    0,
                    0,
                    TransferStatus.Cancelled,
                    LocalizationService.Instance["Transfer_StoppedMessage"]);
            }

            RaiseRuleStatusChanged(activeRule);
            RaiseTransferProgress(
                activeRule.Id,
                TransferProgressPhase.Finished,
                vps,
                activeRule,
                string.Empty,
                0,
                0,
                TransferStatus.Failed,
                message);
            LogAdded?.Invoke(this, log);
            await SaveAsync(cancellationToken).ConfigureAwait(false);
            return log;
        }
        finally
        {
            foreach (var transferId in batchTransferIds)
            {
                RemoveFileCancellation(transferId);
            }

            lock (_settingsLock)
            {
                _runningRuleIds.Remove(rule.Id);
                _activeTransferCount = Math.Max(0, _activeTransferCount - 1);
                if (_activeTransferCount == 0)
                {
                    _idleTransfers.TrySetResult();
                }
            }

            ruleLock.Release();
        }
    }

    /// <summary>
    /// Waits until every in-flight transfer has unwound (success, failure or
    /// cancellation) so shutdown can persist a consistent status.
    /// </summary>
    public async Task<bool> WaitForIdleAsync(TimeSpan timeout)
    {
        Task idleTask;
        lock (_settingsLock)
        {
            if (_activeTransferCount == 0)
            {
                return true;
            }

            idleTask = _idleTransfers.Task;
        }

        var completed = await Task.WhenAny(idleTask, Task.Delay(timeout)).ConfigureAwait(false);
        return ReferenceEquals(completed, idleTask);
    }

    public bool CancelTransfer(string transferId)
    {
        CancellationTokenSource? cancellation;
        lock (_settingsLock)
        {
            if (!_fileCancellations.TryGetValue(transferId, out cancellation))
            {
                return false;
            }
        }

        try
        {
            cancellation.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<TransferLogRecord>> RunManyAsync(
        VpsProfile vps,
        IEnumerable<DownloadRuleConfig> rules,
        CancellationToken cancellationToken = default)
    {
        var logs = new List<TransferLogRecord>();
        foreach (var rule in rules.ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var log = await RunRuleAsync(vps, rule, cancellationToken).ConfigureAwait(false);
                if (log is not null)
                {
                    logs.Add(log);
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // A single transfer was cancelled from the UI; keep the queue going.
            }
        }

        return logs;
    }

    public void AddOrUpdateVps(VpsProfile profile)
    {
        lock (_settingsLock)
        {
            var index = Settings.VpsProfiles.FindIndex(candidate => candidate.Id == profile.Id);
            if (index >= 0)
            {
                Settings.VpsProfiles[index] = profile;
            }
            else
            {
                Settings.VpsProfiles.Add(profile);
            }
        }
    }

    public void RemoveVps(string vpsId)
    {
        lock (_settingsLock)
        {
            Settings.VpsProfiles.RemoveAll(candidate => candidate.Id == vpsId);
            Settings.DownloadRules.RemoveAll(rule => rule.VpsId == vpsId);
        }
    }

    public void AddOrUpdateRule(DownloadRuleConfig rule)
    {
        lock (_settingsLock)
        {
            var index = Settings.DownloadRules.FindIndex(candidate => candidate.Id == rule.Id);
            if (index >= 0)
            {
                Settings.DownloadRules[index] = rule;
            }
            else
            {
                Settings.DownloadRules.Add(rule);
            }
        }
    }

    public void RemoveRule(string ruleId)
    {
        lock (_settingsLock)
        {
            Settings.DownloadRules.RemoveAll(rule => rule.Id == ruleId);
        }
    }

    public void SetRuleEnabled(string ruleId, bool isEnabled)
    {
        lock (_settingsLock)
        {
            var rule = Settings.DownloadRules.FirstOrDefault(candidate => candidate.Id == ruleId);
            if (rule is not null)
            {
                rule.IsEnabled = isEnabled;
            }
        }
    }

    public void SetWindowPlacement(WindowPlacement placement)
    {
        var normalized = WindowPlacementService.Normalize(placement);
        lock (_settingsLock)
        {
            Settings.Window = normalized;
        }
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        await _persistLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Serialize a stable snapshot so UI edits cannot mutate the
            // collections while the JSON writer is enumerating them.
            var snapshot = SnapshotSettings();
            await _configStore.SaveConfigAsync(snapshot, cancellationToken).ConfigureAwait(false);
            await _configStore.SaveLogsAsync(snapshot, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            PersistenceError?.Invoke(this, LocalizationService.Instance.Format("Coord_SaveFailed", ex.Message));
        }
        finally
        {
            _persistLock.Release();
        }
    }

    public void Dispose()
    {
        _persistLock.Dispose();
        foreach (var ruleLock in _ruleLocks.Values)
        {
            ruleLock.Dispose();
        }

        foreach (var vpsLock in _vpsLocks.Values)
        {
            vpsLock.Dispose();
        }

        foreach (var cancellation in _fileCancellations.Values)
        {
            cancellation.Dispose();
        }

        _ruleLocks.Clear();
        _vpsLocks.Clear();
        _fileCancellations.Clear();
    }

    private async Task<TransferLogRecord> CompleteWithoutFilesAsync(
        VpsProfile vps,
        DownloadRuleConfig activeRule,
        TransferResult result,
        CancellationToken cancellationToken)
    {
        RaiseTransferProgress(
            activeRule.Id,
            TransferProgressPhase.Started,
            vps,
            activeRule,
            string.Empty,
            0,
            0,
            TransferStatus.Running,
            string.Empty);
        RaiseTransferProgress(
            activeRule.Id,
            TransferProgressPhase.Finished,
            vps,
            activeRule,
            string.Empty,
            0,
            0,
            result.Status,
            result.Message);

        var log = new TransferLogRecord
        {
            Timestamp = DateTimeOffset.Now,
            VpsName = vps.Name,
            RuleName = activeRule.RuleName,
            RemoteFilePath = result.RemoteFilePath,
            LocalFilePath = result.LocalFilePath,
            FileSizeBytes = result.FileSizeBytes,
            Success = result.Success,
            Status = result.Status,
            Message = result.Message
        };

        lock (_settingsLock)
        {
            activeRule = Settings.DownloadRules.FirstOrDefault(candidate => candidate.Id == activeRule.Id)
                         ?? activeRule;
            activeRule.LastRunAt = log.Timestamp;
            activeRule.LastStatus = result.Status;
            Settings.Logs.Insert(0, log);
            TrimLogsLocked();
        }

        RaiseRuleStatusChanged(activeRule);
        LogAdded?.Invoke(this, log);
        await SaveAsync(cancellationToken).ConfigureAwait(false);
        return log;
    }

    private static string DetermineFinalStatus(
        IReadOnlyList<TransferResult> results,
        string? previousStatus)
    {
        if (results.Count == 0)
        {
            return previousStatus ?? TransferStatus.Cancelled;
        }

        if (results.Any(result => result.Status == TransferStatus.Failed))
        {
            return TransferStatus.Failed;
        }

        if (results.Any(result => result.Status == TransferStatus.Success))
        {
            return TransferStatus.Success;
        }

        return TransferStatus.Skipped;
    }

    private static TransferLogRecord CreateAggregateLog(
        VpsProfile vps,
        DownloadRuleConfig rule,
        string status,
        IReadOnlyList<TransferResult> results,
        int cancelledCount)
    {
        var success = results.Count(result => result.Status == TransferStatus.Success);
        var skipped = results.Count(result => result.Status == TransferStatus.Skipped);
        var failed = results.Count(result => result.Status == TransferStatus.Failed);

        var summary = LocalizationService.Instance.Format(
            "Coord_AggregateSummary",
            results.Count + cancelledCount,
            success,
            skipped,
            failed);
        if (cancelledCount > 0)
        {
            summary += LocalizationService.Instance.Format("Coord_AggregateCancelledSuffix", cancelledCount);
        }

        summary += ".";

        var firstFailure = results.FirstOrDefault(result => result.Status == TransferStatus.Failed);
        if (firstFailure is not null && !string.IsNullOrWhiteSpace(firstFailure.Message))
        {
            summary += $" {firstFailure.Message}";
        }

        var firstResult = results.FirstOrDefault();
        return new TransferLogRecord
        {
            Timestamp = DateTimeOffset.Now,
            VpsName = vps.Name,
            RuleName = rule.RuleName,
            RemoteFilePath = firstResult?.RemoteFilePath ?? string.Empty,
            LocalFilePath = firstResult?.LocalFilePath ?? string.Empty,
            FileSizeBytes = results.Sum(result => result.FileSizeBytes),
            Success = status == TransferStatus.Success,
            Status = status,
            Message = summary
        };
    }

    private SemaphoreSlim GetVpsLock(string vpsId)
    {
        lock (_settingsLock)
        {
            if (!_vpsLocks.TryGetValue(vpsId, out var vpsLock))
            {
                vpsLock = new SemaphoreSlim(1, 1);
                _vpsLocks[vpsId] = vpsLock;
            }

            return vpsLock;
        }
    }

    private void RemoveFileCancellation(string transferId)
    {
        CancellationTokenSource? cancellation = null;
        lock (_settingsLock)
        {
            if (_fileCancellations.Remove(transferId, out var removed))
            {
                cancellation = removed;
            }
        }

        cancellation?.Dispose();
    }

    private static void MarkFileFinished(string transferId, HashSet<string> finishedTransferIds)
    {
        lock (finishedTransferIds)
        {
            finishedTransferIds.Add(transferId);
        }
    }

    private static string BuildFileTransferId(string ruleId, string fileName) =>
        $"{ruleId}|{fileName}";

    private AppSettings SnapshotSettings()
    {
        lock (_settingsLock)
        {
            return new AppSettings
            {
                Version = Settings.Version,
                SchedulerTickSeconds = Settings.SchedulerTickSeconds,
                MaxLogEntries = Settings.MaxLogEntries,
                Language = Settings.Language,
                Theme = ThemeService.Normalize(Settings.Theme),
                Window = WindowPlacementService.Normalize(Settings.Window),
                VpsProfiles = Settings.VpsProfiles.Select(profile => profile.Clone()).ToList(),
                DownloadRules = Settings.DownloadRules.Select(rule =>
                {
                    var clone = rule.Clone();
                    clone.ClearTransientStatus();
                    return clone;
                }).ToList(),
                Logs = Settings.Logs.ToList()
            };
        }
    }

    private void RaiseRuleStatusChanged(DownloadRuleConfig rule)
    {
        RuleStatusChanged?.Invoke(this, new RuleStatusChangedEventArgs(rule.Id, rule.VpsId, rule.LastStatus));
    }

    private void RaiseTransferProgress(
        string transferId,
        TransferProgressPhase phase,
        VpsProfile vps,
        DownloadRuleConfig rule,
        string fileName,
        long bytesTransferred,
        long totalBytes,
        string status,
        string message)
    {
        TransferProgressChanged?.Invoke(this, new TransferProgressEventArgs(
            transferId,
            phase,
            vps.Name,
            rule.RuleName,
            fileName,
            bytesTransferred,
            totalBytes,
            status,
            message));
    }

    private static string GetFileName(string path) =>
        string.IsNullOrWhiteSpace(path) ? string.Empty : Path.GetFileName(path);

    private sealed class CallbackProgress<T>(Action<T> callback) : IProgress<T>
    {
        public void Report(T value) => callback(value);
    }

    private static TaskCompletionSource CreateCompletedIdleSource()
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.SetResult();
        return source;
    }

    private void TrimLogsLocked()
    {
        var max = Math.Max(10, Settings.MaxLogEntries);
        while (Settings.Logs.Count > max)
        {
            Settings.Logs.RemoveAt(Settings.Logs.Count - 1);
        }
    }
}
