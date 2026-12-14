using EasySCP.Models;

namespace EasySCP.Localization;

public static class StatusText
{
    public static string Label(string? status)
    {
        return status switch
        {
            TransferStatus.Success => LocalizationService.Instance["Status_Success"],
            TransferStatus.Failed => LocalizationService.Instance["Status_Failed"],
            TransferStatus.Skipped => LocalizationService.Instance["Status_Skipped"],
            TransferStatus.Running => LocalizationService.Instance["Status_Running"],
            TransferStatus.Queued => LocalizationService.Instance["Status_Queued"],
            TransferStatus.Cancelled => LocalizationService.Instance["Status_Cancelled"],
            _ => status ?? string.Empty
        };
    }
}
