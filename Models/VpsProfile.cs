using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using EasySCP.Localization;

namespace EasySCP.Models;

public sealed partial class VpsProfile : ObservableObject
{
    [ObservableProperty]
    private string _id = Guid.NewGuid().ToString("N");

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _host = string.Empty;

    [ObservableProperty]
    private int _port = 22;

    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AuthLabel))]
    [NotifyPropertyChangedFor(nameof(IsSshKeyAuth))]
    [NotifyPropertyChangedFor(nameof(IsPasswordAuth))]
    private AuthMethodType _authMethod = AuthMethodType.SshKey;

    [ObservableProperty]
    private string? _password;

    [ObservableProperty]
    private string? _privateKeyPath;

    [ObservableProperty]
    private string? _keyPassphrase;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel))]
    [NotifyPropertyChangedFor(nameof(IsDisabled))]
    private bool _isEnabled = true;

    [JsonIgnore]
    public string AuthLabel => LocalizationService.Instance[
        AuthMethod == AuthMethodType.SshKey ? "VpsEditor_AuthSshKey" : "VpsEditor_AuthPassword"];

    [JsonIgnore]
    public bool IsSshKeyAuth => AuthMethod == AuthMethodType.SshKey;

    [JsonIgnore]
    public bool IsPasswordAuth => AuthMethod == AuthMethodType.Password;

    [JsonIgnore]
    public string StatusLabel => LocalizationService.Instance[
        IsEnabled ? "Status_Active" : "Status_Inactive"];

    [JsonIgnore]
    public bool IsDisabled => !IsEnabled;

    [JsonIgnore]
    public string Endpoint => string.IsNullOrWhiteSpace(Host) ? "-" : $"{Host}:{Port}";

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(AuthLabel));
        OnPropertyChanged(nameof(StatusLabel));
    }

    public VpsProfile Clone()
    {
        return new VpsProfile
        {
            Id = Id,
            Name = Name,
            Host = Host,
            Port = Port,
            Username = Username,
            AuthMethod = AuthMethod,
            Password = Password,
            PrivateKeyPath = PrivateKeyPath,
            KeyPassphrase = KeyPassphrase,
            IsEnabled = IsEnabled
        };
    }

    public void CopyFrom(VpsProfile other)
    {
        Name = other.Name;
        Host = other.Host;
        Port = other.Port;
        Username = other.Username;
        AuthMethod = other.AuthMethod;
        Password = other.Password;
        PrivateKeyPath = other.PrivateKeyPath;
        KeyPassphrase = other.KeyPassphrase;
        IsEnabled = other.IsEnabled;
    }
}
