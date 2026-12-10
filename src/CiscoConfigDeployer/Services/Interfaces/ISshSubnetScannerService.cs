using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

public interface ISshSubnetScannerService
{
    Task<IReadOnlyList<SubnetScanResult>> ScanSubnetAsync(
        string subnetOrRange,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
