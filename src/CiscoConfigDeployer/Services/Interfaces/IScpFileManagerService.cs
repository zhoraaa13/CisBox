using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

public interface IScpFileManagerService
{
    Task<IReadOnlyList<RemoteFileInfo>> ListFlashFilesAsync(SshSessionItem session, CancellationToken cancellationToken = default);
    Task UploadFileAsync(SshSessionItem session, string localFilePath, string remoteFileName, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
    Task DownloadFileAsync(SshSessionItem session, string remoteFileName, string localDestinationPath, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
}
