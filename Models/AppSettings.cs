namespace EasySCP.Models;

public sealed class AppSettings
{
    public int Version { get; set; } = 1;

    public int SchedulerTickSeconds { get; set; } = 30;

    public int MaxLogEntries { get; set; } = 1000;

    public string Language { get; set; } = "en";

    public string Theme { get; set; } = "system";

    public WindowPlacement Window { get; set; } = new();

    public List<VpsProfile> VpsProfiles { get; set; } = new();

    public List<DownloadRuleConfig> DownloadRules { get; set; } = new();

    public List<TransferLogRecord> Logs { get; set; } = new();
}
