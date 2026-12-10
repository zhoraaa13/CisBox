using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;
using Renci.SshNet;

namespace CiscoConfigDeployer.Services;

public sealed class SshBulkRunnerService : ISshBulkRunnerService
{
    private const int MaxParallelConnections = 10;

    public async Task<IReadOnlyList<BulkExecutionResult>> ExecuteCommandBulkAsync(
        IEnumerable<SshSessionItem> targets,
        string command,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var targetList = targets.ToList();
        if (targetList.Count == 0 || string.IsNullOrWhiteSpace(command))
            return [];

        var results = new List<BulkExecutionResult>();
        using var throttle = new SemaphoreSlim(MaxParallelConnections, MaxParallelConnections);
        int completed = 0;

        var tasks = targetList.Select(async target =>
        {
            await throttle.WaitAsync(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var res = await ExecuteSingleTargetAsync(target, command, cancellationToken);
                lock (results)
                {
                    results.Add(res);
                    completed++;
                    progress?.Report(Math.Round(((double)completed / targetList.Count) * 100, 1));
                }
            }
            finally
            {
                throttle.Release();
            }
        });

        await Task.WhenAll(tasks);
        return results.OrderBy(r => r.DeviceName).ToList();
    }

    private static async Task<BulkExecutionResult> ExecuteSingleTargetAsync(
        SshSessionItem target,
        string command,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var connInfo = CreateConnectionInfo(target);
            using var client = new SshClient(connInfo);

            await Task.Run(() => client.Connect(), ct);

            string output;
            try
            {
                using var shell = client.CreateShellStream("vt100", 120, 40, 800, 600, 4096);
                await Task.Delay(300, ct);
                shell.WriteLine("terminal length 0");
                await Task.Delay(200, ct);
                _ = shell.Read(); // очищаємо луна-відповідь

                shell.WriteLine(command);
                await Task.Delay(800, ct);
                output = shell.Read();
            }
            catch
            {
                using var cmd = client.CreateCommand(command);
                output = await Task.Run(() => cmd.Execute(), ct);
            }

            sw.Stop();

            return new BulkExecutionResult
            {
                Host = target.Host,
                DeviceName = target.Name,
                IsSuccess = true,
                DurationMs = sw.ElapsedMilliseconds,
                OutputSummary = string.IsNullOrWhiteSpace(output) ? "(Команда виконана без виводу)" : output.Trim(),
                ErrorMessage = string.Empty
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new BulkExecutionResult
            {
                Host = target.Host,
                DeviceName = target.Name,
                IsSuccess = false,
                DurationMs = sw.ElapsedMilliseconds,
                OutputSummary = string.Empty,
                ErrorMessage = ex.Message
            };
        }
    }

    public static ConnectionInfo CreateConnectionInfo(SshSessionItem session)
    {
        if (session.AuthMethod == SshAuthMethod.PrivateKey && File.Exists(session.PrivateKeyPath))
        {
            var keyFile = string.IsNullOrEmpty(session.Passphrase)
                ? new PrivateKeyFile(session.PrivateKeyPath)
                : new PrivateKeyFile(session.PrivateKeyPath, session.Passphrase);

            return new PrivateKeyConnectionInfo(session.Host, session.Port, session.Username, keyFile)
            {
                Timeout = TimeSpan.FromSeconds(8)
            };
        }

        return new PasswordConnectionInfo(session.Host, session.Port, session.Username, session.Password)
        {
            Timeout = TimeSpan.FromSeconds(8)
        };
    }
}
