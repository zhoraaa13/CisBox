using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

/// <summary>
/// Інтерфейс для віддаленого термінального підключення по протоколу SSH v2.
/// </summary>
public interface ISshConnectionService : IConnectionService
{
    /// <summary>
    /// Встановлює захищене з'єднання SSH з пристроєм Cisco.
    /// </summary>
    Task ConnectAsync(SshConfig config, CancellationToken cancellationToken = default);
}
