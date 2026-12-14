using Avalonia.Controls;
using Avalonia.Interactivity;
using EasySCP.ViewModels;

namespace EasySCP.Views;

public partial class LogViewerWindow : Window
{
    public LogViewerWindow()
        : this(new LogViewerViewModel(Array.Empty<EasySCP.Models.TransferLogRecord>()))
    {
    }

    public LogViewerWindow(LogViewerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close(true);
    }
}
