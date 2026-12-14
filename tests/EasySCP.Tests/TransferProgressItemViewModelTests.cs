using EasySCP.Models;
using EasySCP.Services;
using EasySCP.ViewModels;

namespace EasySCP.Tests;

public sealed class TransferProgressItemViewModelTests
{
    [Fact]
    public async Task Apply_ReportsSpeedWhileDownloading()
    {
        var item = new TransferProgressItemViewModel("transfer1", "VPS-Test", "rule", _ => { });

        item.Apply(new TransferProgressInfo(
            "transfer1",
            "VPS-Test",
            "rule",
            "backup.tar.gz",
            512 * 1024,
            10 * 1024 * 1024));

        await Task.Delay(100);

        item.Apply(new TransferProgressInfo(
            "transfer1",
            "VPS-Test",
            "rule",
            "backup.tar.gz",
            4 * 1024 * 1024,
            10 * 1024 * 1024));

        Assert.True(item.HasSpeed);
        Assert.False(string.IsNullOrWhiteSpace(item.SpeedText));
        Assert.InRange(item.Percent, 40, 40.01);
    }

    [Fact]
    public void SortRank_OrdersRunningThenQueuedThenFinished()
    {
        var item = new TransferProgressItemViewModel("transfer1", "VPS-Test", "rule", _ => { });

        Assert.Equal(0, item.SortRank);

        item.Queue(new TransferProgressEventArgs(
            "transfer1",
            TransferProgressPhase.Queued,
            "VPS-Test",
            "rule",
            "10mb.pdf",
            0,
            10 * 1024 * 1024,
            TransferStatus.Queued,
            string.Empty));
        Assert.Equal(1, item.SortRank);

        item.Finish(new TransferProgressEventArgs(
            "transfer1",
            TransferProgressPhase.Finished,
            "VPS-Test",
            "rule",
            "10mb.pdf",
            10 * 1024 * 1024,
            10 * 1024 * 1024,
            TransferStatus.Success,
            "Berhasil."));
        Assert.Equal(2, item.SortRank);
    }

    [Fact]
    public void Start_MovesQueuedItemToRunningAndAllowsCancel()
    {
        var cancelled = false;
        var item = new TransferProgressItemViewModel("transfer1", "VPS-Test", "rule", _ => cancelled = true);
        item.Queue(new TransferProgressEventArgs(
            "transfer1",
            TransferProgressPhase.Queued,
            "VPS-Test",
            "rule",
            "10mb.pdf",
            0,
            10 * 1024 * 1024,
            TransferStatus.Queued,
            string.Empty));

        Assert.True(item.IsQueued);
        Assert.False(item.IsRunning);
        Assert.True(item.CanCancel);
        Assert.Equal("Menunggu", item.StatusLabel);
        Assert.Equal(10 * 1024 * 1024, item.TotalBytes);

        item.Start(new TransferProgressEventArgs(
            "transfer1",
            TransferProgressPhase.Started,
            "VPS-Test",
            "rule",
            "10mb.pdf",
            0,
            10 * 1024 * 1024,
            TransferStatus.Running,
            string.Empty));

        Assert.True(item.IsRunning);
        Assert.False(item.IsQueued);
        Assert.True(item.CanCancel);
        Assert.Equal("Berjalan", item.StatusLabel);
        Assert.Equal(10 * 1024 * 1024, item.TotalBytes);

        item.CancelCommand.Execute(null);

        Assert.True(cancelled);
        Assert.True(item.IsCancelling);
        Assert.Equal("Membatalkan", item.StatusLabel);
    }

    [Fact]
    public async Task Finish_HidesSpeedAndCompletesProgress()
    {
        var item = new TransferProgressItemViewModel("transfer1", "VPS-Test", "rule", _ => { });
        item.Apply(new TransferProgressInfo(
            "transfer1",
            "VPS-Test",
            "rule",
            "backup.tar.gz",
            512 * 1024,
            10 * 1024 * 1024));

        await Task.Delay(100);

        item.Apply(new TransferProgressInfo(
            "transfer1",
            "VPS-Test",
            "rule",
            "backup.tar.gz",
            2 * 1024 * 1024,
            10 * 1024 * 1024));

        Assert.True(item.HasSpeed);

        item.Finish(new TransferProgressEventArgs(
            "transfer1",
            TransferProgressPhase.Finished,
            "VPS-Test",
            "rule",
            "backup.tar.gz",
            10 * 1024 * 1024,
            10 * 1024 * 1024,
            TransferStatus.Success,
            "Berhasil mengunduh backup.tar.gz."));

        Assert.Equal("Sukses", item.StatusLabel);
        Assert.False(item.HasSpeed);
        Assert.Empty(item.SpeedText);
        Assert.Equal(100d, item.Percent);
        Assert.True(item.IsSuccess);
    }
}
