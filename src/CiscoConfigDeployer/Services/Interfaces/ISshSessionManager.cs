using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

public interface ISshSessionManager
{
    Task<IReadOnlyList<SshSessionItem>> LoadSessionsAsync();
    Task SaveSessionsAsync(IEnumerable<SshSessionItem> sessions);
    Task AddOrUpdateSessionAsync(SshSessionItem session);
    Task DeleteSessionAsync(Guid id);
}
