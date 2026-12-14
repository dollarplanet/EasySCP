using System.Collections.Concurrent;
using EasySCP.Localization;
using EasySCP.Models;

namespace EasySCP.Services;

/// <summary>
/// Runs due downloads while the Easy SCP window is open. There is intentionally
/// no OS service, daemon or scheduled task integration.
/// </summary>
public sealed class AppOpenSchedulerService : ISchedulerService, IAsyncDisposable
{
    private readonly DownloadCoordinator _coordinator;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _tickInterval;
    private readonly ConcurrentDictionary<string, Task> _activeRuns = new(StringComparer.Ordinal);
    private CancellationTokenSource? _cancellation;
    private Task? _loopTask;
    private DateTimeOffset _appStartedAt;

    public AppOpenSchedulerService(
        DownloadCoordinator coordinator,
        int tickSeconds = 30,
        TimeProvider? timeProvider = null)
    {
        _coordinator = coordinator;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _tickInterval = TimeSpan.FromSeconds(Math.Max(5, tickSeconds));
    }

    public bool IsRunning => _loopTask is { IsCompleted: false };

    public event EventHandler<string>? Error;

    public void Start()
    {
        if (_loopTask is { IsCompleted: false })
        {
            return;
        }

        _appStartedAt = _timeProvider.GetLocalNow();
        _cancellation = new CancellationTokenSource();
        _loopTask = Task.Run(() => RunLoopAsync(_cancellation.Token));
    }

    public async Task StopAsync()
    {
        var cancellation = _cancellation;
        if (cancellation is null)
        {
            return;
        }

        await cancellation.CancelAsync().ConfigureAwait(false);
        if (_loopTask is not null)
        {
            try
            {
                await _loopTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown.
            }
        }

        var activeRuns = _activeRuns.Values.ToArray();
        if (activeRuns.Length > 0)
        {
            // In-flight downloads receive the cancelled token and clean up their
            // temporary .part files before the application exits.
            await Task.WhenAll(activeRuns).ConfigureAwait(false);
        }

        cancellation.Dispose();
        _cancellation = null;
        _loopTask = null;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        await EvaluateAsync(cancellationToken).ConfigureAwait(false);

        using var timer = new PeriodicTimer(_tickInterval, _timeProvider);
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            await EvaluateAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task EvaluateAsync(CancellationToken cancellationToken)
    {
        try
        {
            var now = _timeProvider.GetLocalNow();
            foreach (var entry in _coordinator.GetScheduledRules())
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (_coordinator.IsRuleRunning(entry.Rule.Id))
                {
                    continue;
                }

                if (!ScheduleCalculator.IsDue(entry.Rule.Schedule, entry.Rule.LastRunAt, now, _appStartedAt))
                {
                    continue;
                }

                var task = RunEntryAsync(entry, cancellationToken);
                _activeRuns[entry.Rule.Id] = task;
                _ = task.ContinueWith(
                    completedTask => _activeRuns.TryRemove(entry.Rule.Id, out _),
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }

            await Task.CompletedTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, LocalizationService.Instance.Format("Status_SchedulerError", ex.Message));
        }
    }

    private async Task RunEntryAsync(ScheduledRuleEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            await _coordinator.RunRuleAsync(entry.Vps, entry.Rule, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected during shutdown.
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, LocalizationService.Instance.Format(
                "Status_SchedulerRunFailed",
                entry.Rule.RuleName,
                ex.Message));
        }
    }
}
