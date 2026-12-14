using System.Text.Json;
using System.Text.Json.Serialization;
using EasySCP.Localization;
using EasySCP.Models;

namespace EasySCP.Services;

public sealed class JsonConfigStore : IConfigStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ISecretProtector _protector;
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private readonly List<string> _loadWarnings = new();

    public JsonConfigStore(ISecretProtector protector, string? dataDirectory = null)
    {
        _protector = protector;
        ConfigDirectory = dataDirectory ?? LocalKeySecretProtector.DefaultDataDirectory;
        Directory.CreateDirectory(ConfigDirectory);
        ConfigFilePath = Path.Combine(ConfigDirectory, "config.json");
        LogFilePath = Path.Combine(ConfigDirectory, "logs.json");
    }

    public string ConfigDirectory { get; }

    public string ConfigFilePath { get; }

    public string LogFilePath { get; }

    public string? LastLoadWarning =>
        _loadWarnings.Count == 0 ? null : string.Join(Environment.NewLine, _loadWarnings);

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _loadWarnings.Clear();
            var settings = new AppSettings();

            if (File.Exists(ConfigFilePath))
            {
                try
                {
                    var json = await File.ReadAllTextAsync(ConfigFilePath, cancellationToken).ConfigureAwait(false);
                    var dto = JsonSerializer.Deserialize<ConfigFileDto>(json, JsonOptions);
                    if (dto is not null)
                    {
                        settings = MapFromDto(dto);
                    }
                }
                catch (Exception ex)
                {
                    BackupCorruptFile(ConfigFilePath);
                    _loadWarnings.Add(LocalizationService.Instance.Format("Config_LoadCorrupt", ex.Message));
                }
            }

            if (File.Exists(LogFilePath))
            {
                try
                {
                    var json = await File.ReadAllTextAsync(LogFilePath, cancellationToken).ConfigureAwait(false);
                    var logs = JsonSerializer.Deserialize<List<TransferLogRecord>>(json, JsonOptions) ?? new();
                    settings.Logs = logs.Take(Math.Max(10, settings.MaxLogEntries)).ToList();
                }
                catch (Exception ex)
                {
                    BackupCorruptFile(LogFilePath);
                    _loadWarnings.Add(LocalizationService.Instance.Format("Config_LogsLoadCorrupt", ex.Message));
                }
            }

            foreach (var rule in settings.DownloadRules)
            {
                if (rule.Schedule is null)
                {
                    rule.Schedule = new ScheduleConfig();
                }

                rule.Schedule.DaysOfWeek ??= new List<DayOfWeek>();

                // A persisted "Running" status means the previous session ended
                // mid-transfer; it must not lock the rule's download button.
                rule.ClearTransientStatus();
            }

            return settings;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveConfigAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dto = MapToDto(settings);
            var json = JsonSerializer.Serialize(dto, JsonOptions);
            await WriteAtomicAsync(ConfigFilePath, json, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveLogsAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var logs = settings.Logs.Take(Math.Max(10, settings.MaxLogEntries)).ToList();
            var json = JsonSerializer.Serialize(logs, JsonOptions);
            await WriteAtomicAsync(LogFilePath, json, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public void Dispose()
    {
        _ioLock.Dispose();
    }

    private AppSettings MapFromDto(ConfigFileDto dto)
    {
        var settings = new AppSettings
        {
            Version = dto.Version,
            SchedulerTickSeconds = dto.SchedulerTickSeconds > 0 ? dto.SchedulerTickSeconds : 30,
            MaxLogEntries = dto.MaxLogEntries > 0 ? dto.MaxLogEntries : 1000,
            Language = string.IsNullOrWhiteSpace(dto.Language) ? "en" : dto.Language,
            Theme = ThemeService.Normalize(dto.Theme),
            Window = MapWindowFromDto(dto.Window),
            DownloadRules = dto.DownloadRules ?? new List<DownloadRuleConfig>()
        };

        foreach (var vpsDto in dto.VpsProfiles ?? new List<VpsFileDto>())
        {
            var profile = new VpsProfile
            {
                Id = string.IsNullOrWhiteSpace(vpsDto.Id) ? Guid.NewGuid().ToString("N") : vpsDto.Id,
                Name = vpsDto.Name ?? string.Empty,
                Host = vpsDto.Host ?? string.Empty,
                Port = vpsDto.Port <= 0 ? 22 : vpsDto.Port,
                Username = vpsDto.Username ?? string.Empty,
                AuthMethod = vpsDto.AuthMethod,
                PrivateKeyPath = vpsDto.PrivateKeyPath,
                IsEnabled = vpsDto.IsEnabled
            };

            profile.Password = TryUnprotect(vpsDto.PasswordCiphertext, profile.Name, "password");
            profile.KeyPassphrase = TryUnprotect(vpsDto.KeyPassphraseCiphertext, profile.Name, "passphrase");

            settings.VpsProfiles.Add(profile);
        }

        return settings;
    }

    private string? TryUnprotect(string? ciphertext, string profileName, string field)
    {
        if (string.IsNullOrEmpty(ciphertext))
        {
            return null;
        }

        try
        {
            return _protector.Unprotect(ciphertext);
        }
        catch (Exception)
        {
            _loadWarnings.Add(
                LocalizationService.Instance.Format("Config_CredentialDecryptFailed", field, profileName));
            return null;
        }
    }

    private ConfigFileDto MapToDto(AppSettings settings)
    {
        var dto = new ConfigFileDto
        {
            Version = settings.Version,
            SchedulerTickSeconds = settings.SchedulerTickSeconds,
            MaxLogEntries = settings.MaxLogEntries,
            Language = settings.Language,
            Theme = ThemeService.Normalize(settings.Theme),
            Window = MapWindowToDto(settings.Window),
            DownloadRules = settings.DownloadRules
        };

        foreach (var profile in settings.VpsProfiles)
        {
            dto.VpsProfiles.Add(new VpsFileDto
            {
                Id = profile.Id,
                Name = profile.Name,
                Host = profile.Host,
                Port = profile.Port,
                Username = profile.Username,
                AuthMethod = profile.AuthMethod,
                PrivateKeyPath = profile.PrivateKeyPath,
                IsEnabled = profile.IsEnabled,
                PasswordCiphertext = ProtectOrNull(profile.Password),
                KeyPassphraseCiphertext = ProtectOrNull(profile.KeyPassphrase)
            });
        }

        return dto;
    }

    private static WindowPlacement MapWindowFromDto(WindowFileDto? dto)
    {
        if (dto is null)
        {
            return WindowPlacementService.Normalize(null);
        }

        return WindowPlacementService.Normalize(new WindowPlacement
        {
            Width = dto.Width,
            Height = dto.Height,
            X = dto.X,
            Y = dto.Y,
            State = dto.State ?? WindowPlacement.StateNormal
        });
    }

    private static WindowFileDto MapWindowToDto(WindowPlacement? placement)
    {
        var normalized = WindowPlacementService.Normalize(placement);
        return new WindowFileDto
        {
            Width = normalized.Width,
            Height = normalized.Height,
            X = normalized.X,
            Y = normalized.Y,
            State = normalized.State
        };
    }

    private string? ProtectOrNull(string? value)
    {
        return string.IsNullOrEmpty(value) ? null : _protector.Protect(value);
    }

    private static async Task WriteAtomicAsync(string path, string content, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = path + ".tmp";
        try
        {
            await File.WriteAllTextAsync(tempPath, content, cancellationToken).ConfigureAwait(false);
            TryRestrictFile(tempPath);
            File.Move(tempPath, path, true);
            TryRestrictFile(path);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (Exception)
            {
                // Ignore cleanup failures.
            }

            throw;
        }
    }

    private static void TryRestrictFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (Exception)
        {
            // Permission hardening is best effort.
        }
    }

    private static void BackupCorruptFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return;
            }

            var backup = $"{path}.bad-{DateTimeOffset.Now:yyyyMMddHHmmss}";
            File.Move(path, backup);
        }
        catch (Exception)
        {
            // If the backup fails the load still continues with defaults.
        }
    }

    private sealed class ConfigFileDto
    {
        public int Version { get; set; } = 1;

        public int SchedulerTickSeconds { get; set; } = 30;

        public int MaxLogEntries { get; set; } = 1000;

        public string? Language { get; set; }

        public string? Theme { get; set; }

        public WindowFileDto? Window { get; set; }

        public List<VpsFileDto> VpsProfiles { get; set; } = new();

        public List<DownloadRuleConfig> DownloadRules { get; set; } = new();
    }

    private sealed class WindowFileDto
    {
        public double Width { get; set; }

        public double Height { get; set; }

        public int? X { get; set; }

        public int? Y { get; set; }

        public string? State { get; set; }
    }

    private sealed class VpsFileDto
    {
        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string Host { get; set; } = string.Empty;

        public int Port { get; set; } = 22;

        public string Username { get; set; } = string.Empty;

        public AuthMethodType AuthMethod { get; set; } = AuthMethodType.SshKey;

        public string? PrivateKeyPath { get; set; }

        public bool IsEnabled { get; set; } = true;

        public string? PasswordCiphertext { get; set; }

        public string? KeyPassphraseCiphertext { get; set; }
    }
}
