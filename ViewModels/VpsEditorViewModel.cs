using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EasySCP.Localization;
using EasySCP.Models;
using EasySCP.Services;

namespace EasySCP.ViewModels;

public sealed record VpsAuthOption(AuthMethodType Value, string Label)
{
    public override string ToString() => Label;
}

public partial class VpsEditorViewModel : ObservableObject
{
    private readonly string _id;

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private string _host;

    [ObservableProperty]
    private string _portText;

    [ObservableProperty]
    private string _username;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSshKeyAuth))]
    [NotifyPropertyChangedFor(nameof(IsPasswordAuth))]
    private VpsAuthOption _selectedAuth;

    [ObservableProperty]
    private string _password;

    [ObservableProperty]
    private string _privateKeyPath;

    [ObservableProperty]
    private string _keyPassphrase;

    [ObservableProperty]
    private bool _isEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    public VpsEditorViewModel(VpsProfile? existing)
    {
        _id = existing?.Id ?? Guid.NewGuid().ToString("N");
        _name = existing?.Name ?? string.Empty;
        _host = existing?.Host ?? string.Empty;
        _portText = (existing?.Port ?? 22).ToString();
        _username = existing?.Username ?? string.Empty;
        _password = existing?.Password ?? string.Empty;
        _privateKeyPath = existing?.PrivateKeyPath ?? string.Empty;
        _keyPassphrase = existing?.KeyPassphrase ?? string.Empty;
        _isEnabled = existing?.IsEnabled ?? true;
        _selectedAuth = AuthOptions.First(option =>
            option.Value == (existing?.AuthMethod ?? AuthMethodType.SshKey));
    }

    public event EventHandler<bool>? CloseRequested;

    public IReadOnlyList<VpsAuthOption> AuthOptions { get; } =
    [
        new(AuthMethodType.SshKey, LocalizationService.Instance["VpsEditor_AuthSshKey"]),
        new(AuthMethodType.Password, LocalizationService.Instance["VpsEditor_AuthPassword"])
    ];

    public bool IsSshKeyAuth => SelectedAuth.Value == AuthMethodType.SshKey;

    public bool IsPasswordAuth => SelectedAuth.Value == AuthMethodType.Password;

    public bool IsEditing => !string.IsNullOrEmpty(Name);

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public VpsProfile BuildProfile()
    {
        return new VpsProfile
        {
            Id = _id,
            Name = Name.Trim(),
            Host = Host.Trim(),
            Port = int.TryParse(PortText.Trim(), out var port) ? port : 22,
            Username = Username.Trim(),
            AuthMethod = SelectedAuth.Value,
            Password = SelectedAuth.Value == AuthMethodType.Password ? Password : null,
            PrivateKeyPath = SelectedAuth.Value == AuthMethodType.SshKey
                ? PathHelper.ExpandUserHome(PrivateKeyPath)
                : null,
            KeyPassphrase = SelectedAuth.Value == AuthMethodType.SshKey && !string.IsNullOrEmpty(KeyPassphrase)
                ? KeyPassphrase
                : null,
            IsEnabled = IsEnabled
        };
    }

    [RelayCommand]
    private void Save()
    {
        ErrorMessage = Validate();
        if (ErrorMessage is not null)
        {
            return;
        }

        CloseRequested?.Invoke(this, true);
    }

    private string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            return LocalizationService.Instance["VpsEditor_ErrorNameRequired"];
        }

        if (string.IsNullOrWhiteSpace(Host))
        {
            return LocalizationService.Instance["VpsEditor_ErrorHostRequired"];
        }

        if (!int.TryParse(PortText.Trim(), out var port) || port is < 1 or > 65535)
        {
            return LocalizationService.Instance["VpsEditor_ErrorPortInvalid"];
        }

        if (string.IsNullOrWhiteSpace(Username))
        {
            return LocalizationService.Instance["VpsEditor_ErrorUsernameRequired"];
        }

        if (SelectedAuth.Value == AuthMethodType.SshKey)
        {
            if (string.IsNullOrWhiteSpace(PrivateKeyPath))
            {
                return LocalizationService.Instance["VpsEditor_ErrorKeyPathRequired"];
            }

            var expanded = PathHelper.ExpandUserHome(PrivateKeyPath);
            if (!File.Exists(expanded))
            {
                return LocalizationService.Instance.Format(
                    "VpsEditor_ErrorKeyFileNotFound",
                    expanded);
            }
        }
        else if (string.IsNullOrEmpty(Password))
        {
            return LocalizationService.Instance["VpsEditor_ErrorPasswordRequired"];
        }

        return null;
    }
}
