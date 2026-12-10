using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CiscoConfigDeployer.Models;

public enum SshAuthMethod
{
    Password,
    PrivateKey
}

/// <summary>
/// Збережена сесія пристрою Cisco для швидкого підключення та масового адміністрування.
/// </summary>
public partial class SshSessionItem : ObservableObject
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [ObservableProperty]
    private string _name = "Switch-01";

    [ObservableProperty]
    private string _group = "Головний офіс";

    [ObservableProperty]
    private string _host = "192.168.1.1";

    [ObservableProperty]
    private int _port = 22;

    [ObservableProperty]
    private string _username = "admin";

    [ObservableProperty]
    private SshAuthMethod _authMethod = SshAuthMethod.Password;

    [ObservableProperty]
    private bool _usePrivateKey;

    partial void OnUsePrivateKeyChanged(bool value)
    {
        var target = value ? SshAuthMethod.PrivateKey : SshAuthMethod.Password;
        if (AuthMethod != target)
            AuthMethod = target;
    }

    partial void OnAuthMethodChanged(SshAuthMethod value)
    {
        var target = value == SshAuthMethod.PrivateKey;
        if (UsePrivateKey != target)
            UsePrivateKey = target;
    }

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _privateKeyPath = string.Empty;

    [ObservableProperty]
    private string _passphrase = string.Empty;

    [ObservableProperty]
    private string? _enableSecret;

    [ObservableProperty]
    private bool _isSelected = true;

    [ObservableProperty]
    private DateTime? _lastConnectedAt;

    [ObservableProperty]
    private string _notes = string.Empty;

    public string DisplayTitle => $"{Name} ({Host})";
}
