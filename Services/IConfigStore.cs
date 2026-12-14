using EasySCP.Models;

namespace EasySCP.Services;

public interface IConfigStore
{
    string ConfigDirectory { get; }

    string ConfigFilePath { get; }

    string LogFilePath { get; }

    string? LastLoadWarning { get; }

    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveConfigAsync(AppSettings settings, CancellationToken cancellationToken = default);

    Task SaveLogsAsync(AppSettings settings, CancellationToken cancellationToken = default);
}
