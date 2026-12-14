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

        fixture.Transfer.Handler = async (_, _, _) =>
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
        fixture.Transfer.Handler = (_, _, _) => Task.FromResult(
            TransferResult.Failed("Autentikasi SSH ditolak."));

        var log = await fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);

        Assert.NotNull(log);
        Assert.Equal(TransferStatus.Failed, log!.Status);
        Assert.False(log.Success);
        Assert.Equal(TransferStatus.Failed, rule.LastStatus);
        Assert.Contains("Autentikasi", log.Message);
    }

    [Fact]
    public async Task RunRule_RedactsPasswordFromUnexpectedErrors()
    {
        using var fixture = new CoordinatorFixture();
        var rule = fixture.AddRule();
        fixture.Vps.Password = "RahasiaSekali123";
        fixture.Transfer.Handler = (_, _, _) =>
            Task.FromException<TransferResult>(new InvalidOperationException("boom RahasiaSekali123"));

        var log = await fixture.Coordinator.RunRuleAsync(fixture.Vps, rule);

        Assert.NotNull(log);
        Assert.DoesNotContain("RahasiaSekali123", log!.Message);
        Assert.Contains("***", log.Message);
    }

    [Fact]
    public void RemoveVps_DeletesItsRules()
    {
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
        public Func<VpsProfile, DownloadRuleConfig, CancellationToken, Task<TransferResult>> Handler { get; set; } =
            (_, _, _) => Task.FromResult(new TransferResult(
                TransferStatus.Success,
                "Berhasil mengunduh access_2026-12-14.log.",
                "/var/log/access_2026-12-14.log",
                "/tmp/downloads/access_2026-12-14.log",
                42));

        public Task<ConnectionTestResult> TestConnectionAsync(
            VpsProfile vps,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ConnectionTestResult(true, "ok"));

        public Task<TransferResult> DownloadRuleAsync(
            VpsProfile vps,
            DownloadRuleConfig rule,
            CancellationToken cancellationToken = default) =>
            Handler(vps, rule, cancellationToken);
    }

    private sealed class FakeConfigStore : IConfigStore
    {
        public int SaveCount { get; private set; }

        public string ConfigDirectory => "/tmp";

        public string ConfigFilePath => "/tmp/config.json";

        public string LogFilePath => "/tmp/logs.json";

        public string? LastLoadWarning => null;

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppSettings());

        public Task SaveConfigAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }

        public Task SaveLogsAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }
}
