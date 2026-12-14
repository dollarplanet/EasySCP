using EasySCP.Models;
using EasySCP.Services;

namespace EasySCP.Tests;

public sealed class JsonConfigStoreTests
{
    [Fact]
    public async Task SaveConfig_NeverWritesPlaintextCredentials()
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);

        var settings = BuildSettings();
        await store.SaveConfigAsync(settings);

        var json = await File.ReadAllTextAsync(store.ConfigFilePath);

        Assert.DoesNotContain("super-secret-password", json);
        Assert.DoesNotContain("private-key-passphrase", json);
        Assert.Contains("passwordCiphertext", json);
        Assert.Contains("keyPassphraseCiphertext", json);
    }

    [Fact]
    public async Task SaveConfig_OmitsComputedUiProperties()
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);

        await store.SaveConfigAsync(BuildSettings());
        var json = await File.ReadAllTextAsync(store.ConfigFilePath);

        foreach (var property in new[]
                 {
                     "authLabel", "statusLabel", "endpoint", "isDisabled",
                     "lastStatusLabel", "isRunning", "isSuccess", "isFailed", "isSkipped"
                 })
        {
            Assert.DoesNotContain($"\"{property}\"", json);
        }
    }

    [Fact]
    public async Task LoadConfig_RestoresCredentialsAndRules()
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);
        await store.SaveConfigAsync(BuildSettings());

        using var reopened = CreateStore(directory.Path);
        var loaded = await reopened.LoadAsync();

        var profile = Assert.Single(loaded.VpsProfiles);
        Assert.Equal("super-secret-password", profile.Password);
        Assert.Equal("private-key-passphrase", profile.KeyPassphrase);
        Assert.Equal(AuthMethodType.Password, profile.AuthMethod);

        var rule = Assert.Single(loaded.DownloadRules);
        Assert.Equal("Nginx Access Log", rule.RuleName);
        Assert.Equal(60, rule.Schedule.IntervalMinutes);
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Friday], rule.Schedule.DaysOfWeek);
        Assert.Equal(TransferStatus.Success, rule.LastStatus);
        Assert.Null(store.LastLoadWarning);
    }

    [Fact]
    public async Task SaveAndLoad_PersistsSelectedLanguage()
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);

        var settings = BuildSettings();
        settings.Language = "id";
        await store.SaveConfigAsync(settings);

        using var reopened = CreateStore(directory.Path);
        var loaded = await reopened.LoadAsync();

        Assert.Equal("id", loaded.Language);
    }

    [Fact]
    public async Task LoadConfig_DefaultsThemeToSystem()
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);

        var loaded = await store.LoadAsync();

        Assert.Equal(ThemeService.System, loaded.Theme);
    }

    [Theory]
    [InlineData(ThemeService.Light)]
    [InlineData(ThemeService.Dark)]
    [InlineData(ThemeService.Hacker)]
    public async Task SaveAndLoad_PersistsTheme(string theme)
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);

        var settings = BuildSettings();
        settings.Theme = theme;
        await store.SaveConfigAsync(settings);

        using var reopened = CreateStore(directory.Path);
        var loaded = await reopened.LoadAsync();

        Assert.Equal(theme, loaded.Theme);
    }

    [Fact]
    public async Task LoadConfig_NormalizesUnknownThemeToSystem()
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);
        await File.WriteAllTextAsync(store.ConfigFilePath, """
            {
              "theme": "midnight",
              "vpsProfiles": [],
              "downloadRules": []
            }
            """);

        var loaded = await store.LoadAsync();

        Assert.Equal(ThemeService.System, loaded.Theme);
    }

    [Fact]
    public async Task SaveLogs_WritesSeparateLogFile()
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);
        var settings = BuildSettings();
        settings.Logs.Add(new TransferLogRecord
        {
            VpsName = "VPS-Jakarta-01",
            RuleName = "Nginx Access Log",
            RemoteFilePath = "/var/log/nginx/access.log",
            LocalFilePath = "/tmp/access.log",
            FileSizeBytes = 2048,
            Success = true,
            Status = TransferStatus.Success,
            Message = "Berhasil mengunduh access.log."
        });

        await store.SaveConfigAsync(settings);
        await store.SaveLogsAsync(settings);

        var configJson = await File.ReadAllTextAsync(store.ConfigFilePath);
        var logsJson = await File.ReadAllTextAsync(store.LogFilePath);

        Assert.DoesNotContain("Berhasil mengunduh", configJson);
        Assert.Contains("Berhasil mengunduh", logsJson);
        Assert.DoesNotContain("statusLabel", logsJson);
        Assert.False(File.Exists(store.ConfigFilePath + ".tmp"));
        Assert.False(File.Exists(store.LogFilePath + ".tmp"));

        if (!OperatingSystem.IsWindows())
        {
            var ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            Assert.Equal(ownerOnly, File.GetUnixFileMode(store.ConfigFilePath));
            Assert.Equal(ownerOnly, File.GetUnixFileMode(store.LogFilePath));
        }
    }

    [Fact]
    public async Task LoadConfig_BacksUpCorruptFileAndFallsBackToDefaults()
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);
        await File.WriteAllTextAsync(store.ConfigFilePath, "{ definitely not json");

        var loaded = await store.LoadAsync();

        Assert.Empty(loaded.VpsProfiles);
        Assert.NotNull(store.LastLoadWarning);
        Assert.NotEmpty(Directory.GetFiles(directory.Path, "config.json.bad-*"));
        Assert.False(File.Exists(store.ConfigFilePath));
    }

    [Fact]
    public async Task LoadConfig_NormalizesMissingScheduleCollections()
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);
        await File.WriteAllTextAsync(store.ConfigFilePath, """
            {
              "vpsProfiles": [],
              "downloadRules": [
                {
                  "id": "r1",
                  "vpsId": "v1",
                  "ruleName": "Legacy",
                  "remoteDirectory": "/tmp",
                  "fileNamePattern": "*.log",
                  "localDownloadDirectory": "/tmp/out",
                  "schedule": { "isAutoScheduleEnabled": true, "intervalType": "WeeklyAtTime" }
                }
              ]
            }
            """);

        var loaded = await store.LoadAsync();

        var rule = Assert.Single(loaded.DownloadRules);
        Assert.NotNull(rule.Schedule);
        Assert.NotNull(rule.Schedule.DaysOfWeek);
        Assert.Empty(rule.Schedule.DaysOfWeek);
    }

    [Fact]
    public async Task LoadConfig_ClearsStaleRunningStatus()
    {
        using var directory = new TempDirectory();
        using var store = CreateStore(directory.Path);
        await File.WriteAllTextAsync(store.ConfigFilePath, """
            {
              "vpsProfiles": [],
              "downloadRules": [
                {
                  "id": "r1",
                  "vpsId": "v1",
                  "ruleName": "Stale",
                  "remoteDirectory": "/tmp",
                  "fileNamePattern": "*.log",
                  "localDownloadDirectory": "/tmp/out",
                  "lastStatus": "Running"
                }
              ]
            }
            """);

        var loaded = await store.LoadAsync();

        var rule = Assert.Single(loaded.DownloadRules);
        Assert.Null(rule.LastStatus);
        Assert.False(rule.IsRunning);
    }

    private static JsonConfigStore CreateStore(string directory)
    {
        return new JsonConfigStore(new LocalKeySecretProtector(directory), directory);
    }

    private static AppSettings BuildSettings()
    {
        var settings = new AppSettings();

        settings.VpsProfiles.Add(new VpsProfile
        {
            Id = "vps1",
            Name = "VPS-Jakarta-01",
            Host = "203.0.113.10",
            Port = 2222,
            Username = "deploy",
            AuthMethod = AuthMethodType.Password,
            Password = "super-secret-password",
            KeyPassphrase = "private-key-passphrase",
            IsEnabled = true
        });

        settings.DownloadRules.Add(new DownloadRuleConfig
        {
            Id = "rule1",
            VpsId = "vps1",
            RuleName = "Nginx Access Log",
            RemoteDirectory = "/var/log/nginx",
            FileNamePattern = "access_*.log",
            LocalDownloadDirectory = "/tmp/downloads/nginx",
            OverwriteExisting = true,
            IsEnabled = true,
            LastRunAt = new DateTimeOffset(2026, 12, 14, 8, 15, 0, TimeSpan.FromHours(7)),
            LastStatus = TransferStatus.Success,
            Schedule = new ScheduleConfig
            {
                IsAutoScheduleEnabled = true,
                IntervalType = ScheduleConfig.TypeIntervalMinutes,
                IntervalMinutes = 60,
                DailyTimeOfDay = "01:15",
                DaysOfWeek = [DayOfWeek.Monday, DayOfWeek.Friday],
                CatchUpWhenAppOpens = true
            }
        });

        return settings;
    }
}
