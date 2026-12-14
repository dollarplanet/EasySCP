using System.Globalization;
using EasySCP.Models;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace EasySCP.Services;

public sealed class ScpTransferService : IScpTransferService
{
    private const int CopyBufferSize = 81920;

    public async Task<ConnectionTestResult> TestConnectionAsync(
        VpsProfile vps,
        CancellationToken cancellationToken = default)
    {
        var validationError = ValidateVps(vps);
        if (validationError is not null)
        {
            return new ConnectionTestResult(false, validationError);
        }

        try
        {
            using var client = new SftpClient(CreateConnectionInfo(vps));
            await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
            var workingDirectory = client.WorkingDirectory;
            return new ConnectionTestResult(
                true,
                $"Koneksi berhasil ke {vps.Host}:{vps.Port} (user {vps.Username}, direktori awal {workingDirectory}).");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, FormatError("Koneksi gagal", ex, vps));
        }
    }

    public async Task<TransferResult> DownloadRuleAsync(
        VpsProfile vps,
        DownloadRuleConfig rule,
        CancellationToken cancellationToken = default)
    {
        var validationError = ValidateRule(vps, rule);
        if (validationError is not null)
        {
            return TransferResult.Failed(validationError);
        }

        var localDirectory = PathHelper.ExpandUserHome(rule.LocalDownloadDirectory);
        var remoteDirectory = NormalizeRemoteDirectory(rule.RemoteDirectory);
        var expandedPattern = RemoteFileMatcher.ExpandDatePlaceholders(
            rule.FileNamePattern.Trim(),
            DateTimeOffset.Now);

        try
        {
            Directory.CreateDirectory(localDirectory);
        }
        catch (Exception ex)
        {
            return TransferResult.Failed(
                FormatError("Folder tujuan tidak dapat dibuat/diakses", ex, vps));
        }

        try
        {
            var remoteFileName = await ResolveRemoteFileNameAsync(
                vps,
                remoteDirectory,
                expandedPattern,
                cancellationToken).ConfigureAwait(false);

            if (remoteFileName is null)
            {
                return TransferResult.Skipped(
                    $"Tidak ada file yang cocok dengan pola '{rule.FileNamePattern}' di {remoteDirectory}.");
            }

            var safeFileName = Path.GetFileName(remoteFileName);
            if (string.IsNullOrWhiteSpace(safeFileName) || safeFileName is "." or "..")
            {
                return TransferResult.Failed("Nama file remote tidak valid.");
            }

            var remoteFilePath = CombineRemotePath(remoteDirectory, safeFileName);
            var localFilePath = Path.Combine(localDirectory, safeFileName);

            if (File.Exists(localFilePath) && !rule.OverwriteExisting)
            {
                return TransferResult.Skipped(
                    "File lokal sudah ada dan opsi overwrite nonaktif.",
                    remoteFilePath,
                    localFilePath);
            }

            var tempFilePath = localFilePath + ".part";
            try
            {
                if (File.Exists(tempFilePath))
                {
                    File.Delete(tempFilePath);
                }

                await DownloadWithScpAsync(vps, remoteFilePath, tempFilePath, cancellationToken)
                    .ConfigureAwait(false);

                var length = new FileInfo(tempFilePath).Length;
                File.Move(tempFilePath, localFilePath, true);

                return new TransferResult(
                    TransferStatus.Success,
                    $"Berhasil mengunduh {safeFileName}.",
                    remoteFilePath,
                    localFilePath,
                    length);
            }
            catch (OperationCanceledException)
            {
                TryDeleteFile(tempFilePath);
                throw;
            }
            catch (Exception ex)
            {
                TryDeleteFile(tempFilePath);
                return new TransferResult(
                    TransferStatus.Failed,
                    FormatError("Unduhan gagal", ex, vps),
                    remoteFilePath,
                    localFilePath,
                    0);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new TransferResult(
                TransferStatus.Failed,
                FormatError("Unduhan gagal", ex, vps),
                remoteDirectory,
                localDirectory,
                0);
        }
    }

    private static async Task DownloadWithScpAsync(
        VpsProfile vps,
        string remoteFilePath,
        string tempFilePath,
        CancellationToken cancellationToken)
    {
        using var client = new ScpClient(CreateConnectionInfo(vps), RemotePathTransformation.ShellQuote)
        {
            OperationTimeout = TimeSpan.FromMinutes(30)
        };
        await client.ConnectAsync(cancellationToken).ConfigureAwait(false);

        await using var fileStream = new FileStream(
            tempFilePath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            CopyBufferSize,
            useAsync: true);

        using var cancellationRegistration = cancellationToken.Register(() =>
        {
            try
            {
                client.Dispose();
            }
            catch (Exception)
            {
                // Cancellation is best effort.
            }
        });

        try
        {
            await Task.Run(() => client.Download(remoteFilePath, fileStream), CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        await fileStream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string?> ResolveRemoteFileNameAsync(
        VpsProfile vps,
        string remoteDirectory,
        string expandedPattern,
        CancellationToken cancellationToken)
    {
        using var client = new SftpClient(CreateConnectionInfo(vps));
        await client.ConnectAsync(cancellationToken).ConfigureAwait(false);

        if (!RemoteFileMatcher.ContainsWildcard(expandedPattern))
        {
            try
            {
                await client.GetAttributesAsync(
                    CombineRemotePath(remoteDirectory, expandedPattern),
                    cancellationToken).ConfigureAwait(false);
                return expandedPattern;
            }
            catch (SftpPathNotFoundException)
            {
                return null;
            }
        }

        var entries = new List<RemoteFileEntry>();
        await foreach (var file in client.ListDirectoryAsync(remoteDirectory, cancellationToken)
                           .ConfigureAwait(false))
        {
            if (!file.IsRegularFile || file.Name is "." or "..")
            {
                continue;
            }

            entries.Add(new RemoteFileEntry(file.Name, file.LastWriteTimeUtc, file.Length));
        }

        return RemoteFileMatcher.FindBestMatch(expandedPattern, entries)?.Name;
    }

    private static ConnectionInfo CreateConnectionInfo(VpsProfile vps)
    {
        AuthenticationMethod authenticationMethod;
        if (vps.AuthMethod == AuthMethodType.SshKey)
        {
            var keyPath = PathHelper.ExpandUserHome(vps.PrivateKeyPath);
            var keyFile = string.IsNullOrEmpty(vps.KeyPassphrase)
                ? new PrivateKeyFile(keyPath)
                : new PrivateKeyFile(keyPath, vps.KeyPassphrase);
            authenticationMethod = new PrivateKeyAuthenticationMethod(vps.Username.Trim(), keyFile);
        }
        else
        {
            authenticationMethod = new PasswordAuthenticationMethod(vps.Username.Trim(), vps.Password ?? string.Empty);
        }

        return new ConnectionInfo(vps.Host.Trim(), vps.Port, vps.Username.Trim(), authenticationMethod)
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
    }

    private static string? ValidateVps(VpsProfile vps)
    {
        if (string.IsNullOrWhiteSpace(vps.Host))
        {
            return "Host VPS belum diisi.";
        }

        if (vps.Port is < 1 or > 65535)
        {
            return "Port SSH tidak valid (1-65535).";
        }

        if (string.IsNullOrWhiteSpace(vps.Username))
        {
            return "Username SSH belum diisi.";
        }

        if (vps.AuthMethod == AuthMethodType.SshKey)
        {
            if (string.IsNullOrWhiteSpace(vps.PrivateKeyPath))
            {
                return "Path SSH private key belum diisi.";
            }

            var keyPath = PathHelper.ExpandUserHome(vps.PrivateKeyPath);
            if (!File.Exists(keyPath))
            {
                return $"File SSH private key tidak ditemukan: {keyPath}";
            }
        }
        else if (string.IsNullOrEmpty(vps.Password))
        {
            return "Password SSH belum diisi.";
        }

        return null;
    }

    private static string? ValidateRule(VpsProfile vps, DownloadRuleConfig rule)
    {
        var vpsError = ValidateVps(vps);
        if (vpsError is not null)
        {
            return vpsError;
        }

        if (string.IsNullOrWhiteSpace(rule.RemoteDirectory))
        {
            return "Direktori remote belum diisi.";
        }

        if (string.IsNullOrWhiteSpace(rule.FileNamePattern))
        {
            return "Pola/nama file belum diisi.";
        }

        if (string.IsNullOrWhiteSpace(rule.LocalDownloadDirectory))
        {
            return "Folder download lokal belum diisi.";
        }

        return null;
    }

    private static string FormatError(string prefix, Exception ex, VpsProfile vps)
    {
        var detail = ex switch
        {
            SshAuthenticationException => "Autentikasi SSH ditolak.",
            SftpPathNotFoundException => "Path tidak ditemukan di server.",
            SftpPermissionDeniedException => "Akses ditolak oleh server.",
            SshConnectionException => "Koneksi SSH terputus atau tidak dapat dibuka.",
            _ => ex.Message
        };

        return SecretRedactor.Redact($"{prefix}: {detail}", vps.Password, vps.KeyPassphrase);
    }

    private static string NormalizeRemoteDirectory(string directory)
    {
        var value = directory.Trim();
        if (value.Length > 1)
        {
            value = value.TrimEnd('/');
        }

        return string.IsNullOrEmpty(value) ? "/" : value;
    }

    private static string CombineRemotePath(string directory, string fileName)
    {
        if (directory == "/")
        {
            return "/" + fileName;
        }

        return directory.TrimEnd('/') + "/" + fileName;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
            // Leftover .part files can be cleaned up manually.
        }
    }
}
