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

public sealed record RemoteFileMatch(string FileName, long Length);

public sealed record RemoteFileListResult(
    string Status,
    string Message,
    IReadOnlyList<RemoteFileMatch> Files)
{
    public bool Success => Status == TransferStatus.Success;

    public static RemoteFileListResult Ok(IReadOnlyList<RemoteFileMatch> files) =>
        new(TransferStatus.Success, string.Empty, files);

    public static RemoteFileListResult Failed(string message) =>
        new(TransferStatus.Failed, message, Array.Empty<RemoteFileMatch>());
}

public sealed record TransferProgressInfo(
    string RuleId,
    string VpsName,
    string RuleName,
    string FileName,
    long BytesTransferred,
    long TotalBytes);

public interface IScpTransferService
{
    Task<ConnectionTestResult> TestConnectionAsync(VpsProfile vps, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists every file matching the rule's pattern. All matches are returned so a
    /// single rule can download more than one file per run.
    /// </summary>
    Task<RemoteFileListResult> ListMatchingFilesAsync(
        VpsProfile vps,
        DownloadRuleConfig rule,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads a single file that was previously returned by
    /// <see cref="ListMatchingFilesAsync"/>.
    /// </summary>
    Task<TransferResult> DownloadFileAsync(
        VpsProfile vps,
        DownloadRuleConfig rule,
        RemoteFileMatch file,
        IProgress<TransferProgressInfo>? progress = null,
        CancellationToken cancellationToken = default);
}
