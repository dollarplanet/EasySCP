using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using EasySCP.Localization;
using EasySCP.Models;
using EasySCP.Services;
using EasySCP.ViewModels;

namespace EasySCP.Views;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private readonly List<RadioButton> _languageButtons = new();
    private readonly RadioButton[] _themeButtons;
    private bool _closeRequested;
    private bool _shutdownComplete;

    public MainWindow()
        : this(new JsonConfigStore(new LocalKeySecretProtector()), new ScpTransferService())
    {
    }

    public MainWindow(IConfigStore configStore, IScpTransferService transferService, AppSettings? initialSettings = null)
    {
        InitializeComponent();

        _viewModel = new MainWindowViewModel(
            configStore,
            transferService,
            new DialogService(this),
            initialSettings);
        DataContext = _viewModel;

        BuildLanguageMenu();
        _themeButtons = [ThemeSystemOption, ThemeLightOption, ThemeDarkOption, ThemeHackerOption];
        UpdateThemeSelection();
        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        Opened += OnOpened;
    }

    private void BuildLanguageMenu()
    {
        var panel = new StackPanel
        {
            Spacing = 2,
            MinWidth = 170
        };

        foreach (var language in LocalizationService.Instance.Languages)
        {
            var item = new RadioButton
            {
                GroupName = "EasySCPLanguage",
                Content = language.NativeName,
                Tag = language.Code
            };
            item.Classes.Add("language");
            item.Click += Language_Click;
            _languageButtons.Add(item);
            panel.Children.Add(item);
        }

        LanguageButton.Flyout = new Flyout
        {
            Content = panel,
            Placement = PlacementMode.BottomEdgeAlignedRight
        };

        UpdateLanguageSelection();
    }

    private void Language_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string code })
        {
            return;
        }

        _viewModel.SelectLanguage(code);
        UpdateLanguageSelection();
        LanguageButton.Flyout?.Hide();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        UpdateLanguageSelection();
    }

    private void ThemeOption_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string code })
        {
            return;
        }

        ThemeService.Apply(code);
        _viewModel.SetTheme(code);
        UpdateThemeSelection();
        ThemeButton.Flyout?.Hide();
    }

    private void UpdateThemeSelection()
    {
        var currentTheme = _viewModel.CurrentTheme;
        foreach (var option in _themeButtons)
        {
            option.IsChecked = string.Equals(option.Tag as string, currentTheme, StringComparison.Ordinal);
        }
    }

    private void UpdateLanguageSelection()
    {
        var currentCode = LocalizationService.Instance.CurrentLanguage.Code;
        foreach (var item in _languageButtons)
        {
            item.IsChecked = string.Equals(item.Tag as string, currentCode, StringComparison.Ordinal);
        }
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            _viewModel.StatusMessage = LocalizationService.Instance.Format("Status_AppStartupFailed", ex.Message);
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_shutdownComplete || e.CloseReason == WindowCloseReason.OSShutdown)
        {
            base.OnClosing(e);
            return;
        }

        // Delay the actual close until in-flight transfers are cancelled and
        // the latest configuration/logs have been persisted.
        e.Cancel = true;
        base.OnClosing(e);

        if (_closeRequested)
        {
            return;
        }

        _closeRequested = true;
        _ = ShutdownAndCloseAsync();
    }

    private async Task ShutdownAndCloseAsync()
    {
        try
        {
            await _viewModel.ShutdownAsync();
        }
        finally
        {
            _shutdownComplete = true;
            Close();
        }
    }
}
