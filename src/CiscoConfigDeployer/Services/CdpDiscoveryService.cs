using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;

namespace CiscoConfigDeployer.Services;

/// <summary>
/// Реалізація сервісу виявлення сусідніх пристроїв за протоколами Cisco CDP та LLDP (WinBox-style).
/// </summary>
public class CdpDiscoveryService : ICdpDiscoveryService
{
    private static readonly Regex CdpDetailSplitRegex = new(
        @"-{5,}|(?=Device ID:)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex DeviceIdRegex = new(
        @"Device ID:\s*([^\r\n]+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex IpAddressRegex = new(
        @"(?:IP\s*address|IPv4\s*Address|Management\s*Address|IP):\s*([0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex PlatformCapRegex = new(
        @"Platform:\s*([^,\r\n]+)(?:,\s*Capabilities:\s*([^\r\n]+))?",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex InterfacePortRegex = new(
        @"Interface:\s*([^,\r\n]+)(?:,\s*Port ID\s*(?:\(outgoing port\))?:\s*([^\r\n]+))?",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex HoldtimeRegex = new(
        @"Holdtime\s*:\s*(\d+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex LldpDetailSplitRegex = new(
        @"-{5,}|(?=Chassis id:)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public async Task<List<CdpNeighborItem>> DiscoverNeighborsAsync(IConnectionService connection, CancellationToken ct = default)
    {
        if (connection == null || !connection.IsConnected)
            return [];

        // 1. Вимикаємо розбиття сторінок
        await connection.SendLineAsync("terminal length 0");
        await Task.Delay(150, ct);

        // 2. Спроба детального CDP
        var responseBuffer = await SendAndCaptureAsync(connection, "show cdp neighbors detail", TimeSpan.FromSeconds(5), ct);

        var neighbors = ParseCdpDetail(responseBuffer);
        if (neighbors.Count > 0)
            return neighbors;

        // 3. Fallback: якщо detail не спрацював або короткий вивід
        var standardBuffer = await SendAndCaptureAsync(connection, "show cdp neighbors", TimeSpan.FromSeconds(5), ct);
        neighbors = ParseCdpStandard(standardBuffer);
        if (neighbors.Count > 0)
            return neighbors;

        // 4. Fallback на LLDP (якщо CDP вимкнено або увімкнено мультивендорний LLDP)
        var lldpBuffer = await SendAndCaptureAsync(connection, "show lldp neighbors detail", TimeSpan.FromSeconds(5), ct);
        neighbors = ParseLldpDetail(lldpBuffer);

        return neighbors;
    }

    public List<CdpNeighborItem> ParseCdpDetail(string rawOutput)
    {
        var result = new List<CdpNeighborItem>();
        if (string.IsNullOrWhiteSpace(rawOutput))
            return result;

        var blocks = CdpDetailSplitRegex.Split(rawOutput);

        foreach (var block in blocks)
        {
            if (string.IsNullOrWhiteSpace(block))
                continue;

            var devMatch = DeviceIdRegex.Match(block);
            if (!devMatch.Success)
                continue;

            string devId = devMatch.Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(devId) || devId.Equals("Device ID:", StringComparison.OrdinalIgnoreCase))
                continue;

            var item = new CdpNeighborItem
            {
                DeviceId = devId,
                Protocol = "CDP"
            };

            var ipMatch = IpAddressRegex.Match(block);
            if (ipMatch.Success)
            {
                item.ManagementIp = ipMatch.Groups[1].Value.Trim();
            }

            var platMatch = PlatformCapRegex.Match(block);
            if (platMatch.Success)
            {
                item.Platform = platMatch.Groups[1].Value.Trim();
                if (platMatch.Groups.Count > 2 && !string.IsNullOrWhiteSpace(platMatch.Groups[2].Value))
                {
                    item.Capabilities = platMatch.Groups[2].Value.Trim();
                }
            }

            var ifMatch = InterfacePortRegex.Match(block);
            if (ifMatch.Success)
            {
                item.LocalInterface = ifMatch.Groups[1].Value.Trim();
                if (ifMatch.Groups.Count > 2 && !string.IsNullOrWhiteSpace(ifMatch.Groups[2].Value))
                {
                    item.RemoteInterface = ifMatch.Groups[2].Value.Trim();
                }
            }

            var holdMatch = HoldtimeRegex.Match(block);
            if (holdMatch.Success && int.TryParse(holdMatch.Groups[1].Value, out int hold))
            {
                item.Holdtime = hold;
            }

            result.Add(item);
        }

        return result;
    }

    public List<CdpNeighborItem> ParseCdpStandard(string rawOutput)
    {
        var result = new List<CdpNeighborItem>();
        if (string.IsNullOrWhiteSpace(rawOutput))
            return result;

        var lines = rawOutput.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        bool tableStarted = false;
        string pendingDeviceId = string.Empty;

        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd();

            // Пошук заголовка таблиці
            if (line.Contains("Device ID") && line.Contains("Local Intrfce"))
            {
                tableStarted = true;
                continue;
            }

            if (!tableStarted)
                continue;

            // Якщо рядок є завершенням або промптом (#, >)
            if (PromptPatterns.HasPrompt(line) || line.StartsWith("Total cdp entries", StringComparison.OrdinalIgnoreCase))
                break;

            if (string.IsNullOrWhiteSpace(line))
                continue;

            // Cisco CLI часто переносить рядок, якщо Device ID занадто довгий:
            // "SW-CORE-BUILDING-A.corp\n                 Gig 0/1         145        S I    WS-C3560  Gig 0/24"
            var tokens = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (tokens.Length == 1 && !line.StartsWith(" "))
            {
                // Довгий Device ID на окремому рядку
                pendingDeviceId = tokens[0];
                continue;
            }

            string deviceId;
            int offset = 0;

            if (!string.IsNullOrEmpty(pendingDeviceId))
            {
                deviceId = pendingDeviceId;
                pendingDeviceId = string.Empty;
            }
            else
            {
                deviceId = tokens[0];
                offset = 1;
            }

            // Очікуваний формат колонок після DeviceId:
            // Local Intrfce (1-2 токени, напр. "Gig 0/1" або "GigabitEthernet0/1")
            // Holdtme (число)
            // Capability (літери, напр. "S I" або "R S I")
            // Platform (напр. "WS-C2960-24TT-L" або "2901")
            // Port ID (1-2 токени, напр. "Gig 0/24")
            if (tokens.Length - offset >= 4)
            {
                // Шукаємо індекс Holdtime (перше число після імені або локального інтерфейсу)
                int holdIndex = -1;
                for (int i = offset + 1; i < tokens.Length; i++)
                {
                    if (int.TryParse(tokens[i], out _))
                    {
                        holdIndex = i;
                        break;
                    }
                }

                if (holdIndex > offset)
                {
                    string localIntf = string.Join(" ", tokens.Skip(offset).Take(holdIndex - offset));
                    int holdtime = int.Parse(tokens[holdIndex]);

                    // Все, що після Holdtime до кінця:
                    // Останні 1 або 2 токени — це Remote Port ID (напр. "Gig 0/1" або "Fa0/24")
                    // Перед ним — Platform
                    // Між Holdtime та Platform — Capabilities
                    var remaining = tokens.Skip(holdIndex + 1).ToArray();
                    if (remaining.Length >= 2)
                    {
                        string remotePort;
                        string platform;
                        string caps;

                        if (remaining.Length >= 3 && (remaining[^2].Equals("Gig", StringComparison.OrdinalIgnoreCase) ||
                                                      remaining[^2].Equals("Fas", StringComparison.OrdinalIgnoreCase) ||
                                                      remaining[^2].Equals("Ten", StringComparison.OrdinalIgnoreCase) ||
                                                      remaining[^2].Equals("Eth", StringComparison.OrdinalIgnoreCase) ||
                                                      remaining[^2].Equals("Port", StringComparison.OrdinalIgnoreCase)))
                        {
                            remotePort = $"{remaining[^2]} {remaining[^1]}";
                            platform = remaining[^3];
                            caps = string.Join(" ", remaining.Take(remaining.Length - 3));
                        }
                        else
                        {
                            remotePort = remaining[^1];
                            platform = remaining.Length >= 2 ? remaining[^2] : "Cisco";
                            caps = string.Join(" ", remaining.Take(Math.Max(0, remaining.Length - 2)));
                        }

                        result.Add(new CdpNeighborItem
                        {
                            DeviceId = deviceId,
                            LocalInterface = localIntf,
                            Holdtime = holdtime,
                            Capabilities = caps,
                            Platform = platform,
                            RemoteInterface = remotePort,
                            Protocol = "CDP"
                        });
                    }
                }
            }
        }

        return result;
    }

    public List<CdpNeighborItem> ParseLldpDetail(string rawOutput)
    {
        var result = new List<CdpNeighborItem>();
        if (string.IsNullOrWhiteSpace(rawOutput))
            return result;

        var blocks = LldpDetailSplitRegex.Split(rawOutput);

        foreach (var block in blocks)
        {
            if (string.IsNullOrWhiteSpace(block))
                continue;

            string devId = Regex.Match(block, @"System Name:\s*([^\r\n]+)", RegexOptions.IgnoreCase).Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(devId))
            {
                // Fallback на Chassis ID якщо System Name відсутній
                devId = Regex.Match(block, @"Chassis id:\s*([^\r\n]+)", RegexOptions.IgnoreCase).Groups[1].Value.Trim();
            }

            if (string.IsNullOrWhiteSpace(devId))
                continue;

            var item = new CdpNeighborItem
            {
                DeviceId = devId,
                Protocol = "LLDP"
            };

            var localIntfMatch = Regex.Match(block, @"Local Interface:\s*([^\r\n]+)", RegexOptions.IgnoreCase);
            if (localIntfMatch.Success) item.LocalInterface = localIntfMatch.Groups[1].Value.Trim();

            var remotePortMatch = Regex.Match(block, @"Port id:\s*([^\r\n]+)", RegexOptions.IgnoreCase);
            if (remotePortMatch.Success) item.RemoteInterface = remotePortMatch.Groups[1].Value.Trim();

            var ipMatch = IpAddressRegex.Match(block);
            if (ipMatch.Success) item.ManagementIp = ipMatch.Groups[1].Value.Trim();

            var sysDescMatch = Regex.Match(block, @"System Description:\s*([^\r\n]+)", RegexOptions.IgnoreCase);
            if (sysDescMatch.Success) item.Platform = sysDescMatch.Groups[1].Value.Trim();

            var capMatch = Regex.Match(block, @"Enabled Capabilities:\s*([^\r\n]+)", RegexOptions.IgnoreCase);
            if (capMatch.Success) item.Capabilities = capMatch.Groups[1].Value.Trim();

            var timeMatch = Regex.Match(block, @"Time remaining:\s*(\d+)", RegexOptions.IgnoreCase);
            if (timeMatch.Success && int.TryParse(timeMatch.Groups[1].Value, out int hold)) item.Holdtime = hold;

            result.Add(item);
        }

        return result;
    }

    private static async Task<string> SendAndCaptureAsync(IConnectionService connection, string command, TimeSpan timeout, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<string>();
        var buffer = new System.Text.StringBuilder();

        void OnData(object? sender, string text)
        {
            buffer.Append(text);
            string current = buffer.ToString();
            if (PromptPatterns.HasPrompt(current))
            {
                tcs.TrySetResult(current);
            }
        }

        connection.DataReceived += OnData;
        try
        {
            await connection.SendLineAsync(command);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);

            using (cts.Token.Register(() => tcs.TrySetResult(buffer.ToString())))
            {
                return await tcs.Task;
            }
        }
        finally
        {
            connection.DataReceived -= OnData;
        }
    }
}
