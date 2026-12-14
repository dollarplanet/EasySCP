using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using EasySCP.Localization;
using EasySCP.ViewModels;

namespace EasySCP.Views;

public partial class VpsEditorWindow : Window
{
    private readonly VpsEditorViewModel _viewModel;

    public VpsEditorWindow()
        : this(new VpsEditorViewModel(null))
    {
    }

    public VpsEditorWindow(VpsEditorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.CloseRequested += OnCloseRequested;
    }

    private void OnCloseRequested(object? sender, bool result)
    {
        Close(result);
    }

    private async void BrowseKey_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = LocalizationService.Instance["VpsEditor_PickKeyTitle"],
            AllowMultiple = false
        });

        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (!string.IsNullOrWhiteSpace(path))
        {
            _viewModel.PrivateKeyPath = path;
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}
