namespace EasySCP.Services;

public interface ISchedulerService
{
    bool IsRunning { get; }

    event EventHandler<string>? Error;

    void Start();

    Task StopAsync();
}
