using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace EasySCP.Models;

public sealed partial class DownloadRuleConfig : ObservableObject
{
    [ObservableProperty]
    private string _id = Guid.NewGuid().ToString("N");

    [ObservableProperty]
    private string _vpsId = string.Empty;

    [ObservableProperty]
    private string _ruleName = string.Empty;

    [ObservableProperty]
    private string _remoteDirectory = string.Empty;

    [ObservableProperty]
    private string _fileNamePattern = string.Empty;

    [ObservableProperty]
    private string _localDownloadDirectory = string.Empty;

    [ObservableProperty]
    private bool _overwriteExisting;

    [ObservableProperty]
    private bool _isEnabled = true;

    [ObservableProperty]
    private ScheduleConfig _schedule = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LastStatusLabel))]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    [NotifyPropertyChangedFor(nameof(IsSuccess))]
    [NotifyPropertyChangedFor(nameof(IsFailed))]
    [NotifyPropertyChangedFor(nameof(IsSkipped))]
    private DateTimeOffset? _lastRunAt;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LastStatusLabel))]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    [NotifyPropertyChangedFor(nameof(IsSuccess))]
    [NotifyPropertyChangedFor(nameof(IsFailed))]
    [NotifyPropertyChangedFor(nameof(IsSkipped))]
    private string? _lastStatus;

    [JsonIgnore]
    public string LastStatusLabel
    {
        get
        {
            if (string.IsNullOrWhiteSpace(LastStatus))
            {
                return "Belum pernah";
            }

            return LastStatus switch
            {
                TransferStatus.Running => "Berjalan",
                TransferStatus.Success => "Sukses",
                TransferStatus.Failed => "Gagal",
                TransferStatus.Skipped => "Dilewati",
                _ => LastStatus
            };
        }
    }

    [JsonIgnore]
    public bool IsRunning => LastStatus == TransferStatus.Running;

    [JsonIgnore]
    public bool IsSuccess => LastStatus == TransferStatus.Success;

    [JsonIgnore]
    public bool IsFailed => LastStatus == TransferStatus.Failed;

    [JsonIgnore]
    public bool IsSkipped => LastStatus == TransferStatus.Skipped;

    public DownloadRuleConfig Clone()
    {
        return new DownloadRuleConfig
        {
            Id = Id,
            VpsId = VpsId,
            RuleName = RuleName,
            RemoteDirectory = RemoteDirectory,
            FileNamePattern = FileNamePattern,
            LocalDownloadDirectory = LocalDownloadDirectory,
            OverwriteExisting = OverwriteExisting,
            IsEnabled = IsEnabled,
            Schedule = Schedule.Clone(),
            LastRunAt = LastRunAt,
            LastStatus = LastStatus
        };
    }

    /// <summary>
    /// Drops the transient "Running" state. A rule cannot be running before the
    /// application starts, and this status must never survive a restart or be
    /// persisted while a transfer is in flight.
    /// </summary>
    public void ClearTransientStatus()
    {
        if (LastStatus == TransferStatus.Running)
        {
            LastStatus = null;
        }
    }

    public void CopyFrom(DownloadRuleConfig other)
    {
        VpsId = other.VpsId;
        RuleName = other.RuleName;
        RemoteDirectory = other.RemoteDirectory;
        FileNamePattern = other.FileNamePattern;
        LocalDownloadDirectory = other.LocalDownloadDirectory;
        OverwriteExisting = other.OverwriteExisting;
        IsEnabled = other.IsEnabled;
        Schedule = other.Schedule.Clone();
        LastRunAt = other.LastRunAt;
        LastStatus = other.LastStatus;
    }
}
