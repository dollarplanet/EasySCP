using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using EasySCP.Localization;
using EasySCP.ViewModels;

namespace EasySCP.Views;

public partial class DownloadRuleEditorWindow : Window
{
    private readonly DownloadRuleEditorViewModel _viewModel;

    public DownloadRuleEditorWindow()
        : this(new DownloadRuleEditorViewModel(null, string.Empty))
    {
    }

    public DownloadRuleEditorWindow(DownloadRuleEditorViewModel viewModel)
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

    private async void BrowseFolder_Click(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationService.Instance["RuleEditor_PickFolderTitle"],
            AllowMultiple = false
        });

        var path = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        if (!string.IsNullOrWhiteSpace(path))
        {
            _viewModel.LocalDownloadDirectory = path;
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }

    private async void FileNamePatternHelp_Click(object? sender, RoutedEventArgs e)
    {
        var window = new FileNamePatternHelpWindow();
        await window.ShowDialog(this);
    }
}
