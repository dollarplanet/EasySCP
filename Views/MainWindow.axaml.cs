using Avalonia.Controls;
using EasySCP.Services;
using EasySCP.ViewModels;

namespace EasySCP.Views;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private bool _closeRequested;
    private bool _shutdownComplete;

    public MainWindow()
        : this(new JsonConfigStore(new LocalKeySecretProtector()), new ScpTransferService())
    {
    }

    public MainWindow(IConfigStore configStore, IScpTransferService transferService)
    {
        InitializeComponent();

        _viewModel = new MainWindowViewModel(configStore, transferService, new DialogService(this));
        DataContext = _viewModel;

        Opened += OnOpened;
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            _viewModel.StatusMessage = $"Aplikasi gagal dimulai: {ex.Message}";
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
