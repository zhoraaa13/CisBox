using CommunityToolkit.Mvvm.ComponentModel;

namespace CiscoConfigDeployer.Models;

public partial class SubnetScanResult : ObservableObject
{
    public required string IpAddress { get; init; }
    public bool IsPort22Open { get; init; }
    public long LatencyMs { get; init; }
    public string Banner { get; init; } = "Cisco IOS SSH";

    [ObservableProperty]
    private bool _isAddedToSessions;

    public string StatusBadge => IsPort22Open ? "SSH Відкрито" : "Закрито";
    public string StatusColor => IsPort22Open ? "#10B981" : "#6B7280";
}
