using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using EasySCP.Localization;
using EasySCP.Models;
using EasySCP.Services;
using EasySCP.Views;

namespace EasySCP;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        LocalizationService.Instance.ApplyResources();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var secretProtector = new LocalKeySecretProtector();
            var configStore = new JsonConfigStore(secretProtector);
            var transferService = new ScpTransferService();

            // Load once before the window is created so a saved language is
            // applied before the first frame is rendered.
            AppSettings settings;
            try
            {
                settings = configStore.LoadAsync().GetAwaiter().GetResult();
            }
            catch (Exception)
            {
                settings = new AppSettings();
            }

            LocalizationService.Instance.SetLanguage(settings.Language);
            ThemeService.Apply(settings.Theme);
            desktop.MainWindow = new MainWindow(configStore, transferService, settings);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
