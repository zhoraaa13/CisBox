using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CiscoConfigDeployer.ViewModels;

public partial class BatchProvisioningViewModel : ViewModelBase
{
    public ObservableCollection<BatchDeviceItem> Queue { get; } = [];

    [ObservableProperty]
    private string _batchStatusText = "Очікує імпорту CSV або додавання";

    [ObservableProperty]
    private int _completedCount = 0;

    [ObservableProperty]
    private int _totalCount = 0;

    public BatchProvisioningViewModel()
    {
        // Демонстраційний список пристроїв для швидкого тесту конвеєра
        Queue.Add(new BatchDeviceItem { Order = 1, Hostname = "Floor1-SW-01", ManagementIp = "192.168.10.11", SubnetMask = "255.255.255.0", DefaultGateway = "192.168.10.1", ManagementVlan = 10 });
        Queue.Add(new BatchDeviceItem { Order = 2, Hostname = "Floor1-SW-02", ManagementIp = "192.168.10.12", SubnetMask = "255.255.255.0", DefaultGateway = "192.168.10.1", ManagementVlan = 10 });
        Queue.Add(new BatchDeviceItem { Order = 3, Hostname = "Floor2-SW-01", ManagementIp = "192.168.10.21", SubnetMask = "255.255.255.0", DefaultGateway = "192.168.10.1", ManagementVlan = 10 });
        Queue.Add(new BatchDeviceItem { Order = 4, Hostname = "Floor2-SW-02", ManagementIp = "192.168.10.22", SubnetMask = "255.255.255.0", DefaultGateway = "192.168.10.1", ManagementVlan = 10 });
        TotalCount = Queue.Count;
    }

    [RelayCommand]
    public void LoadCsvContent(string csvText)
    {
        if (string.IsNullOrWhiteSpace(csvText)) return;

        Queue.Clear();
        var lines = csvText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        int order = 1;

        foreach (var line in lines)
        {
            var parts = line.Split([',', ';', '\t']);
            if (parts.Length >= 4)
            {
                int vlan = parts.Length >= 5 && int.TryParse(parts[4].Trim(), out int v) ? v : 10;
                Queue.Add(new BatchDeviceItem
                {
                    Order = order++,
                    Hostname = parts[0].Trim(),
                    ManagementIp = parts[1].Trim(),
                    SubnetMask = parts[2].Trim(),
                    DefaultGateway = parts[3].Trim(),
                    ManagementVlan = vlan
                });
            }
        }

        TotalCount = Queue.Count;
        CompletedCount = 0;
        BatchStatusText = $"Завантажено {TotalCount} пристроїв у чергу";
    }

    [RelayCommand]
    public void ClearQueue()
    {
        Queue.Clear();
        TotalCount = 0;
        CompletedCount = 0;
        BatchStatusText = "Черга порожня";
    }
}
