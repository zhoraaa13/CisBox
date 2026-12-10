using System;
using System.Collections.Generic;
using System.Linq;

namespace CiscoConfigDeployer.Services;

/// <summary>
/// Інтелектуальний рушій автодоповнення команд Cisco IOS для термінального рядка вводу.
/// Дозволяє натисканням Tab миттєво доповнювати команди (наприклад: sh -> show, conf t -> configure terminal).
/// </summary>
public static class CiscoTabCompleter
{
    private static readonly string[] CiscoKeywords =
    [
        "show",
        "show version",
        "show running-config",
        "show startup-config",
        "show ip interface brief",
        "show ip route",
        "show ip arp",
        "show interfaces",
        "show interfaces status",
        "show vlan brief",
        "show mac address-table",
        "show cdp neighbors detail",
        "show lldp neighbors detail",
        "show inventory",
        "show environment all",
        "show logging",
        "show etherchannel summary",
        "show spanning-tree summary",
        "show clock",
        "configure terminal",
        "interface",
        "interface GigabitEthernet",
        "interface FastEthernet",
        "interface TenGigabitEthernet",
        "interface Vlan",
        "interface range",
        "switchport mode access",
        "switchport mode trunk",
        "switchport access vlan",
        "switchport trunk allowed vlan",
        "switchport trunk native vlan",
        "switchport nonegotiate",
        "spanning-tree portfast",
        "spanning-tree bpduguard enable",
        "no shutdown",
        "shutdown",
        "ip address",
        "ip helper-address",
        "ip default-gateway",
        "ip route",
        "ip domain-name",
        "no ip domain-lookup",
        "router ospf",
        "network",
        "ip nat inside",
        "ip nat outside",
        "ip nat inside source list",
        "ip dhcp snooping",
        "ip dhcp snooping trust",
        "ip dhcp pool",
        "default-router",
        "dns-server",
        "hostname",
        "enable secret",
        "service password-encryption",
        "username",
        "privilege 15 secret",
        "line con 0",
        "line vty 0 15",
        "login local",
        "no login",
        "transport input ssh",
        "logging synchronous",
        "exec-timeout",
        "banner motd",
        "crypto key generate rsa modulus 2048",
        "write memory",
        "copy running-config startup-config",
        "reload",
        "ping",
        "traceroute",
        "terminal length 0",
        "description",
        "exit",
        "end"
    ];

    private static List<string> _currentMatches = [];
    private static int _matchIndex = -1;

    /// <summary>
    /// Автодоповнює поточний введений рядок команди при натисканні Tab.
    /// Якщо є кілька збігів, повторне натискання Tab циклічно перемикає варіанти.
    /// </summary>
    public static string Complete(string currentInput)
    {
        if (string.IsNullOrWhiteSpace(currentInput))
            return "show ";

        var trimmed = currentInput.TrimStart();

        // Якщо це повторне натискання Tab на тому самому префіксі - перемикаємо на наступний варіант
        if (_currentMatches.Count > 0 && _matchIndex >= 0 &&
            string.Equals(trimmed, _currentMatches[_matchIndex], StringComparison.OrdinalIgnoreCase))
        {
            _matchIndex = (_matchIndex + 1) % _currentMatches.Count;
            return _currentMatches[_matchIndex] + " ";
        }

        // Пошук збігів за префіксом
        _currentMatches = CiscoKeywords
            .Where(k => k.StartsWith(trimmed, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Якщо точного збігу за префіксом цілої фрази немає, шукаємо за останнім токеном
        if (_currentMatches.Count == 0)
        {
            var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 1)
            {
                var lastPart = parts.Last();
                var prefixWithoutLast = string.Join(" ", parts.Take(parts.Length - 1));

                var subMatches = CiscoKeywords
                    .Where(k => k.StartsWith(trimmed, StringComparison.OrdinalIgnoreCase) ||
                                (k.StartsWith(prefixWithoutLast, StringComparison.OrdinalIgnoreCase) && k.Contains(lastPart)))
                    .ToList();

                if (subMatches.Count > 0)
                {
                    _currentMatches = subMatches;
                }
            }
        }

        if (_currentMatches.Count > 0)
        {
            _matchIndex = 0;
            return _currentMatches[0] + " ";
        }

        return currentInput;
    }
}
