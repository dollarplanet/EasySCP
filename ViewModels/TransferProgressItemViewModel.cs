using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EasySCP.Localization;
using EasySCP.Models;
using EasySCP.Services;

namespace EasySCP.ViewModels;

public sealed partial class TransferProgressItemViewModel : ObservableObject
{
    private readonly Action<TransferProgressItemViewModel> _cancel;
    private DateTimeOffset? _lastProgressAt;
    private long _lastProgressBytes;

    public TransferProgressItemViewModel(
        string transferId,
        string vpsName,
        string ruleName,
        Action<TransferProgressItemViewModel> cancel)
    {
        TransferId = transferId;
        VpsName = vpsName;
        RuleName = ruleName;
        _cancel = cancel;
        CancelCommand = new RelayCommand(
            () =>
            {
                BytesPerSecond = 0;
                if (IsQueued)
                {
                    // A queued file can be marked cancelled right away; the
                    // coordinator will simply skip it when its turn comes.
                    Status = TransferStatus.Cancelled;
                    Message = LocalizationService.Instance["Transfer_CancelledMessage"];
                }
                else
                {
                    IsCancelling = true;
                }

                _cancel(this);
            },
            () => CanCancel && !IsCancelling);
    }

    public string TransferId { get; }

    public string VpsName { get; }

    public string RuleName { get; }

    public IRelayCommand CancelCommand { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DetailText))]
    private string _fileName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Percent))]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate))]
    private long _bytesTransferred;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Percent))]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate))]
    private long _totalBytes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel))]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    [NotifyPropertyChangedFor(nameof(IsQueued))]
    [NotifyPropertyChangedFor(nameof(IsSuccess))]
    [NotifyPropertyChangedFor(nameof(IsFailed))]
    [NotifyPropertyChangedFor(nameof(IsSkipped))]
    [NotifyPropertyChangedFor(nameof(IsCancelled))]
    [NotifyPropertyChangedFor(nameof(CanCancel))]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate))]
    [NotifyPropertyChangedFor(nameof(Percent))]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    [NotifyPropertyChangedFor(nameof(DetailText))]
    [NotifyPropertyChangedFor(nameof(SpeedText))]
    [NotifyPropertyChangedFor(nameof(HasSpeed))]
    private string _status = TransferStatus.Running;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DetailText))]
    private string _message = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpeedText))]
    [NotifyPropertyChangedFor(nameof(HasSpeed))]
    private double _bytesPerSecond;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel))]
    [NotifyPropertyChangedFor(nameof(DetailText))]
    private bool _isCancelling;

    public string StatusLabel => IsCancelling
        ? LocalizationService.Instance["Transfer_StatusCancelling"]
        : StatusText.Label(Status);

    public bool IsRunning => Status == TransferStatus.Running;

    public bool IsQueued => Status == TransferStatus.Queued;

    public bool CanCancel => IsRunning || IsQueued;

    /// <summary>
    /// Sort weight used by the Progress panel: running first, then queued,
    /// then finished transfers.
    /// </summary>
    public int SortRank => IsRunning ? 0 : IsQueued ? 1 : 2;

    public bool IsSuccess => Status == TransferStatus.Success;

    public bool IsFailed => Status == TransferStatus.Failed;

    public bool IsSkipped => Status == TransferStatus.Skipped;

    public bool IsCancelled => Status == TransferStatus.Cancelled;

    public double Percent
    {
        get
        {
            if (TotalBytes > 0)
            {
                return Math.Clamp(BytesTransferred * 100.0 / TotalBytes, 0, 100);
            }

            return IsSuccess ? 100 : 0;
        }
    }

    public bool IsIndeterminate => IsRunning && TotalBytes <= 0;

    public string ProgressText
    {
        get
        {
            if (TotalBytes > 0)
            {
                return $"{FormatBytes(BytesTransferred)} / {FormatBytes(TotalBytes)} ({Percent:0}%)";
            }

            return IsRunning ? LocalizationService.Instance["Transfer_CalculatingSize"] : string.Empty;
        }
    }

    public string SpeedText => IsRunning && BytesPerSecond > 0
        ? FormatSpeed(BytesPerSecond)
        : string.Empty;

    public bool HasSpeed => IsRunning && BytesPerSecond > 0;

    public string DetailText
    {
        get
        {
            if (IsCancelling)
            {
                return LocalizationService.Instance["Transfer_CancellingTransfer"];
            }

            if (IsQueued && string.IsNullOrWhiteSpace(FileName))
            {
                return LocalizationService.Instance["Transfer_WaitingQueue"];
            }

            if (!IsRunning && !IsQueued && !IsSuccess && !string.IsNullOrWhiteSpace(Message))
            {
                return Message;
            }

            return string.IsNullOrWhiteSpace(FileName)
                ? LocalizationService.Instance["Transfer_Preparing"]
                : FileName;
        }
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(DetailText));
        OnPropertyChanged(nameof(ProgressText));
    }

    public void Queue(TransferProgressEventArgs args)
    {
        IsCancelling = false;

        if (!string.IsNullOrWhiteSpace(args.FileName))
        {
            FileName = args.FileName;
        }

        if (args.TotalBytes > 0)
        {
            TotalBytes = args.TotalBytes;
        }

        Status = TransferStatus.Queued;
    }

    public void Start(TransferProgressEventArgs args)
    {
        if (Status == TransferStatus.Cancelled)
        {
            return;
        }

        IsCancelling = false;

        if (!string.IsNullOrWhiteSpace(args.FileName))
        {
            FileName = args.FileName;
        }

        if (args.TotalBytes > 0)
        {
            TotalBytes = args.TotalBytes;
        }

        Status = TransferStatus.Running;
    }

    public void Apply(TransferProgressInfo info)
    {
        UpdateSpeed(info.BytesTransferred);

        if (!string.IsNullOrWhiteSpace(info.FileName))
        {
            FileName = info.FileName;
        }

        if (info.BytesTransferred > BytesTransferred)
        {
            BytesTransferred = info.BytesTransferred;
        }

        if (info.TotalBytes > 0)
        {
            TotalBytes = info.TotalBytes;
        }
    }

    public void Finish(TransferProgressEventArgs args)
    {
        IsCancelling = false;
        BytesPerSecond = 0;

        if (!string.IsNullOrWhiteSpace(args.FileName))
        {
            FileName = args.FileName;
        }

        if (args.TotalBytes > 0)
        {
            TotalBytes = args.TotalBytes;
        }

        if (args.BytesTransferred > BytesTransferred)
        {
            BytesTransferred = args.BytesTransferred;
        }

        if (args.Status == TransferStatus.Success && TotalBytes > 0)
        {
            BytesTransferred = TotalBytes;
        }

        Status = args.Status;
        Message = args.Message;
    }

    partial void OnStatusChanged(string value)
    {
        CancelCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsCancellingChanged(bool value)
    {
        CancelCommand.NotifyCanExecuteChanged();
    }

    private void UpdateSpeed(long bytesTransferred)
    {
        var now = DateTimeOffset.UtcNow;
        if (_lastProgressAt is null)
        {
            _lastProgressAt = now;
            _lastProgressBytes = bytesTransferred;
            return;
        }

        if (bytesTransferred <= _lastProgressBytes)
        {
            return;
        }

        var elapsedSeconds = (now - _lastProgressAt.Value).TotalSeconds;
        var deltaBytes = bytesTransferred - _lastProgressBytes;
        _lastProgressAt = now;
        _lastProgressBytes = bytesTransferred;

        if (elapsedSeconds < 0.05)
        {
            return;
        }

        var instantBytesPerSecond = deltaBytes / elapsedSeconds;
        BytesPerSecond = BytesPerSecond <= 0
            ? instantBytesPerSecond
            : (BytesPerSecond * 0.7) + (instantBytesPerSecond * 0.3);
    }

    private static string FormatSpeed(double bytesPerSecond)
    {
        if (bytesPerSecond <= 0)
        {
            return string.Empty;
        }

        if (bytesPerSecond >= 1024 * 1024)
        {
            return $"{bytesPerSecond / (1024 * 1024):0.##} MB/s";
        }

        if (bytesPerSecond >= 1024)
        {
            return $"{bytesPerSecond / 1024:0.#} KB/s";
        }

        return $"{bytesPerSecond:0} B/s";
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 B";
        }

        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:0.##} {units[unit]}";
    }
}
