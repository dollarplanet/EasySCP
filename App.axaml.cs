using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using EasySCP.Services;
using EasySCP.Views;

namespace EasySCP;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var secretProtector = new LocalKeySecretProtector();
            var configStore = new JsonConfigStore(secretProtector);
            var transferService = new ScpTransferService();
            desktop.MainWindow = new MainWindow(configStore, transferService);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
