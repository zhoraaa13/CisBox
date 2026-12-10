using System;

namespace CiscoConfigDeployer.Models;

/// <summary>
/// Елемент сусіднього пристрою, виявлений за протоколами CDP (Cisco Discovery Protocol) або LLDP.
/// </summary>
public class CdpNeighborItem
{
    public string DeviceId { get; set; } = string.Empty;
    public string LocalInterface { get; set; } = string.Empty;
    public string RemoteInterface { get; set; } = string.Empty;
    public string ManagementIp { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public string Capabilities { get; set; } = string.Empty;
    public int Holdtime { get; set; } = 180;
    public string Protocol { get; set; } = "CDP"; // CDP або LLDP
    public DateTime DiscoveredAt { get; set; } = DateTime.Now;

    public bool HasIp => !string.IsNullOrWhiteSpace(ManagementIp);

    public string ShortPlatform
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Platform)) return "Невідомо";
            // Очищення типових префіксів "cisco ", "AIR-" тощо
            var clean = Platform.Trim();
            if (clean.StartsWith("cisco ", StringComparison.OrdinalIgnoreCase))
                clean = clean.Substring(6).Trim();
            return clean;
        }
    }

    public string DisplaySummary => $"{DeviceId} on {LocalInterface} -> {RemoteInterface} ({Platform})";
}
