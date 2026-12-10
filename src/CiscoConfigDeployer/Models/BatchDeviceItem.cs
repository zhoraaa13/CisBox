using CommunityToolkit.Mvvm.ComponentModel;

namespace CiscoConfigDeployer.Models;

public enum BatchItemStatus
{
    Queued,
    Deploying,
    Success,
    Failed,
    Skipped
}

/// <summary>
/// Елемент черги масового налаштування комутаторів/роутерів у режимі «Конвеєр» (Batch CSV).
/// </summary>
public partial class BatchDeviceItem : ObservableObject
{
    public int Order { get; set; } = 1;
    public string Hostname { get; set; } = "Switch-01";
    public string ManagementIp { get; set; } = "192.168.1.10";
    public string SubnetMask { get; set; } = "255.255.255.0";
    public string DefaultGateway { get; set; } = "192.168.1.1";
    public int ManagementVlan { get; set; } = 10;

    [ObservableProperty]
    private BatchItemStatus _status = BatchItemStatus.Queued;

    [ObservableProperty]
    private string _statusNote = "Очікує підключення";

    public string StatusBadgeColor => Status switch
    {
        BatchItemStatus.Queued => "#9CA3AF",      // Gray
        BatchItemStatus.Deploying => "#F59E0B",   // Amber
        BatchItemStatus.Success => "#10B981",     // Emerald
        BatchItemStatus.Failed => "#EF4444",      // Red
        BatchItemStatus.Skipped => "#6B7280",     // Dark Gray
        _ => "#9CA3AF"
    };
}
