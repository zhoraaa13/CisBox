using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;
using Renci.SshNet;

namespace CiscoConfigDeployer.Services;

public partial class ScpFileManagerService : IScpFileManagerService
{
    private static readonly Regex DirLineRegex = new(
        @"^\s*(?:\d+\s+)?([drwx-]+)\s+(\d+)\s+([A-Za-z]{3}\s+\d+\s+\d{4}\s+[\d:]+(?:\s+[+\-]\d{2}:\d{2})?|[A-Za-z]{3}\s+\d+\s+[\d:]+)\s+(\S+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public async Task<IReadOnlyList<RemoteFileInfo>> ListFlashFilesAsync(
        SshSessionItem session,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            var connInfo = SshBulkRunnerService.CreateConnectionInfo(session);
            using var client = new SshClient(connInfo);
            client.Connect();

            string output;
            try
            {
                using var shell = client.CreateShellStream("vt100", 120, 40, 800, 600, 4096);
                shell.WriteLine("terminal length 0");
                Thread.Sleep(200);
                _ = shell.Read();

                shell.WriteLine("dir flash:");
                Thread.Sleep(800);
                output = shell.Read();

                // Якщо flash: не існує (наприклад IOS-XE роутери або нові світчі з bootflash:)
                if (output.Contains("% Error") || output.Contains("Device not found") || output.Contains("No such device"))
                {
                    shell.WriteLine("dir bootflash:");
                    Thread.Sleep(800);
                    var bootOutput = shell.Read();
                    if (!string.IsNullOrWhiteSpace(bootOutput)) output = bootOutput;
                }
            }
            catch
            {
                using var cmd = client.CreateCommand("dir flash:");
                output = cmd.Execute();
            }

            return ParseDirOutput(output);
        }, cancellationToken);
    }

    public async Task UploadFileAsync(
        SshSessionItem session,
        string localFilePath,
        string remoteFileName,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(localFilePath))
            throw new FileNotFoundException($"Локальний файл не знайдено: {localFilePath}", localFilePath);

        await Task.Run(() =>
        {
            var connInfo = SshBulkRunnerService.CreateConnectionInfo(session);
            using var scp = new ScpClient(connInfo);

            if (progress != null)
            {
                scp.Uploading += (sender, e) =>
                {
                    if (e.Size > 0)
                    {
                        var pct = Math.Round(((double)e.Uploaded / e.Size) * 100, 1);
                        progress.Report(pct);
                    }
                };
            }

            scp.Connect();
            using var fileStream = File.OpenRead(localFilePath);
            var cleanRemoteName = remoteFileName.TrimStart('/');
            scp.Upload(fileStream, cleanRemoteName);
        }, cancellationToken);
    }

    public async Task DownloadFileAsync(
        SshSessionItem session,
        string remoteFileName,
        string localDestinationPath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            var connInfo = SshBulkRunnerService.CreateConnectionInfo(session);
            using var scp = new ScpClient(connInfo);

            if (progress != null)
            {
                scp.Downloading += (sender, e) =>
                {
                    if (e.Size > 0)
                    {
                        var pct = Math.Round(((double)e.Downloaded / e.Size) * 100, 1);
                        progress.Report(pct);
                    }
                };
            }

            scp.Connect();
            using var fileStream = File.Create(localDestinationPath);
            var cleanRemoteName = remoteFileName.TrimStart('/');
            scp.Download(cleanRemoteName, fileStream);
        }, cancellationToken);
    }

    public static IReadOnlyList<RemoteFileInfo> ParseDirOutput(string output)
    {
        var list = new List<RemoteFileInfo>();
        if (string.IsNullOrWhiteSpace(output))
            return list;

        var lines = output.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            var match = DirLineRegex.Match(line);
            if (match.Success)
            {
                var flags = match.Groups[1].Value;
                var isDir = flags.StartsWith('d');
                long.TryParse(match.Groups[2].Value, out var size);
                var dateStr = match.Groups[3].Value;
                var fileName = match.Groups[4].Value.Trim();

                if (fileName == "." || fileName == "..")
                    continue;

                DateTime lastMod;
                if (!DateTime.TryParse(dateStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out lastMod))
                {
                    lastMod = DateTime.MinValue;
                }

                list.Add(new RemoteFileInfo
                {
                    FileName = fileName,
                    SizeBytes = size,
                    IsDirectory = isDir,
                    LastModified = lastMod
                });
            }
        }

        return list;
    }
}
