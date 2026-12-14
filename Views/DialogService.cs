using Avalonia.Controls;
using EasySCP.Models;
using EasySCP.Services;
using EasySCP.ViewModels;

namespace EasySCP.Views;

public sealed class DialogService : IDialogService
{
    private readonly Window _owner;

    public DialogService(Window owner)
    {
        _owner = owner;
    }

    public async Task<VpsProfile?> ShowVpsEditorAsync(VpsProfile? existing)
    {
        var viewModel = new VpsEditorViewModel(existing);
        var window = new VpsEditorWindow(viewModel);
        var saved = await window.ShowDialog<bool>(_owner);
        return saved ? viewModel.BuildProfile() : null;
    }

    public async Task<DownloadRuleConfig?> ShowRuleEditorAsync(DownloadRuleConfig? existing, string vpsId)
    {
        var viewModel = new DownloadRuleEditorViewModel(existing, vpsId);
        var window = new DownloadRuleEditorWindow(viewModel);
        var saved = await window.ShowDialog<bool>(_owner);
        return saved ? viewModel.BuildRule() : null;
    }

    public async Task<bool> ConfirmAsync(string title, string message)
    {
        var window = new MessageDialogWindow(title, message, isConfirm: true);
        return await window.ShowDialog<bool>(_owner);
    }

    public async Task ShowMessageAsync(string title, string message)
    {
        var window = new MessageDialogWindow(title, message, isConfirm: false);
        await window.ShowDialog<bool>(_owner);
    }

    public async Task ShowLogViewerAsync(IReadOnlyList<TransferLogRecord> logs)
    {
        var window = new LogViewerWindow(new LogViewerViewModel(logs));
        await window.ShowDialog<bool>(_owner);
    }

    public async Task ShowUsageGuideAsync()
    {
        var window = new UsageGuideWindow();
        await window.ShowDialog<bool>(_owner);
    }
}
