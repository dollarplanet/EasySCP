using EasySCP.Models;

namespace EasySCP.Services;

public sealed record TransferResult(
    string Status,
    string Message,
    string RemoteFilePath,
    string LocalFilePath,
    long FileSizeBytes)
{
    public bool Success => Status == TransferStatus.Success;

    public static TransferResult Failed(string message) =>
        new(TransferStatus.Failed, message, string.Empty, string.Empty, 0);

    public static TransferResult Skipped(string message, string remotePath = "", string localPath = "") =>
        new(TransferStatus.Skipped, message, remotePath, localPath, 0);
}

public sealed record ConnectionTestResult(bool Success, string Message);

public interface IScpTransferService
{
    Task<ConnectionTestResult> TestConnectionAsync(VpsProfile vps, CancellationToken cancellationToken = default);

    Task<TransferResult> DownloadRuleAsync(
        VpsProfile vps,
        DownloadRuleConfig rule,
        CancellationToken cancellationToken = default);
}
