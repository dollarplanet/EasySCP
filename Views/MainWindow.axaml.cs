using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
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
    private static readonly Geometry EnterFullscreenIcon =
        Geometry.Parse("M7 14H5v5h5v-2H7v-3zm-2-4h2V7h3V5H5v5zm12 7h-3v2h5v-5h-2v3zM14 5v2h3v3h2V5h-5z");
    private static readonly Geometry ExitFullscreenIcon =
        Geometry.Parse("M5 16h3v3h2v-5H5v2zm3-8H5v2h5V5H8v3zm6 11h2v-3h3v-2h-5v5zm2-11V5h-2v5h5V8h-3z");
    private WindowState _windowStateBeforeFullscreen = WindowState.Normal;
    private Size _normalSize;
    private PixelPoint? _normalPosition;
    private DispatcherTimer? _placementSaveTimer;
    private bool _restoringWindowPlacement;
    private bool _closeRequested;
    private bool _shutdownComplete;

    public MainWindow()
        : this(new JsonConfigStore(new LocalKeySecretProtector()), new ScpTransferService())
    {
    }

    public MainWindow(IConfigStore configStore, IScpTransferService transferService, AppSettings? initialSettings = null)
    {
        InitializeComponent();
        VersionTextBlock.Text = GetAppVersion();
        RestoreWindowPlacement(initialSettings?.Window);

        _viewModel = new MainWindowViewModel(
            configStore,
            transferService,
            new DialogService(this),
            initialSettings);
        DataContext = _viewModel;

        BuildLanguageMenu();
        _themeButtons = [ThemeSystemOption, ThemeLightOption, ThemeDarkOption, ThemeHackerOption];
        UpdateThemeSelection();
        UpdateFullscreenVisuals();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        Opened += OnOpened;
    }

    private static string GetAppVersion()
    {
        var informationalVersion = typeof(MainWindow).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()
            ?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace(informationalVersion))
        {
            // Strip source revision metadata (e.g. "1.0.0+abc123").
            var plusIndex = informationalVersion.IndexOf('+');
            if (plusIndex >= 0)
            {
                informationalVersion = informationalVersion[..plusIndex];
            }

            return $"v{informationalVersion}";
        }

        var version = typeof(MainWindow).Assembly.GetName().Version;
        return version is null ? string.Empty : $"v{version.ToString(3)}";
    }

    private void RestoreWindowPlacement(WindowPlacement? saved)
    {
        _restoringWindowPlacement = true;
        try
        {
            WindowStartupLocation = WindowStartupLocation.Manual;

            var screens = new List<ScreenArea>();
            try
            {
                foreach (var screen in Screens.All)
                {
                    var area = screen.WorkingArea;
                    screens.Add(new ScreenArea(
                        area.X,
                        area.Y,
                        area.Width,
                        area.Height,
                        screen.Scaling,
                        screen.IsPrimary));
                }
            }
            catch (Exception)
            {
                // Screen information is not available everywhere; fall back to
                // defaults and the saved position when possible.
            }

            var resolved = WindowPlacementService.Resolve(saved, screens, MinWidth, MinHeight);
            Width = resolved.Width;
            Height = resolved.Height;
            _normalSize = new Size(resolved.Width, resolved.Height);

            if (resolved.X is int x && resolved.Y is int y)
            {
                Position = new PixelPoint(x, y);
                _normalPosition = new PixelPoint(x, y);
            }

            WindowState = resolved.State switch
            {
                WindowPlacement.StateMaximized => WindowState.Maximized,
                WindowPlacement.StateFullscreen => WindowState.FullScreen,
                _ => WindowState.Normal
            };
        }
        finally
        {
            _restoringWindowPlacement = false;
        }

        PositionChanged += OnWindowPositionChanged;
        Resized += OnWindowResized;
    }

    private void OnWindowPositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (_restoringWindowPlacement || WindowState != WindowState.Normal)
        {
            return;
        }

        _normalPosition = e.Point;
        SchedulePlacementSave();
    }

    private void OnWindowResized(object? sender, WindowResizedEventArgs e)
    {
        if (_restoringWindowPlacement || WindowState != WindowState.Normal)
        {
            return;
        }

        _normalSize = e.ClientSize;
        SchedulePlacementSave();
    }

    private WindowPlacement CaptureWindowPlacement()
    {
        var state = WindowState switch
        {
            WindowState.Maximized => WindowPlacement.StateMaximized,
            WindowState.FullScreen => WindowPlacement.StateFullscreen,
            _ => WindowPlacement.StateNormal
        };

        int? x = null;
        int? y = null;
        if (_normalPosition is { } position)
        {
            x = position.X;
            y = position.Y;
        }

        return new WindowPlacement
        {
            Width = _normalSize.Width,
            Height = _normalSize.Height,
            X = x,
            Y = y,
            State = state
        };
    }

    private void SchedulePlacementSave()
    {
        if (_restoringWindowPlacement || _closeRequested || _shutdownComplete)
        {
            return;
        }

        if (_placementSaveTimer is null)
        {
            _placementSaveTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(750)
            };
            _placementSaveTimer.Tick += OnPlacementSaveTimerTick;
        }

        _placementSaveTimer.Stop();
        _placementSaveTimer.Start();
    }

    private void OnPlacementSaveTimerTick(object? sender, EventArgs e)
    {
        _placementSaveTimer?.Stop();
        if (_closeRequested || _shutdownComplete)
        {
            return;
        }

        _ = _viewModel.SaveWindowPlacementAsync(CaptureWindowPlacement());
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
        UpdateFullscreenVisuals();
    }

    private void FullscreenButton_Click(object? sender, RoutedEventArgs e)
    {
        ToggleFullscreen();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.F11)
        {
            return;
        }

        e.Handled = true;
        ToggleFullscreen();
    }

    private void ToggleFullscreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _windowStateBeforeFullscreen;
            return;
        }

        _windowStateBeforeFullscreen = WindowState == WindowState.Maximized
            ? WindowState.Maximized
            : WindowState.Normal;
        WindowState = WindowState.FullScreen;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty)
        {
            UpdateFullscreenVisuals();
            SchedulePlacementSave();
        }
    }

    private void UpdateFullscreenVisuals()
    {
        var isFullscreen = WindowState == WindowState.FullScreen;
        FullscreenIcon.Data = isFullscreen ? ExitFullscreenIcon : EnterFullscreenIcon;
        ToolTip.SetTip(
            FullscreenButton,
            LocalizationService.Instance[isFullscreen ? "Fullscreen_ExitTooltip" : "Fullscreen_EnterTooltip"]);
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
        _placementSaveTimer?.Stop();
        try
        {
            await _viewModel.SaveWindowPlacementAsync(CaptureWindowPlacement());
            await _viewModel.ShutdownAsync();
        }
        finally
        {
            _shutdownComplete = true;
            Close();
        }
    }
}
