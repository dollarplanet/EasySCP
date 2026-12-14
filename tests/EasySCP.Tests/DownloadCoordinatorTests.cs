using EasySCP.Models;
using EasySCP.Services;

namespace EasySCP.Tests;

public sealed class DownloadCoordinatorTests
{
    [Fact]
    public async Task RunRule_UpdatesStatusLogAndPersists()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();

        var log = await fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);

        Assert.NotNull(log);
        Assert.Equal(TransferStatus.Success, log!.Status);
        Assert.Equal("access_2026-12-14.log", Path.GetFileName(log.LocalFilePath));
        Assert.Equal(TransferStatus.Success, rule.LastStatus);
        Assert.NotNull(rule.LastRunAt);
        Assert.Single(fixture.Coordinator.Settings.Logs);
        Assert.True(fixture.Store.SaveCount >= 1);
    }

    [Fact]
    public async Task RunRule_ReturnsNullWhileSameRuleIsRunning()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();
        var transferStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseTransfer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        fixture.Transfer.Handler = async (_, _, _, _, _) =>
        {
            transferStarted.TrySetResult();
            await releaseTransfer.Task;
            return new TransferResult(
                TransferStatus.Success, "ok", "/remote/access.log", "/local/access.log", 10);
        };

        var firstRun = fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);
        await transferStarted.Task;

        Assert.Equal(TransferStatus.Running, rule.LastStatus);
        Assert.True(fixture.Coordinator.IsRuleRunning(rule.Id));

        var secondRun = await fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);

        Assert.Null(secondRun);

        releaseTransfer.SetResult();
        var log = await firstRun;

        Assert.NotNull(log);
        Assert.False(fixture.Coordinator.IsRuleRunning(rule.Id));
        Assert.Equal(TransferStatus.Success, rule.LastStatus);
    }

    [Fact]
    public async Task RunRule_RecordsFailureWithoutThrowing()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();
        fixture.Transfer.Handler = (_, _, _, _, _) => Task.FromResult(
            TransferResult.Failed("Autentikasi SSH ditolak."));

        var log = await fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);

        Assert.NotNull(log);
        Assert.Equal(TransferStatus.Failed, log!.Status);
        Assert.False(log.Success);
        Assert.Equal(TransferStatus.Failed, rule.LastStatus);
        Assert.Contains("Autentikasi", log.Message);
    }

    [Fact]
    public async Task SaveAsync_PersistsSelectedLanguage()
    {
        using var fixture = new CoordinatorFixture();
        fixture.Coordinator.Settings.Language = "ja";

        await fixture.Coordinator.SaveAsync();

        Assert.Equal("ja", fixture.Store.LastSavedSettings!.Language);
    }

    [Fact]
    public async Task SaveAsync_PersistsThemeAndWindowPlacement()
    {
        using var fixture = new CoordinatorFixture();
        fixture.Coordinator.Settings.Theme = ThemeService.Hacker;
        fixture.Coordinator.SetWindowPlacement(new WindowPlacement
        {
            Width = 1280,
            Height = 720,
            X = 40,
            Y = 60,
            State = WindowPlacement.StateFullscreen
        });

        await fixture.Coordinator.SaveAsync();

        var saved = fixture.Store.LastSavedSettings!;
        Assert.Equal(ThemeService.Hacker, saved.Theme);
        Assert.Equal(1280, saved.Window.Width);
        Assert.Equal(720, saved.Window.Height);
        Assert.Equal(40, saved.Window.X);
        Assert.Equal(60, saved.Window.Y);
        Assert.Equal(WindowPlacement.StateFullscreen, saved.Window.State);
    }

    [Fact]
    public async Task RunRule_RedactsPasswordFromUnexpectedErrors()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();
        fixture.Vps.Password = "RahasiaSekali123";
        fixture.Transfer.Handler = (_, _, _, _, _) =>
            Task.FromException<TransferResult>(new InvalidOperationException("boom RahasiaSekali123"));

        var log = await fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);

        Assert.NotNull(log);
        Assert.DoesNotContain("RahasiaSekali123", log!.Message);
        Assert.Contains("***", log.Message);
    }

    [Fact]
    public async Task RunRule_RaisesProgressLifecycleEvents()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();
        var events = new List<TransferProgressEventArgs>();
        fixture.Coordinator.TransferProgressChanged += (_, args) => events.Add(args);

        fixture.Transfer.Handler = (vps, activeRule, _, progress, _) =>
        {
            progress?.Report(new TransferProgressInfo(
                activeRule.Id,
                vps.Name,
                activeRule.RuleName,
                "access_2026-12-14.log",
                50,
                100));

            return Task.FromResult(new TransferResult(
                TransferStatus.Success,
                "Berhasil mengunduh access_2026-12-14.log.",
                "/var/log/access_2026-12-14.log",
                "/tmp/downloads/access_2026-12-14.log",
                100));
        };

        await fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);

        var transferId = $"{rule.Id}|access_2026-12-14.log";
        Assert.Collection(
            events,
            queued =>
            {
                Assert.Equal(TransferProgressPhase.Queued, queued.Phase);
                Assert.Equal(transferId, queued.TransferId);
                Assert.Equal(TransferStatus.Queued, queued.Status);
                Assert.Equal(42, queued.TotalBytes);
            },
            started =>
            {
                Assert.Equal(TransferProgressPhase.Started, started.Phase);
                Assert.Equal(transferId, started.TransferId);
                Assert.Equal(TransferStatus.Running, started.Status);
            },
            progress =>
            {
                Assert.Equal(TransferProgressPhase.Progress, progress.Phase);
                Assert.Equal(transferId, progress.TransferId);
                Assert.Equal(50, progress.BytesTransferred);
                Assert.Equal(100, progress.TotalBytes);
            },
            finished =>
            {
                Assert.Equal(TransferProgressPhase.Finished, finished.Phase);
                Assert.Equal(transferId, finished.TransferId);
                Assert.Equal(TransferStatus.Success, finished.Status);
                Assert.Equal(100, finished.BytesTransferred);
                Assert.Equal(42, finished.TotalBytes);
            });
    }

    [Fact]
    public async Task CancelTransfer_StopsRunningFileAndReportsCancelled()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();
        var transferStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var events = new List<TransferProgressEventArgs>();
        fixture.Coordinator.TransferProgressChanged += (_, args) => events.Add(args);

        fixture.Transfer.Handler = async (_, _, _, _, cancellationToken) =>
        {
            transferStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Transfer should have been cancelled.");
        };

        var run = fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);
        await transferStarted.Task;

        var transferId = $"{rule.Id}|access_2026-12-14.log";
        Assert.True(fixture.Coordinator.CancelTransfer(transferId));
        var log = await run;

        Assert.NotNull(log);
        Assert.Equal(TransferStatus.Cancelled, log!.Status);
        Assert.False(fixture.Coordinator.IsRuleRunning(rule.Id));
        Assert.False(fixture.Coordinator.CancelTransfer(transferId));
        Assert.Contains(
            events,
            progress => progress.Phase == TransferProgressPhase.Finished
                        && progress.TransferId == transferId
                        && progress.Status == TransferStatus.Cancelled);
    }

    [Fact]
    public async Task CancelTransfer_SkipsOnlyCancelledFileAndContinuesQueue()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();
        var events = new List<TransferProgressEventArgs>();
        fixture.Coordinator.TransferProgressChanged += (_, args) => events.Add(args);
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var downloaded = new List<string>();

        fixture.Transfer.ListHandler = (_, _, _) => Task.FromResult(RemoteFileListResult.Ok(new[]
        {
            new RemoteFileMatch("10mb.pdf", 10 * 1024 * 1024),
            new RemoteFileMatch("5mb.pdf", 5 * 1024 * 1024)
        }));

        fixture.Transfer.Handler = async (_, _, file, _, cancellationToken) =>
        {
            if (file.FileName == "10mb.pdf")
            {
                firstStarted.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            downloaded.Add(file.FileName);
            return new TransferResult(
                TransferStatus.Success,
                $"Berhasil mengunduh {file.FileName}.",
                $"/backup/{file.FileName}",
                $"/tmp/downloads/{file.FileName}",
                file.Length);
        };

        var run = fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);
        await firstStarted.Task;

        var cancelledId = $"{rule.Id}|10mb.pdf";
        var remainingId = $"{rule.Id}|5mb.pdf";
        Assert.True(fixture.Coordinator.CancelTransfer(cancelledId));

        var log = await run;

        Assert.NotNull(log);
        Assert.Equal(TransferStatus.Success, log!.Status);
        Assert.Equal(new[] { "5mb.pdf" }, downloaded);
        Assert.Contains(
            events,
            args => args.TransferId == cancelledId
                    && args.Phase == TransferProgressPhase.Finished
                    && args.Status == TransferStatus.Cancelled);
        Assert.Contains(
            events,
            args => args.TransferId == remainingId
                    && args.Phase == TransferProgressPhase.Finished
                    && args.Status == TransferStatus.Success);
    }

    [Fact]
    public async Task RunRule_QueuesAndDownloadsEveryMatchingFile()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();
        var events = new List<TransferProgressEventArgs>();
        fixture.Coordinator.TransferProgressChanged += (_, args) => events.Add(args);
        var downloaded = new List<string>();

        fixture.Transfer.ListHandler = (_, _, _) => Task.FromResult(RemoteFileListResult.Ok(new[]
        {
            new RemoteFileMatch("10mb.pdf", 10 * 1024 * 1024),
            new RemoteFileMatch("5mb.pdf", 5 * 1024 * 1024)
        }));

        fixture.Transfer.Handler = (_, _, file, _, _) =>
        {
            downloaded.Add(file.FileName);
            return Task.FromResult(new TransferResult(
                TransferStatus.Success,
                $"Berhasil mengunduh {file.FileName}.",
                $"/backup/{file.FileName}",
                $"/tmp/downloads/{file.FileName}",
                file.Length));
        };

        var log = await fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);

        Assert.NotNull(log);
        Assert.Equal(TransferStatus.Success, log!.Status);
        Assert.Equal(new[] { "10mb.pdf", "5mb.pdf" }, downloaded);

        var queued = events.Where(args => args.Phase == TransferProgressPhase.Queued).ToList();
        Assert.Equal(2, queued.Count);
        Assert.Contains(queued, args => args.FileName == "10mb.pdf" && args.Status == TransferStatus.Queued);
        Assert.Contains(queued, args => args.FileName == "5mb.pdf" && args.Status == TransferStatus.Queued);

        // Both files are listed in the queue before the first download starts.
        var firstStartedIndex = events.FindIndex(args => args.Phase == TransferProgressPhase.Started);
        Assert.All(
            events.Take(firstStartedIndex),
            args => Assert.Equal(TransferProgressPhase.Queued, args.Phase));

        Assert.Equal(2, fixture.Coordinator.Settings.Logs.Count);
        Assert.Equal(TransferStatus.Success, rule.LastStatus);
    }

    [Fact]
    public async Task RunRule_SerializesDownloadsPerVpsButRunsDifferentVpsInParallel()
    {
        using var fixture = new CoordinatorFixture();
        var secondVps = new VpsProfile
        {
            Id = "vps2",
            Name = "VPS-Test-2",
            Host = "127.0.0.2",
            Username = "tester",
            AuthMethod = AuthMethodType.Password,
            Password = "secret",
            IsEnabled = true
        };
        fixture.Coordinator.AddOrUpdateVps(secondVps);

        var firstRule = fixture.AddRule("rule-1");
        var secondRule = fixture.AddRule("rule-2");
        var otherVpsRule = new DownloadRuleConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            VpsId = secondVps.Id,
            RuleName = "rule-other-vps",
            RemoteDirectory = "/backup",
            FileNamePattern = "*.pdf",
            LocalDownloadDirectory = "/tmp/downloads",
            IsEnabled = true,
            Schedule = new ScheduleConfig()
        };
        fixture.Coordinator.AddOrUpdateRule(otherVpsRule);

        fixture.Transfer.ListHandler = (_, _, _) => Task.FromResult(RemoteFileListResult.Ok(new[]
        {
            new RemoteFileMatch("a.pdf", 100),
            new RemoteFileMatch("b.pdf", 100)
        }));

        var perVpsActive = new Dictionary<string, int>(StringComparer.Ordinal);
        var maxPerVpsActive = new Dictionary<string, int>(StringComparer.Ordinal);
        var gate = new object();
        var bothVpsStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        fixture.Transfer.Handler = async (vps, _, file, _, _) =>
        {
            lock (gate)
            {
                perVpsActive.TryGetValue(vps.Id, out var current);
                perVpsActive[vps.Id] = current + 1;
                maxPerVpsActive.TryGetValue(vps.Id, out var max);
                maxPerVpsActive[vps.Id] = Math.Max(max, current + 1);

                if (perVpsActive.Values.Count(value => value > 0) >= 2)
                {
                    bothVpsStarted.TrySetResult();
                }
            }

            await bothVpsStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

            lock (gate)
            {
                perVpsActive[vps.Id]--;
            }

            return new TransferResult(
                TransferStatus.Success,
                $"Berhasil mengunduh {file.FileName}.",
                $"/backup/{file.FileName}",
                $"/tmp/downloads/{file.FileName}",
                file.Length);
        };

        var firstRun = fixture.Coordinator.RunRuleAsync(fixture.Vps, firstRule);
        var secondRun = fixture.Coordinator.RunRuleAsync(fixture.Vps, secondRule);
        var otherRun = fixture.Coordinator.RunRuleAsync(secondVps, otherVpsRule);

        await Task.WhenAll(firstRun, secondRun, otherRun);

        Assert.True(maxPerVpsActive[fixture.Vps.Id] <= 1);
        Assert.True(maxPerVpsActive[secondVps.Id] <= 1);
        Assert.True(
            maxPerVpsActive.Values.Count(value => value > 0) >= 2,
            "Downloads on different VPS profiles should run in parallel.");
    }

    [Fact]
    public async Task SaveAsync_DoesNotPersistTransientRunningStatus()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();
        var transferStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseTransfer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        fixture.Transfer.Handler = async (_, _, _, _, _) =>
        {
            transferStarted.TrySetResult();
            await releaseTransfer.Task;
            return new TransferResult(
                TransferStatus.Success, "ok", "/remote/access.log", "/local/access.log", 10);
        };

        var run = fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);
        await transferStarted.Task;

        Assert.Equal(TransferStatus.Running, rule.LastStatus);

        await fixture.Coordinator.SaveAsync();

        var savedRule = Assert.Single(fixture.Store.LastSavedSettings!.DownloadRules);
        Assert.Null(savedRule.LastStatus);

        releaseTransfer.SetResult();
        await run;

        Assert.Equal(TransferStatus.Success, rule.LastStatus);
    }

    [Fact]
    public async Task WaitForIdleAsync_TracksRunningTransfers()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();
        var transferStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseTransfer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        fixture.Transfer.Handler = async (_, _, _, _, _) =>
        {
            transferStarted.TrySetResult();
            await releaseTransfer.Task;
            return new TransferResult(
                TransferStatus.Success, "ok", "/remote/access.log", "/local/access.log", 10);
        };

        var run = fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);
        await transferStarted.Task;

        Assert.False(await fixture.Coordinator.WaitForIdleAsync(TimeSpan.FromMilliseconds(50)));

        releaseTransfer.SetResult();
        await run;

        Assert.True(await fixture.Coordinator.WaitForIdleAsync(TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void RemoveVps_DeletesItsRules()    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();

        fixture.Coordinator.RemoveVps(fixture.Vps.Id);

        Assert.Empty(fixture.Coordinator.Settings.VpsProfiles);
        Assert.Empty(fixture.Coordinator.Settings.DownloadRules);
        Assert.DoesNotContain(fixture.Coordinator.Settings.DownloadRules, candidate => candidate.Id == rule.Id);
    }

    [Fact]
    public void GetScheduledRules_SkipsDisabledRules()
    {
        using var fixture = new CoordinatorFixture();
        var enabled = fixture.AddRule("enabled");
        var disabledRule = fixture.AddRule("disabled-rule");
        disabledRule.IsEnabled = false;

        var entries = fixture.Coordinator.GetScheduledRules();

        Assert.Single(entries);
        Assert.Equal(enabled.Id, entries[0].Rule.Id);
    }

    [Fact]
    public void GetScheduledRules_SkipsRulesForDisabledVps()
    {
        using var fixture = new CoordinatorFixture();
        fixture.AddRule("enabled");
        fixture.Vps.IsEnabled = false;

        Assert.Empty(fixture.Coordinator.GetScheduledRules());
    }

    private sealed class CoordinatorFixture : IDisposable
    {
        public CoordinatorFixture()
        {
            Vps = new VpsProfile
            {
                Id = "vps1",
                Name = "VPS-Test",
                Host = "127.0.0.1",
                Username = "tester",
                AuthMethod = AuthMethodType.Password,
                Password = "secret"
            };
            Store = new FakeConfigStore();
            Transfer = new FakeTransferService();
            var settings = new AppSettings();
            settings.VpsProfiles.Add(Vps);
            Coordinator = new DownloadCoordinator(Store, Transfer, settings);
        }

        public VpsProfile Vps { get; }

        public FakeConfigStore Store { get; }

        public FakeTransferService Transfer { get; }

        public DownloadCoordinator Coordinator { get; }

        public DownloadRuleConfig AddRule(string name = "rule")
        {
            var rule = new DownloadRuleConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                VpsId = Vps.Id,
                RuleName = name,
                RemoteDirectory = "/var/log",
                FileNamePattern = "access_*.log",
                LocalDownloadDirectory = "/tmp/downloads",
                IsEnabled = true,
                Schedule = new ScheduleConfig
                {
                    IsAutoScheduleEnabled = true,
                    IntervalType = ScheduleConfig.TypeIntervalMinutes,
                    IntervalMinutes = 60
                }
            };
            Vps.IsEnabled = true;
            Coordinator.AddOrUpdateRule(rule);
            return rule;
        }

        public void Dispose() => Coordinator.Dispose();
    }

    private sealed class FakeTransferService : IScpTransferService
    {
        public Func<VpsProfile, DownloadRuleConfig, CancellationToken, Task<RemoteFileListResult>> ListHandler { get; set; } =
            (_, _, _) => Task.FromResult(RemoteFileListResult.Ok(new[]
            {
                new RemoteFileMatch("access_2026-12-14.log", 42)
            }));

        public Func<VpsProfile, DownloadRuleConfig, RemoteFileMatch, IProgress<TransferProgressInfo>?, CancellationToken, Task<TransferResult>> Handler { get; set; } =
            (_, _, file, _, _) => Task.FromResult(new TransferResult(
                TransferStatus.Success,
                $"Berhasil mengunduh {file.FileName}.",
                $"/var/log/{file.FileName}",
                $"/tmp/downloads/{file.FileName}",
                file.Length));

        public Task<ConnectionTestResult> TestConnectionAsync(
            VpsProfile vps,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ConnectionTestResult(true, "ok"));

        public Task<RemoteFileListResult> ListMatchingFilesAsync(
            VpsProfile vps,
            DownloadRuleConfig rule,
            CancellationToken cancellationToken = default) =>
            ListHandler(vps, rule, cancellationToken);

        public Task<TransferResult> DownloadFileAsync(
            VpsProfile vps,
            DownloadRuleConfig rule,
            RemoteFileMatch file,
            IProgress<TransferProgressInfo>? progress = null,
            CancellationToken cancellationToken = default) =>
            Handler(vps, rule, file, progress, cancellationToken);
    }

    private sealed class FakeConfigStore : IConfigStore
    {
        public int SaveCount { get; private set; }

        public AppSettings? LastSavedSettings { get; private set; }

        public string ConfigDirectory => "/tmp";

        public string ConfigFilePath => "/tmp/config.json";

        public string LogFilePath => "/tmp/logs.json";

        public string? LastLoadWarning => null;

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppSettings());

        public Task SaveConfigAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            LastSavedSettings = settings;
            return Task.CompletedTask;
        }

        public Task SaveLogsAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }
}
