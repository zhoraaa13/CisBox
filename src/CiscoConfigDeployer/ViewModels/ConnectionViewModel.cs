using System;
using System.Collections.ObjectModel;
using System.IO.Ports;
using System.Linq;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services;
using CiscoConfigDeployer.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CiscoConfigDeployer.ViewModels;

public partial class ConnectionViewModel : ViewModelBase
{
    private readonly ISerialConnectionService _serialService;
    private readonly ISshConnectionService _sshService;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSerialSelected))]
    [NotifyPropertyChangedFor(nameof(IsSshSelected))]
    [NotifyPropertyChangedFor(nameof(ActiveService))]
    private ConnectionType _selectedConnectionType = ConnectionType.Serial;

    public bool IsSerialSelected
    {
        get => SelectedConnectionType == ConnectionType.Serial;
        set
        {
            if (value) SelectedConnectionType = ConnectionType.Serial;
        }
    }

    public bool IsSshSelected
    {
        get => SelectedConnectionType == ConnectionType.Ssh;
        set
        {
            if (value) SelectedConnectionType = ConnectionType.Ssh;
        }
    }

    // --- Serial Settings ---
    public ObservableCollection<string> AvailablePorts { get; } = [];

    [ObservableProperty]
    private string? _selectedPort;

    public int[] BaudRates { get; } = [9600, 19200, 38400, 57600, 115200];

    [ObservableProperty]
    private int _selectedBaudRate = 9600;

    public int[] DataBitsOptions { get; } = [7, 8];

    [ObservableProperty]
    private int _selectedDataBits = 8;

    public Parity[] ParityOptions { get; } = [Parity.None, Parity.Even, Parity.Odd, Parity.Mark, Parity.Space];

    [ObservableProperty]
    private Parity _selectedParity = Parity.None;

    public StopBits[] StopBitsOptions { get; } = [StopBits.One, StopBits.Two, StopBits.OnePointFive];

    [ObservableProperty]
    private StopBits _selectedStopBits = StopBits.One;

    // --- SSH Settings ---
    [ObservableProperty]
    private string _sshHost = "192.168.1.1";

    [ObservableProperty]
    private int _sshPort = 22;

    [ObservableProperty]
    private string _sshUsername = "cisco";

    [ObservableProperty]
    private string _sshPassword = string.Empty;

    // --- Connection Status ---
    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private bool _isConnecting;

    [ObservableProperty]
    private string _statusText = "Відключено";

    [ObservableProperty]
    private string _statusColor = "#9CA3AF"; // Gray

    // --- Hardware Audit Info ---
    [ObservableProperty]
    private DeviceAuditInfo _auditInfo = new();

    [ObservableProperty]
    private bool _isAuditing;

    public string ConnectButtonText => IsConnected ? "🔌 Відключити від пристрою" : "⚡ Підключити до пристрою";
    public string ConnectButtonBackground => IsConnected ? "#DA3633" : "#238636";

    public IConnectionService ActiveService =>
        SelectedConnectionType == ConnectionType.Serial ? _serialService : _sshService;

    public ConnectionViewModel(ISerialConnectionService serialService, ISshConnectionService sshService)
    {
        _serialService = serialService;
        _sshService = sshService;

        _serialService.ConnectionStateChanged += OnServiceConnectionStateChanged;
        _sshService.ConnectionStateChanged += OnServiceConnectionStateChanged;

        RefreshPorts();
    }

    private void OnServiceConnectionStateChanged(object? sender, bool connected)
    {
        IsConnected = connected;
        OnPropertyChanged(nameof(ConnectButtonText));
        OnPropertyChanged(nameof(ConnectButtonBackground));

        if (connected)
        {
            StatusText = $"Підключено: {ActiveService.ConnectionDescription}";
            StatusColor = "#10B981"; // Emerald Green
        }
        else
        {
            StatusText = "Відключено";
            StatusColor = "#9CA3AF"; // Gray
            AuditInfo = new DeviceAuditInfo();
        }
    }

    [RelayCommand]
    public void RefreshPorts()
    {
        AvailablePorts.Clear();
        var ports = _serialService.GetAvailablePorts();
        foreach (var p in ports)
        {
            AvailablePorts.Add(p);
        }

        if (AvailablePorts.Count > 0)
        {
            if (SelectedPort == null || !AvailablePorts.Contains(SelectedPort))
            {
                SelectedPort = AvailablePorts[0];
            }
        }
    }

    [RelayCommand]
    public async Task AutoDetectBaudRateAsync()
    {
        if (IsConnecting) return;
        if (string.IsNullOrWhiteSpace(SelectedPort))
        {
            StatusText = "Оберіть порт для автовизначення";
            return;
        }

        IsConnecting = true;
        try
        {
            StatusText = "Сканування швидкості (9600-115200)...";
            int detected = await _serialService.AutoDetectBaudRateAsync(SelectedPort);
            SelectedBaudRate = detected;
            StatusText = $"Виявлено швидкість: {detected} bps!";
        }
        catch (Exception ex)
        {
            StatusText = $"Помилка сканування: {ex.Message}";
        }
        finally
        {
            IsConnecting = false;
        }
    }

    [RelayCommand]
    public async Task ToggleConnectionAsync()
    {
        if (IsConnecting) return;

        IsConnecting = true;
        try
        {
            if (IsConnected)
            {
                StatusText = "Відключення...";
                await ActiveService.DisconnectAsync();
                return;
            }

            StatusText = "Встановлення з'єднання...";
            StatusColor = "#F59E0B";

            if (SelectedConnectionType == ConnectionType.Serial)
            {
                if (string.IsNullOrWhiteSpace(SelectedPort))
                {
                    StatusText = "Помилка: не обрано COM/TTY порт";
                    StatusColor = "#EF4444";
                    return;
                }

                var config = new SerialPortConfig
                {
                    PortName = SelectedPort,
                    BaudRate = SelectedBaudRate,
                    DataBits = SelectedDataBits,
                    Parity = SelectedParity,
                    StopBits = SelectedStopBits
                };

                await _serialService.ConnectAsync(config);
            }
            else
            {
                var config = new SshConfig
                {
                    Host = SshHost,
                    Port = SshPort,
                    Username = SshUsername,
                    Password = SshPassword
                };

                await _sshService.ConnectAsync(config);
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Помилка: {ex.Message}";
            StatusColor = "#EF4444";
        }
        finally
        {
            IsConnecting = false;
        }
    }
}
