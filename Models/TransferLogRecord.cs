using System.Text.Json.Serialization;

namespace EasySCP.Models;

public sealed class TransferLogRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;

    public string VpsName { get; set; } = string.Empty;

    public string RuleName { get; set; } = string.Empty;

    public string RemoteFilePath { get; set; } = string.Empty;

    public string LocalFilePath { get; set; } = string.Empty;

    public long FileSizeBytes { get; set; }

    public bool Success { get; set; }

    public string Status { get; set; } = TransferStatus.Failed;

    public string Message { get; set; } = string.Empty;

    [JsonIgnore]
    public string TimestampText => Timestamp.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss");

    [JsonIgnore]
    public string FileSizeText
    {
        get
        {
            if (FileSizeBytes <= 0)
            {
                return "-";
            }

            string[] units = ["B", "KB", "MB", "GB", "TB"];
            double value = FileSizeBytes;
            var unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            return $"{value:0.##} {units[unit]}";
        }
    }

    [JsonIgnore]
    public string StatusLabel => Status switch
    {
        TransferStatus.Success => "Sukses",
        TransferStatus.Skipped => "Dilewati",
        TransferStatus.Running => "Berjalan",
        TransferStatus.Queued => "Menunggu",
        TransferStatus.Cancelled => "Dibatalkan",
        _ => "Gagal"
    };

    [JsonIgnore]
    public bool IsSuccess => Status == TransferStatus.Success;

    [JsonIgnore]
    public bool IsFailed => Status == TransferStatus.Failed;

    [JsonIgnore]
    public bool IsSkipped => Status == TransferStatus.Skipped;

    [JsonIgnore]
    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);
}
