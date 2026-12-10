using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CiscoConfigDeployer.ViewModels;

public partial class SshHubViewModel : ViewModelBase
{
    private readonly ISshSessionManager _sessionManager;
    private readonly ISshBulkRunnerService _bulkRunnerService;
    private readonly ISshSubnetScannerService _subnetScannerService;
    private readonly IScpFileManagerService _scpFileManagerService;

    public Action<SshSessionItem>? RequestConnectSession { get; set; }
    public Action<string>? LogMessageAction { get; set; }

    // --- Закладки та сесії ---
    public ObservableCollection<SshSessionItem> Sessions { get; } = [];
    public ObservableCollection<SshSessionItem> FilteredSessions { get; } = [];
    public ObservableCollection<string> Groups { get; } = [];

    [ObservableProperty]
    private string _selectedGroup = "Всі";

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private SshSessionItem? _selectedSession;

    // --- Масовий запуск команд (Bulk Runner) ---
    [ObservableProperty]
    private string _bulkCommandText = "show version";

    [ObservableProperty]
    private bool _isBulkRunning;

    [ObservableProperty]
    private double _bulkProgress;

    [ObservableProperty]
    private string _bulkStatusText = "Очікування запуску";

    public ObservableCollection<BulkExecutionResult> BulkResults { get; } = [];

    // --- Сканер підмереж (Subnet Discovery) ---
    [ObservableProperty]
    private string _subnetInput = "192.168.1.0/24";

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private double _scanProgress;

    [ObservableProperty]
    private string _scanStatusText = "Готовий до сканування";

    public ObservableCollection<SubnetScanResult> DiscoveredHosts { get; } = [];

    // --- Cisco Flash Explorer (SCP / SFTP) ---
    [ObservableProperty]
    private SshSessionItem? _selectedFlashSession;

    [ObservableProperty]
    private RemoteFileInfo? _selectedFlashFile;

    [ObservableProperty]
    private bool _isFlashLoading;

    [ObservableProperty]
    private bool _isTransferring;

    [ObservableProperty]
    private double _transferProgress;

    [ObservableProperty]
    private string _transferStatusText = "Оберіть пристрій для перегляду flash:";

    public ObservableCollection<RemoteFileInfo> FlashFiles { get; } = [];

    public SshHubViewModel(
        ISshSessionManager sessionManager,
        ISshBulkRunnerService bulkRunnerService,
        ISshSubnetScannerService subnetScannerService,
        IScpFileManagerService scpFileManagerService)
    {
        _sessionManager = sessionManager;
        _bulkRunnerService = bulkRunnerService;
        _subnetScannerService = subnetScannerService;
        _scpFileManagerService = scpFileManagerService;

        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        await LoadSessionsAsync();
    }

    private readonly SemaphoreSlim _loadLock = new(1, 1);

    // ==========================================
    // ЛОГІКА СЕСІЙ ТА ЗАКЛАДОК
    // ==========================================
    [RelayCommand]
    public async Task LoadSessionsAsync()
    {
        await _loadLock.WaitAsync();
        try
        {
            var loaded = await _sessionManager.LoadSessionsAsync();
            Sessions.Clear();
            foreach (var s in loaded)
            {
                Sessions.Add(s);
            }

            UpdateGroups();
            ApplyFilter();

            if (Sessions.Count > 0 && SelectedSession == null)
            {
                SelectedSession = Sessions[0];
                SelectedFlashSession = Sessions[0];
            }
        }
        finally
        {
            _loadLock.Release();
        }
    }

    private void UpdateGroups()
    {
        var current = SelectedGroup;
        Groups.Clear();
        Groups.Add("Всі");

        var distinctGroups = Sessions
            .Select(s => s.Group)
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Distinct()
            .OrderBy(g => g);

        foreach (var g in distinctGroups)
        {
            Groups.Add(g);
        }

        if (Groups.Contains(current))
            SelectedGroup = current;
        else
            SelectedGroup = "Всі";
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSelectedGroupChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        FilteredSessions.Clear();
        var query = SearchText?.Trim() ?? string.Empty;

        foreach (var s in Sessions)
        {
            bool matchesGroup = SelectedGroup == "Всі" || string.Equals(s.Group, SelectedGroup, StringComparison.OrdinalIgnoreCase);
            bool matchesSearch = string.IsNullOrEmpty(query) ||
                                 s.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                 s.Host.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                 s.Notes.Contains(query, StringComparison.OrdinalIgnoreCase);

            if (matchesGroup && matchesSearch)
            {
                FilteredSessions.Add(s);
            }
        }
    }

    [RelayCommand]
    public void AddNewSession()
    {
        var newSession = new SshSessionItem
        {
            Name = $"Пристрій-{Sessions.Count + 1}",
            Group = SelectedGroup == "Всі" ? "Загальні" : SelectedGroup,
            Host = "192.168.1.1",
            Port = 22,
            Username = "admin"
        };

        Sessions.Add(newSession);
        UpdateGroups();
        ApplyFilter();
        SelectedSession = newSession;
        _ = _sessionManager.AddOrUpdateSessionAsync(newSession);
        LogMessageAction?.Invoke($"[SSH Hub] Створено нову сесію '{newSession.Name}'");
    }

    [RelayCommand]
    public async Task SaveSessionAsync()
    {
        if (SelectedSession == null) return;
        await _sessionManager.AddOrUpdateSessionAsync(SelectedSession);
        UpdateGroups();
        ApplyFilter();
        LogMessageAction?.Invoke($"[SSH Hub] Збережено налаштування сесії '{SelectedSession.Name}'");
    }

    [RelayCommand]
    public async Task DeleteSessionAsync()
    {
        if (SelectedSession == null) return;
        var toDelete = SelectedSession;
        Sessions.Remove(toDelete);
        await _sessionManager.DeleteSessionAsync(toDelete.Id);
        UpdateGroups();
        ApplyFilter();
        SelectedSession = FilteredSessions.FirstOrDefault();
        LogMessageAction?.Invoke($"[SSH Hub] Видалено сесію '{toDelete.Name}'");
    }

    [RelayCommand]
    public void ConnectSession(SshSessionItem? session)
    {
        var target = session ?? SelectedSession;
        if (target == null) return;

        target.LastConnectedAt = DateTime.Now;
        _ = _sessionManager.AddOrUpdateSessionAsync(target);
        RequestConnectSession?.Invoke(target);
    }

    // ==========================================
    // ЛОГІКА БУЛК РАННЕРА (BULK COMMAND RUNNER)
    // ==========================================
    [RelayCommand]
    public void SelectAllSessions()
    {
        foreach (var s in Sessions) s.IsSelected = true;
    }

    [RelayCommand]
    public void DeselectAllSessions()
    {
        foreach (var s in Sessions) s.IsSelected = false;
    }

    [RelayCommand]
    public void SetPresetCommand(string cmd)
    {
        BulkCommandText = cmd;
    }

    [RelayCommand]
    public async Task RunBulkCommandAsync()
    {
        var targets = Sessions.Where(s => s.IsSelected).ToList();
        if (targets.Count == 0)
        {
            BulkStatusText = "Помилка: не обрано жодного пристрою зі списку!";
            return;
        }

        if (string.IsNullOrWhiteSpace(BulkCommandText))
        {
            BulkStatusText = "Помилка: введіть команду для виконання!";
            return;
        }

        IsBulkRunning = true;
        BulkProgress = 0;
        BulkStatusText = $"Паралельне виконання '{BulkCommandText}' на {targets.Count} пристроях...";
        BulkResults.Clear();

        var progress = new Progress<double>(p =>
        {
            BulkProgress = p;
        });

        try
        {
            var results = await _bulkRunnerService.ExecuteCommandBulkAsync(targets, BulkCommandText, progress);
            foreach (var r in results)
            {
                BulkResults.Add(r);
            }

            int successCount = results.Count(r => r.IsSuccess);
            BulkStatusText = $"Завершено: успішно {successCount} з {results.Count} пристроїв";
            LogMessageAction?.Invoke($"[SSH Bulk Runner] Виконано команду на {results.Count} пристроях ({successCount} успішно)");
        }
        catch (Exception ex)
        {
            BulkStatusText = $"Помилка виконання: {ex.Message}";
        }
        finally
        {
            IsBulkRunning = false;
        }
    }

    [RelayCommand]
    public async Task ExportBulkResultsAsync()
    {
        if (BulkResults.Count == 0) return;

        try
        {
            var reportsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini", "antigravity", "scratch", "reports");

            if (!Directory.Exists(reportsDir))
                Directory.CreateDirectory(reportsDir);

            var filePath = Path.Combine(reportsDir, $"BulkReport_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            using var sw = new StreamWriter(filePath);
            await sw.WriteLineAsync($"=== ЗВІТ МАСОВОГО ВИКОНАННЯ КОМАНД SSH ===");
            await sw.WriteLineAsync($"Дата: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            await sw.WriteLineAsync($"Команда: {BulkCommandText}");
            await sw.WriteLineAsync(new string('-', 60));

            foreach (var r in BulkResults)
            {
                await sw.WriteLineAsync($"Пристрій: {r.DeviceName} ({r.Host}) | Статус: {r.StatusBadge} ({r.DurationMs} мс)");
                if (!string.IsNullOrEmpty(r.ErrorMessage))
                    await sw.WriteLineAsync($"Помилка: {r.ErrorMessage}");
                if (!string.IsNullOrEmpty(r.OutputSummary))
                {
                    await sw.WriteLineAsync("Вивід:");
                    await sw.WriteLineAsync(r.OutputSummary);
                }
                await sw.WriteLineAsync(new string('-', 60));
            }

            BulkStatusText = $"Звіт успішно експортовано у {filePath}";
            LogMessageAction?.Invoke($"[SSH Bulk Runner] Звіт збережено: {filePath}");
        }
        catch (Exception ex)
        {
            BulkStatusText = $"Помилка збереження звіту: {ex.Message}";
        }
    }

    // ==========================================
    // ЛОГІКА СУБНЕТ СКАНЕРА (SUBNET SCANNER)
    // ==========================================
    [RelayCommand]
    public async Task StartSubnetScanAsync()
    {
        if (string.IsNullOrWhiteSpace(SubnetInput))
        {
            ScanStatusText = "Вкажіть підмережу (наприклад 192.168.1.0/24)";
            return;
        }

        IsScanning = true;
        ScanProgress = 0;
        ScanStatusText = $"Сканування порту 22 у {SubnetInput}...";
        DiscoveredHosts.Clear();

        var progress = new Progress<double>(p =>
        {
            ScanProgress = p;
        });

        try
        {
            var results = await _subnetScannerService.ScanSubnetAsync(SubnetInput, progress);
            foreach (var r in results)
            {
                DiscoveredHosts.Add(r);
            }

            ScanStatusText = $"Сканування завершено! Виявлено {results.Count} активних SSH пристроїв.";
            LogMessageAction?.Invoke($"[SSH Scanner] Виявлено {results.Count} хостів з відкритим SSH у {SubnetInput}");
        }
        catch (Exception ex)
        {
            ScanStatusText = $"Помилка сканування: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand]
    public async Task AddDiscoveredToSessionsAsync()
    {
        int added = 0;
        foreach (var host in DiscoveredHosts)
        {
            if (host.IsAddedToSessions) continue;

            if (!Sessions.Any(s => s.Host == host.IpAddress))
            {
                var newSession = new SshSessionItem
                {
                    Name = $"Discovered-{host.IpAddress.Split('.').Last()}",
                    Group = "Виявлені сканером",
                    Host = host.IpAddress,
                    Port = 22,
                    Username = "admin",
                    Notes = $"Виявлено сканером ({host.LatencyMs} мс)"
                };

                Sessions.Add(newSession);
                await _sessionManager.AddOrUpdateSessionAsync(newSession);
                added++;
            }
            host.IsAddedToSessions = true;
        }

        UpdateGroups();
        ApplyFilter();
        ScanStatusText = $"Додано {added} нових пристроїв у закладки сесій!";
        LogMessageAction?.Invoke($"[SSH Scanner] Додано {added} хостів у закладки сесій");
    }

    // ==========================================
    // ЛОГІКА CISCO FLASH EXPLORER (SCP / SFTP)
    // ==========================================
    partial void OnSelectedFlashSessionChanged(SshSessionItem? value)
    {
        FlashFiles.Clear();
        TransferStatusText = value != null 
            ? $"Натисніть '🔄 Оновити' для зчитування flash: на {value.Host}" 
            : "Оберіть пристрій для перегляду flash:";
    }

    [RelayCommand]
    public async Task RefreshFlashFilesAsync()
    {
        if (SelectedFlashSession == null)
        {
            TransferStatusText = "Оберіть сесію для підключення до flash:";
            return;
        }

        IsFlashLoading = true;
        TransferStatusText = $"Зчитування вмісту flash: на {SelectedFlashSession.Host}...";
        FlashFiles.Clear();

        try
        {
            var files = await _scpFileManagerService.ListFlashFilesAsync(SelectedFlashSession);
            foreach (var f in files)
            {
                FlashFiles.Add(f);
            }

            TransferStatusText = $"Зчитано {files.Count} об'єктів з flash:/.";
            LogMessageAction?.Invoke($"[SCP Explorer] Оновлено список flash: для {SelectedFlashSession.Name} ({files.Count} файлів)");
        }
        catch (Exception ex)
        {
            TransferStatusText = $"Помилка зчитування flash: {ex.Message}";
        }
        finally
        {
            IsFlashLoading = false;
        }
    }

    [RelayCommand]
    public async Task UploadFileAsync(string? localFilePath)
    {
        if (SelectedFlashSession == null)
        {
            TransferStatusText = "Помилка: не обрано пристрій!";
            return;
        }

        if (string.IsNullOrWhiteSpace(localFilePath) || !File.Exists(localFilePath))
        {
            TransferStatusText = "Помилка: вкажіть існуючий локальний файл!";
            return;
        }

        var fileName = Path.GetFileName(localFilePath);
        IsTransferring = true;
        TransferProgress = 0;
        TransferStatusText = $"Завантаження {fileName} на {SelectedFlashSession.Host}...";

        var progress = new Progress<double>(p =>
        {
            TransferProgress = p;
        });

        try
        {
            await _scpFileManagerService.UploadFileAsync(SelectedFlashSession, localFilePath, fileName, progress);
            TransferStatusText = $"Файл {fileName} успішно завантажено на flash:!";
            LogMessageAction?.Invoke($"[SCP Upload] {fileName} успішно передано на {SelectedFlashSession.Host}");
            await RefreshFlashFilesAsync();
        }
        catch (Exception ex)
        {
            TransferStatusText = $"Помилка завантаження: {ex.Message}";
        }
        finally
        {
            IsTransferring = false;
        }
    }

    [RelayCommand]
    public async Task DownloadFileAsync(string? destinationFolder)
    {
        if (SelectedFlashSession == null || SelectedFlashFile == null)
        {
            TransferStatusText = "Оберіть файл для завантаження зі списку!";
            return;
        }

        var targetDir = destinationFolder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini", "antigravity", "scratch", "downloads");

        if (!Directory.Exists(targetDir))
            Directory.CreateDirectory(targetDir);

        var localPath = Path.Combine(targetDir, SelectedFlashFile.FileName);
        IsTransferring = true;
        TransferProgress = 0;
        TransferStatusText = $"Завантаження {SelectedFlashFile.FileName} з пристрою...";

        var progress = new Progress<double>(p =>
        {
            TransferProgress = p;
        });

        try
        {
            await _scpFileManagerService.DownloadFileAsync(SelectedFlashSession, SelectedFlashFile.FileName, localPath, progress);
            TransferStatusText = $"Файл збережено: {localPath}";
            LogMessageAction?.Invoke($"[SCP Download] {SelectedFlashFile.FileName} успішно збережено в {localPath}");
        }
        catch (Exception ex)
        {
            TransferStatusText = $"Помилка завантаження: {ex.Message}";
        }
        finally
        {
            IsTransferring = false;
        }
    }
}
