using EasySCP.Models;

namespace EasySCP.Services;

public interface IDialogService
{
    Task<VpsProfile?> ShowVpsEditorAsync(VpsProfile? existing);

    Task<DownloadRuleConfig?> ShowRuleEditorAsync(DownloadRuleConfig? existing, string vpsId);

    Task<bool> ConfirmAsync(string title, string message);

    Task ShowMessageAsync(string title, string message);

    Task ShowLogViewerAsync(IReadOnlyList<TransferLogRecord> logs);

    Task ShowUsageGuideAsync();
}
