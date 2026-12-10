using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CiscoConfigDeployer.ViewModels;

/// <summary>
/// ViewModel для вкладки виявлення сусідніх пристроїв за протоколами CDP / LLDP (WinBox-style).
/// </summary>
public partial class NeighborsViewModel : ViewModelBase
{
    private readonly ICdpDiscoveryService _cdpService;

    public Func<IConnectionService?>? GetActiveConnection { get; set; }
    public Action<string>? OnConnectSshRequested { get; set; }

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private string _statusMessage = "Підключіться до пристрою та натисніть «Сканувати сусідів»";

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    private string _lastScanTimeText = "Ще не сканувалось";

    public ObservableCollection<CdpNeighborItem> Neighbors { get; } = [];
    public ObservableCollection<CdpNeighborItem> FilteredNeighbors { get; } = [];

    public NeighborsViewModel(ICdpDiscoveryService cdpService)
    {
        _cdpService = cdpService;
    }

    partial void OnFilterTextChanged(string value)
    {
        ApplyFilter();
    }

    [RelayCommand]
    public async Task ScanNeighborsAsync()
    {
        var connection = GetActiveConnection?.Invoke();
        if (connection == null || !connection.IsConnected)
        {
            StatusMessage = "Помилка: немає активного підключення до Cisco (Serial або SSH)!";
            return;
        }

        IsScanning = true;
        StatusMessage = "Сканування сусідніх пристроїв (show cdp / lldp neighbors)...";

        try
        {
            var discovered = await _cdpService.DiscoverNeighborsAsync(connection);

            Neighbors.Clear();
            foreach (var item in discovered)
            {
                Neighbors.Add(item);
            }

            LastScanTimeText = DateTime.Now.ToString("HH:mm:ss");
            StatusMessage = Neighbors.Count > 0
                ? $"Знайдено сусідів: {Neighbors.Count} (останнє оновлення: {LastScanTimeText})"
                : "Сусідів не знайдено (перевірте, чи увімкнено 'cdp run' або 'lldp run' на пристрої).";

            ApplyFilter();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Помилка сканування: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand]
    public void ConnectSsh(CdpNeighborItem? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.ManagementIp))
            return;

        OnConnectSshRequested?.Invoke(item.ManagementIp);
    }

    [RelayCommand]
    public void ClearList()
    {
        Neighbors.Clear();
        FilteredNeighbors.Clear();
        StatusMessage = "Список сусідів очищено.";
    }

    private void ApplyFilter()
    {
        FilteredNeighbors.Clear();

        var query = FilterText?.Trim();
        var items = string.IsNullOrWhiteSpace(query)
            ? Neighbors
            : Neighbors.Where(n =>
                n.DeviceId.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.LocalInterface.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.RemoteInterface.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.ManagementIp.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.Platform.Contains(query, StringComparison.OrdinalIgnoreCase));

        foreach (var item in items)
        {
            FilteredNeighbors.Add(item);
        }
    }
}
