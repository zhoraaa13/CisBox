using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;

namespace CiscoConfigDeployer.Services;

public sealed class SshSubnetScannerService : ISshSubnetScannerService
{
    private const int MaxParallelScans = 25;

    public async Task<IReadOnlyList<SubnetScanResult>> ScanSubnetAsync(
        string subnetOrRange,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var ips = ParseIpRange(subnetOrRange);
        if (ips.Count == 0) return [];

        var results = new List<SubnetScanResult>();
        using var throttle = new SemaphoreSlim(MaxParallelScans, MaxParallelScans);
        int completed = 0;

        var tasks = ips.Select(async ip =>
        {
            await throttle.WaitAsync(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var scanRes = await CheckPort22Async(ip, cancellationToken);
                lock (results)
                {
                    if (scanRes.IsPort22Open)
                    {
                        results.Add(scanRes);
                    }
                    completed++;
                    progress?.Report(Math.Round(((double)completed / ips.Count) * 100, 1));
                }
            }
            finally
            {
                throttle.Release();
            }
        });

        await Task.WhenAll(tasks);
        return results.OrderBy(r => r.IpAddress).ToList();
    }

    private static async Task<SubnetScanResult> CheckPort22Async(string ip, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var tcpClient = new TcpClient();
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(750));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

            await tcpClient.ConnectAsync(IPAddress.Parse(ip), 22, linked.Token);
            sw.Stop();

            return new SubnetScanResult
            {
                IpAddress = ip,
                IsPort22Open = true,
                LatencyMs = sw.ElapsedMilliseconds,
                Banner = "Cisco IOS SSH (Port 22 Open)"
            };
        }
        catch
        {
            sw.Stop();
            return new SubnetScanResult
            {
                IpAddress = ip,
                IsPort22Open = false,
                LatencyMs = sw.ElapsedMilliseconds
            };
        }
    }

    public static List<string> ParseIpRange(string input)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(input)) return list;

        input = input.Trim();

        // 1. Формат CIDR: 192.168.1.0/24
        if (input.Contains('/'))
        {
            var parts = input.Split('/');
            if (IPAddress.TryParse(parts[0], out var baseIp) && int.TryParse(parts[1], out int maskBits))
            {
                if (maskBits >= 24 && maskBits <= 30)
                {
                    byte[] bytes = baseIp.GetAddressBytes();
                    int hostCount = 1 << (32 - maskBits);
                    int baseHost = bytes[3] & (~(hostCount - 1) & 0xFF);

                    for (int i = 1; i < hostCount - 1; i++) // без мережі та броадкасту
                    {
                        list.Add($"{bytes[0]}.{bytes[1]}.{bytes[2]}.{baseHost + i}");
                    }
                    return list;
                }
            }
        }

        // 2. Формат базового префіксу (наприклад: 192.168.1.)
        if (input.EndsWith('.'))
        {
            for (int i = 1; i <= 254; i++)
                list.Add($"{input}{i}");
            return list;
        }

        // 3. Формат однієї IP адреси
        if (IPAddress.TryParse(input, out _))
        {
            list.Add(input);
            return list;
        }

        // Fallback: якщо введено без останньої цифри 192.168.1
        var segments = input.Split('.');
        if (segments.Length == 3)
        {
            for (int i = 1; i <= 254; i++)
                list.Add($"{input}.{i}");
        }

        return list;
    }
}
