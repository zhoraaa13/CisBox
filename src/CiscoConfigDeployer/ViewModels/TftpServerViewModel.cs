using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using CiscoConfigDeployer.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CiscoConfigDeployer.ViewModels;

public partial class TftpServerViewModel : ViewModelBase
{
    private readonly ITftpServerService _tftpService;
    private readonly StringBuilder _logBuffer = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ServerButtonText))]
    [NotifyPropertyChangedFor(nameof(ServerButtonBackground))]
    private bool _isRunning;

    public string ServerButtonText => IsRunning ? "Зупинити сервер TFTP" : "Запустити сервер TFTP";
    public string ServerButtonBackground => IsRunning ? "#DA3633" : "#238636";

    [ObservableProperty]
    private int _port = 69;

    [ObservableProperty]
    private string _rootDirectory;

    [ObservableProperty]
    private string _statusBadge = "Зупинено";

    [ObservableProperty]
    private string _statusColor = "#9CA3AF";

    [ObservableProperty]
    private string _tftpLogs = "TFTP сервер готовий до запуску.\n";

    public TftpServerViewModel(ITftpServerService tftpService)
    {
        _tftpService = tftpService;
        _rootDirectory = _tftpService.RootDirectory;
        _tftpService.LogMessageReceived += OnTftpLogReceived;
    }

    private void OnTftpLogReceived(object? sender, string message)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _logBuffer.AppendLine($"[{DateTime.Now:HH:mm:ss}] {message}");
            TftpLogs = _logBuffer.ToString();
        });
    }

    [RelayCommand]
    public async Task ToggleServerAsync()
    {
        if (IsRunning)
        {
            await _tftpService.StopAsync();
            IsRunning = false;
            StatusBadge = "Зупинено";
            StatusColor = "#9CA3AF";
        }
        else
        {
            _tftpService.RootDirectory = RootDirectory;
            await _tftpService.StartAsync(Port);
            IsRunning = _tftpService.IsRunning;
            Port = _tftpService.Port;
            StatusBadge = $"Працює на порті {Port}";
            StatusColor = "#10B981";
        }
    }

    [RelayCommand]
    public void ClearLogs()
    {
        _logBuffer.Clear();
        TftpLogs = string.Empty;
    }
}
