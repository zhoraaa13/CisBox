using System;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

public interface ICiscoAuditService
{
    Task<DeviceAuditInfo> AuditDeviceAsync(
        IConnectionService connection,
        string? enableSecret = null,
        Action<string>? progressLogger = null,
        CancellationToken cancellationToken = default);
}
