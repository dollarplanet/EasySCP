using EasySCP.Models;

namespace EasySCP.Services;

public sealed record ScheduledRuleEntry(VpsProfile Vps, DownloadRuleConfig Rule);

public sealed record RuleStatusChangedEventArgs(string RuleId, string VpsId, string? Status);

public sealed class DownloadCoordinator : IDisposable
{
    private readonly IConfigStore _configStore;
    private readonly IScpTransferService _transferService;
    private readonly object _settingsLock = new();
    private readonly SemaphoreSlim _persistLock = new(1, 1);
    private readonly Dictionary<string, SemaphoreSlim> _ruleLocks = new(StringComparer.Ordinal);
    private readonly HashSet<string> _runningRuleIds = new(StringComparer.Ordinal);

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

        DownloadRuleConfig? activeRule;
        string? previousStatus;
        lock (_settingsLock)
        {
            activeRule = Settings.DownloadRules.FirstOrDefault(candidate => candidate.Id == rule.Id) ?? rule;
            previousStatus = activeRule.LastStatus;
            _runningRuleIds.Add(rule.Id);
            activeRule.LastStatus = TransferStatus.Running;
        }

        RaiseRuleStatusChanged(rule);

        try
        {
            var result = await _transferService
                .DownloadRuleAsync(vps, activeRule, cancellationToken)
                .ConfigureAwait(false);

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
                activeRule = Settings.DownloadRules.FirstOrDefault(candidate => candidate.Id == rule.Id) ?? activeRule;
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
        catch (OperationCanceledException)
        {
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
                $"Kesalahan tak terduga: {ex.Message}",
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
                activeRule = Settings.DownloadRules.FirstOrDefault(candidate => candidate.Id == rule.Id) ?? activeRule;
                activeRule.LastRunAt = log.Timestamp;
                activeRule.LastStatus = TransferStatus.Failed;
                Settings.Logs.Insert(0, log);
                TrimLogsLocked();
            }

            RaiseRuleStatusChanged(activeRule);
            LogAdded?.Invoke(this, log);
            await SaveAsync(cancellationToken).ConfigureAwait(false);
            return log;
        }
        finally
        {
            lock (_settingsLock)
            {
                _runningRuleIds.Remove(rule.Id);
            }

            ruleLock.Release();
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
            var log = await RunRuleAsync(vps, rule, cancellationToken).ConfigureAwait(false);
            if (log is not null)
            {
                logs.Add(log);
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
            PersistenceError?.Invoke(this, $"Gagal menyimpan konfigurasi: {ex.Message}");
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

        _ruleLocks.Clear();
    }

    private AppSettings SnapshotSettings()
    {
        lock (_settingsLock)
        {
            return new AppSettings
            {
                Version = Settings.Version,
                SchedulerTickSeconds = Settings.SchedulerTickSeconds,
                MaxLogEntries = Settings.MaxLogEntries,
                VpsProfiles = Settings.VpsProfiles.Select(profile => profile.Clone()).ToList(),
                DownloadRules = Settings.DownloadRules.Select(rule => rule.Clone()).ToList(),
                Logs = Settings.Logs.ToList()
            };
        }
    }

    private void RaiseRuleStatusChanged(DownloadRuleConfig rule)
    {
        RuleStatusChanged?.Invoke(this, new RuleStatusChangedEventArgs(rule.Id, rule.VpsId, rule.LastStatus));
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
