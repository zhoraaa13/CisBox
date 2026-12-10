using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

/// <summary>
/// Сервіс виявлення сусідніх пристроїв у мережі за протоколами CDP та LLDP (WinBox-style Neighbors).
/// </summary>
public interface ICdpDiscoveryService
{
    /// <summary>
    /// Виконує сканування сусідів через активне підключення до пристрою (Serial або SSH).
    /// </summary>
    Task<List<CdpNeighborItem>> DiscoverNeighborsAsync(IConnectionService connection, CancellationToken ct = default);

    /// <summary>
    /// Парсить детальний вивід команди 'show cdp neighbors detail'.
    /// </summary>
    List<CdpNeighborItem> ParseCdpDetail(string rawOutput);

    /// <summary>
    /// Парсить стандартний табличний вивід команди 'show cdp neighbors'.
    /// </summary>
    List<CdpNeighborItem> ParseCdpStandard(string rawOutput);

    /// <summary>
    /// Парсить детальний вивід команди 'show lldp neighbors detail'.
    /// </summary>
    List<CdpNeighborItem> ParseLldpDetail(string rawOutput);
}
