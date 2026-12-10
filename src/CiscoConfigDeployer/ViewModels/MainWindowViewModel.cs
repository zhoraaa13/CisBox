using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services;
using CiscoConfigDeployer.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CiscoConfigDeployer.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly ICiscoConfigGenerator _configGenerator;
    private readonly ICiscoDeployerService _deployerService;
    private readonly ICiscoAuditService _auditService;
    private TaskCompletionSource<DeployResolution>? _errorResolutionTcs;

    public ConnectionViewModel ConnectionVm { get; }
    public ProvisioningViewModel ProvisioningVm { get; }
    public RouterProvisioningViewModel RouterVm { get; }
    public DhcpProvisioningViewModel DhcpVm { get; }
    public TftpServerViewModel TftpVm { get; }
    public BatchProvisioningViewModel BatchVm { get; }
    public TerminalViewModel TerminalVm { get; }
    public SshHubViewModel SshHubVm { get; }
    public NeighborsViewModel NeighborsVm { get; }

    [ObservableProperty]
    private string _previewConfigText = string.Empty;

    [ObservableProperty]
    private bool _isPreviewTabSelected;

    [ObservableProperty]
    private bool _isDeploying;

    [ObservableProperty]
    private double _deployPercentage;

    [ObservableProperty]
    private string _deployStatusText = "Готовий до роботи";

    // --- Діалог / Панель обробки помилок синтаксису ---
    [ObservableProperty]
    private bool _isErrorPanelVisible;

    [ObservableProperty]
    private string _currentErrorMarker = string.Empty;

    [ObservableProperty]
    private string _currentFailedCommand = string.Empty;

    [ObservableProperty]
    private string _currentDeviceResponse = string.Empty;

    // --- Масштабування інтерфейсу (UI Scaling & Zoom) ---
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UiScalePercentText))]
    private double _uiScale = 1.0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TerminalFontSizeText))]
    private double _terminalFontSize = 12.0;

    public string UiScalePercentText => $"{(int)Math.Round(UiScale * 100)}%";
    public string TerminalFontSizeText => $"{(int)TerminalFontSize} pt";

    [RelayCommand]
    public void ZoomIn()
    {
        UiScale = Math.Min(1.6, Math.Round(UiScale + 0.1, 2));
    }

    [RelayCommand]
    public void ZoomOut()
    {
        UiScale = Math.Max(0.75, Math.Round(UiScale - 0.1, 2));
    }

    [RelayCommand]
    public void ZoomReset()
    {
        UiScale = 1.0;
    }

    [RelayCommand]
    public void IncreaseFontSize()
    {
        TerminalFontSize = Math.Min(24, TerminalFontSize + 1);
    }

    [RelayCommand]
    public void DecreaseFontSize()
    {
        TerminalFontSize = Math.Max(9, TerminalFontSize - 1);
    }

    public Func<string, Task>? CopyToClipboardAction { get; set; }

    public MainWindowViewModel(
        ConnectionViewModel connectionVm,
        ProvisioningViewModel provisioningVm,
        RouterProvisioningViewModel routerVm,
        DhcpProvisioningViewModel dhcpVm,
        TftpServerViewModel tftpVm,
        BatchProvisioningViewModel batchVm,
        TerminalViewModel terminalVm,
        SshHubViewModel sshHubVm,
        NeighborsViewModel neighborsVm,
        ICiscoConfigGenerator configGenerator,
        ICiscoDeployerService deployerService,
        ICiscoAuditService auditService)
    {
        ConnectionVm = connectionVm;
        ProvisioningVm = provisioningVm;
        RouterVm = routerVm;
        DhcpVm = dhcpVm;
        TftpVm = tftpVm;
        BatchVm = batchVm;
        TerminalVm = terminalVm;
        SshHubVm = sshHubVm;
        NeighborsVm = neighborsVm;
        _configGenerator = configGenerator;
        _deployerService = deployerService;
        _auditService = auditService;

        TerminalVm.GetActiveConnection = () => ConnectionVm.ActiveService;
        NeighborsVm.GetActiveConnection = () => ConnectionVm.ActiveService;

        NeighborsVm.OnConnectSshRequested = ip =>
        {
            ConnectionVm.SelectedConnectionType = ConnectionType.Ssh;
            ConnectionVm.SshHost = ip;
            TerminalVm.AppendLine($"\n[NEIGHBORS] Виявлено сусіда з IP {ip}. Заповнено параметри підключення по SSH.");
        };

        SshHubVm.LogMessageAction = msg =>
        {
            TerminalVm.AppendLine(msg);
        };

        SshHubVm.RequestConnectSession = session =>
        {
            ConnectionVm.SelectedConnectionType = ConnectionType.Ssh;
            ConnectionVm.SshHost = session.Host;
            ConnectionVm.SshPort = session.Port;
            ConnectionVm.SshUsername = session.Username;
            ConnectionVm.SshPassword = session.Password;

            if (!string.IsNullOrEmpty(session.EnableSecret))
            {
                ProvisioningVm.Model.Security.EnableSecret = session.EnableSecret;
            }

            TerminalVm.AppendLine($"\n[SSH HUB] Швидке підключення до '{session.Name}' ({session.Host}:{session.Port})...");
            _ = ConnectionVm.ToggleConnectionAsync();
        };

        AttachDataStream(ConnectionVm.ActiveService);
        ConnectionVm.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(ConnectionVm.SelectedConnectionType))
            {
                AttachDataStream(ConnectionVm.ActiveService);
            }
            else if (e.PropertyName == nameof(ConnectionVm.IsConnected))
            {
                if (ConnectionVm.IsConnected)
                {
                    TerminalVm.AppendLine($"\n[ЗВ'ЯЗОК] Підключено: {ConnectionVm.ActiveService.ConnectionDescription}");
                }
                else
                {
                    TerminalVm.AppendLine("\n[ЗВ'ЯЗОК] Пристрій відключено.");
                }
            }
        };
    }

    private void AttachDataStream(IConnectionService service)
    {
        service.DataReceived -= OnDataReceived;
        service.DataReceived += OnDataReceived;
    }

    private void OnDataReceived(object? sender, string text)
    {
        TerminalVm.AppendText(text);
    }

    [RelayCommand]
    public async Task ExecuteQuickCommandAsync(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;

        var conn = ConnectionVm.ActiveService;
        if (!conn.IsConnected)
        {
            TerminalVm.AppendLine($"\n[Помилка] Пристрій не підключено. Неможливо виконати '{command}'");
            return;
        }

        try
        {
            TerminalVm.AppendLine($"\n[МАКРОС] >> {command}");
            await conn.SendLineAsync(command);
        }
        catch (Exception ex)
        {
            TerminalVm.AppendLine($"\n[Помилка виконання] {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task AuditDeviceAsync()
    {
        var conn = ConnectionVm.ActiveService;
        if (!conn.IsConnected)
        {
            TerminalVm.AppendLine("\n[Помилка] Для аудиту спочатку підключіться до пристрою.");
            return;
        }

        try
        {
            ConnectionVm.IsAuditing = true;
            TerminalVm.AppendLine("\n[АУДИТ] Старт інтелектуального сканування обладнання...");
            var enableSec = !string.IsNullOrWhiteSpace(ProvisioningVm.Model.Security.EnableSecret) 
                ? ProvisioningVm.Model.Security.EnableSecret 
                : ConnectionVm.SshPassword;

            var info = await _auditService.AuditDeviceAsync(conn, enableSec, msg => TerminalVm.AppendLine(msg));
            ConnectionVm.AuditInfo = info;
            ProvisioningVm.Model.TargetAuditInfo = info;

            TerminalVm.AppendLine($"\n[ПАСПОРТ ОБЛАДНАННЯ]");
            TerminalVm.AppendLine($"  Модель: {info.ModelName}");
            TerminalVm.AppendLine($"  Платформа: {info.PlatformSummary}");
            TerminalVm.AppendLine($"  Серійний №: {info.SerialNumber}");
            TerminalVm.AppendLine($"  Версія IOS: {info.IosVersion}");
            TerminalVm.AppendLine($"  Аптайм: {info.SystemUptime}");
            TerminalVm.AppendLine($"  Виявлено портів: {info.DetectedInterfaces.Count}");

            ProvisioningVm.AvailableInterfaces.Clear();
            RouterVm.AvailableInterfaces.Clear();
            foreach (var iface in info.DetectedInterfaces)
            {
                ProvisioningVm.AvailableInterfaces.Add(iface);
                RouterVm.AvailableInterfaces.Add(iface);
            }

            var physList = info.PhysicalInterfaces;
            if (physList.Count > 0)
            {
                var firstPhys = physList.First();
                // Для WAN: якщо аудит виявив активний інтерфейс з IP/DHCP (наприклад, GE4, підключений до аплінка),
                // використовуємо його. Інакше якщо портів >= 2, беремо виділений WAN порт (наприклад, GE4/GE5 на C921 або GE0/0/1 на ISR4000).
                var wanPort = !string.IsNullOrEmpty(info.DetectedWanInterface) && physList.Contains(info.DetectedWanInterface)
                    ? info.DetectedWanInterface
                    : (physList.Count >= 2 ? physList.Last() : firstPhys);

                ProvisioningVm.Model.Wan.InterfaceName = wanPort;
                ProvisioningVm.Model.Nat.OutsideInterface = wanPort;

                if (string.IsNullOrWhiteSpace(RouterVm.NewParentInterface) || RouterVm.NewParentInterface.Contains("0/0/0") || !physList.Contains(RouterVm.NewParentInterface))
                    RouterVm.NewParentInterface = firstPhys;

                if (string.IsNullOrWhiteSpace(ProvisioningVm.NewInterfaceName) || !physList.Contains(ProvisioningVm.NewInterfaceName))
                    ProvisioningVm.NewInterfaceName = firstPhys;

                foreach (var sub in ProvisioningVm.Model.SubInterfaces)
                {
                    if (sub.ParentInterface.Contains("0/0/0") || !physList.Contains(sub.ParentInterface))
                        sub.ParentInterface = firstPhys;
                }
            }

            if (info.IsRouter)
            {
                ProvisioningVm.SelectedRoleIndex = 1;
                TerminalVm.AppendLine("  -> [АВТО-ПРОФІЛЬ] Виявлено маршрутизатор Cisco ISR. Робочий режим перемкнуто на 'Маршрутизатор L3'.");
            }
            else if (info.IsMultilayerSwitch)
            {
                ProvisioningVm.SelectedRoleIndex = 0;
                TerminalVm.AppendLine("  -> [АВТО-ПРОФІЛЬ] Виявлено Multilayer L3 комутатор. Увімкнено 'ip routing' та адаптацію trunk-портів.");
            }
            else if (info.IsPureL2Switch)
            {
                ProvisioningVm.SelectedRoleIndex = 0;
                TerminalVm.AppendLine("  -> [АВТО-ПРОФІЛЬ] Виявлено чистий L2 комутатор. Заблоковано некоректні L3 команди.");
            }
            else
            {
                TerminalVm.AppendLine("  -> [ПРОФІЛЬ] Модель не має жорстких обмежень платформової детекції. Поточний режим збережено.");
            }

            if (!string.IsNullOrWhiteSpace(PreviewConfigText))
            {
                PreviewConfigText = _configGenerator.GenerateConfiguration(ProvisioningVm.Model);
                TerminalVm.AppendLine("  -> [СИНТЕЗ] Попередній перегляд конфігурації адаптовано під залізо.");
            }
        }
        catch (Exception ex)
        {
            TerminalVm.AppendLine($"\n[Помилка аудиту] {ex.Message}");
        }
        finally
        {
            ConnectionVm.IsAuditing = false;
        }
    }

    [RelayCommand]
    public async Task BackupRunningConfigAsync()
    {
        var conn = ConnectionVm.ActiveService;
        if (!conn.IsConnected)
        {
            TerminalVm.AppendLine("\n[Помилка] Пристрій не підключено. Неможливо зняти бекап.");
            return;
        }

        try
        {
            TerminalVm.AppendLine("\n[БЕКАП] Зчитування повної поточної конфігурації (show running-config)...");
            await conn.SendLineAsync("terminal length 0");
            await Task.Delay(200);

            var backupDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini", "antigravity", "scratch", "backups");

            if (!Directory.Exists(backupDir))
                Directory.CreateDirectory(backupDir);

            var host = string.IsNullOrWhiteSpace(ProvisioningVm.Model.Security.Hostname) ? "Device" : ProvisioningVm.Model.Security.Hostname;
            var fileName = $"{host}_{DateTime.Now:yyyyMMdd_HHmmss}.cfg";
            var filePath = Path.Combine(backupDir, fileName);

            var buffer = new StringBuilder();
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnCaptureData(object? sender, string text)
            {
                buffer.Append(text);
                var cur = buffer.ToString();
                if ((cur.Contains("end\r") || cur.Contains("end\n") || PromptPatterns.HasPrompt(cur)) &&
                    (cur.Contains("Current configuration") || cur.Contains("version ")))
                {
                    if (PromptPatterns.HasPrompt(cur))
                    {
                        tcs.TrySetResult(true);
                    }
                }
            }

            conn.DataReceived += OnCaptureData;
            try
            {
                await conn.SendLineAsync("show running-config");

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                using (cts.Token.Register(() => tcs.TrySetCanceled()))
                {
                    try { await tcs.Task; } catch { }
                }
            }
            finally
            {
                conn.DataReceived -= OnCaptureData;
            }

            var rawOutput = buffer.ToString();
            var cleanText = string.IsNullOrWhiteSpace(rawOutput)
                ? "! Помилка: пристрій повернув порожній вивід або не відповів на show running-config"
                : rawOutput.Trim();

            await File.WriteAllTextAsync(filePath, cleanText);

            var fileInfo = new FileInfo(filePath);
            TerminalVm.AppendLine($"\n[БЕКАП УСПІХ] Конфігурацію успішно збережено на диск!\n📁 Файл: {filePath}\n📊 Розмір: {fileInfo.Length} байт");
        }
        catch (Exception ex)
        {
            TerminalVm.AppendLine($"\n[Помилка бекапу] {ex.Message}");
        }
    }

    [RelayCommand]
    public void GenerateConfig()
    {
        PreviewConfigText = _configGenerator.GenerateConfiguration(ProvisioningVm.Model);
        TerminalVm.AppendLine("\n[СИСТЕМА] Конфігурацію успішно згенеровано! Перегляньте вкладку 'Попередній перегляд'.");
        IsPreviewTabSelected = true;
    }

    [RelayCommand]
    public async Task CopyConfigAsync()
    {
        if (string.IsNullOrWhiteSpace(PreviewConfigText))
        {
            GenerateConfig();
        }

        if (CopyToClipboardAction != null)
        {
            await CopyToClipboardAction(PreviewConfigText);
            TerminalVm.AppendLine("[СИСТЕМА] Конфігурацію скопійовано в буфер обміну.");
        }
    }

    [RelayCommand]
    public void ClearPreviewConfig()
    {
        PreviewConfigText = string.Empty;
        TerminalVm.AppendLine("\n[СИСТЕМА] Поле прев'ю очищено. Ви можете ввести або вставити сюди власний готовий конфіг для заливки.");
    }

    [RelayCommand]
    public async Task DeployConfigAsync()
    {
        if (!ConnectionVm.IsConnected)
        {
            TerminalVm.AppendLine("\n[ПОМИЛКА] Пристрій не підключено! Оберіть COM/TTY або SSH та натисніть 'Підключити'.");
            return;
        }

        // Якщо поле прев'ю порожнє, генеруємо конфігурацію з форми майстра
        if (string.IsNullOrWhiteSpace(PreviewConfigText))
        {
            PreviewConfigText = _configGenerator.GenerateConfiguration(ProvisioningVm.Model);
        }

        // Парсимо саме PreviewConfigText — це гарантує, що всі ручні правки, коментарі,
        // додаткові або вставлені користувачем команди підуть на заливку
        var commands = CiscoConfigGenerator.ParseCommandLines(PreviewConfigText);
        if (commands.Count == 0)
        {
            TerminalVm.AppendLine("\n[ПОМИЛКА] Список команд для заливки порожній. Введіть або згенеруйте конфігурацію у вкладці 'Прев'ю'.");
            return;
        }

        IsDeploying = true;
        DeployPercentage = 0;
        DeployStatusText = "Ініціалізація заливки...";
        IsErrorPanelVisible = false;

        TerminalVm.AppendLine($"\n=== ЗАПУСК АВТОМАТИЗОВАНОЇ ЗАЛИВКИ ({commands.Count} команд) ===");

        var progress = new Progress<DeployProgress>(p =>
        {
            DeployPercentage = p.Percentage;
            DeployStatusText = p.StatusMessage;

            if (p.State == DeployState.Success)
            {
                TerminalVm.AppendLine($"\n[УСПІХ] {p.StatusMessage}");
            }
            else if (p.State == DeployState.Aborted || p.State == DeployState.Failed)
            {
                TerminalVm.AppendLine($"\n[ЗУПИНКА] {p.StatusMessage}");
            }
        });

        try
        {
            bool success = await _deployerService.DeployConfigurationAsync(
                ConnectionVm.ActiveService,
                commands,
                ProvisioningVm.Model.Security.EnableSecret,
                progress,
                HandleDeployErrorAsync,
                CancellationToken.None);

            if (success)
            {
                DeployStatusText = "Заливку успішно завершено!";
            }
        }
        catch (Exception ex)
        {
            DeployStatusText = $"Помилка: {ex.Message}";
            TerminalVm.AppendLine($"\n[КРИТИЧНА ПОМИЛКА ДЕПЛОЮ] {ex.Message}");
        }
        finally
        {
            IsDeploying = false;
            IsErrorPanelVisible = false;
        }
    }

    private Task<DeployResolution> HandleDeployErrorAsync(DeployErrorContext errorContext)
    {
        var tcs = new TaskCompletionSource<DeployResolution>();
        _errorResolutionTcs = tcs;

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            CurrentErrorMarker = errorContext.ErrorMessage;
            CurrentFailedCommand = errorContext.FailedCommand;
            CurrentDeviceResponse = errorContext.DeviceResponseBuffer;
            IsErrorPanelVisible = true;
        });

        return tcs.Task;
    }

    [RelayCommand]
    public void ResolveErrorSkip()
    {
        IsErrorPanelVisible = false;
        _errorResolutionTcs?.TrySetResult(DeployResolution.Skip);
    }

    [RelayCommand]
    public void ResolveErrorRetry()
    {
        IsErrorPanelVisible = false;
        _errorResolutionTcs?.TrySetResult(DeployResolution.Retry);
    }

    [RelayCommand]
    public void ResolveErrorAbort()
    {
        IsErrorPanelVisible = false;
        _errorResolutionTcs?.TrySetResult(DeployResolution.Abort);
    }

    [RelayCommand]
    public void CancelDeploy()
    {
        _deployerService.AbortDeployment();
        ResolveErrorAbort();
    }
}
