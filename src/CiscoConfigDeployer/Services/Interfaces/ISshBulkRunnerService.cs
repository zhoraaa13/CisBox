using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

public interface ISshBulkRunnerService
{
    Task<IReadOnlyList<BulkExecutionResult>> ExecuteCommandBulkAsync(
        IEnumerable<SshSessionItem> targets,
        string command,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
