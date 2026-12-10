using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

public interface ISerialConnectionService : IConnectionService
{
    IReadOnlyList<string> GetAvailablePorts();
    Task ConnectAsync(SerialPortConfig config, CancellationToken cancellationToken = default);
    Task<int> AutoDetectBaudRateAsync(string portName, CancellationToken cancellationToken = default);
    Task SendBreakAsync(int durationMs = 250);
}
