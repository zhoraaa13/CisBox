using System;
using System.Collections.Generic;

namespace CiscoConfigDeployer.Models;

public enum CiscoPlatformFamily
{
    Unknown,
    Catalyst2950_Legacy, // Старі комутатори L2 (2950, 2940, 3500XL) - IOS 12.1, 1024-bit RSA, чистий 802.1Q
    Catalyst2960,        // Масові L2 комутатори (2960, 2960-S, 2960-X, 2960-Plus, 2960-C, 2960-L) - IOS 12.2/15.x, чистий 802.1Q
    Catalyst3560_3750,   // Multilayer L3 комутатори (3550, 3560, 3750, 3560-X, 3750-X) - вимагають 'switchport trunk encapsulation dot1q', 'ip routing'
    CatalystIOSXE,       // Сучасні L2/L3 Enterprise комутатори (3650, 3850, 9200, 9300, 9500) - IOS-XE, рідний 802.1Q, SHA-256
    CiscoRouterISR       // Маршрутизатори (1800, 1900, 2800, 2900, 3800, 3900, 4300, 4400, C1100, C800) - L3 саб-інтерфейси, OSPF, NAT
}

/// <summary>
/// Результати автоматичного аудиту апаратного забезпечення пристрою (One-Click Hardware Discovery).
/// Зчитується через команди 'show version' та 'show ip interface brief'.
/// </summary>
public class DeviceAuditInfo
{
    public string ModelName { get; set; } = "Не визначено";
    public string SerialNumber { get; set; } = "Не визначено";
    public string IosVersion { get; set; } = "Не визначено";
    public string IosImageFile { get; set; } = "Не визначено";
    public string SystemUptime { get; set; } = "Не визначено";
    public string ConfigRegister { get; set; } = "0x2102";
    public List<string> DetectedInterfaces { get; set; } = [];
    public string? DetectedWanInterface { get; set; }
    public DateTime ScannedAt { get; set; } = DateTime.Now;

    /// <summary>
    /// Перевіряє, чи є інтерфейс справжнім фізичним портом (Ethernet/Serial),
    /// відсікаючи віртуальні/логічні інтерфейси (Vlan, Tunnel, Loopback, Dialer, Port-channel, NVI, BVI тощо).
    /// </summary>
    public static bool IsPhysicalInterface(string ifaceName)
    {
        if (string.IsNullOrWhiteSpace(ifaceName)) return false;
        var name = ifaceName.Trim();

        if (name.Equals("Interface", StringComparison.OrdinalIgnoreCase))
            return false;

        // Віртуальні та логічні інтерфейси, які не можуть бути фізичними портами комутатора/маршрутизатора
        if (name.StartsWith("Vlan", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Tunnel", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Loopback", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Dialer", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Port-channel", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("BVI", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("NVI", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Virtual", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Null", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Async", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Group-Async", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Фізичні типи портів (GigabitEthernet, FastEthernet, TenGig, Eth, Serial тощо)
        return name.StartsWith("Gi", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("Fa", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("Eth", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("Te", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("TwoGig", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("FiveGig", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("TwentyFiveGig", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("FortyGig", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("HundredGig", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("Se", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Список виключно фізичних портів пристрою.
    /// </summary>
    public List<string> PhysicalInterfaces => DetectedInterfaces.FindAll(IsPhysicalInterface);

    public bool HasData => ModelName != "Не визначено";

    public CiscoPlatformFamily Family => DetectFamily();

    /// <summary>
    /// Обов'язковість команди 'switchport trunk encapsulation dot1q' перед 'switchport mode trunk'.
    /// Потрібна ТІЛЬКИ для Catalyst 3550/3560/3750. На 2960 та IOS-XE викликає помилку синтаксису!
    /// </summary>
    public bool RequiresTrunkEncapsulationDot1q => Family == CiscoPlatformFamily.Catalyst3560_3750;

    /// <summary>
    /// Чи є пристрій чистим L2 комутатором (не підтримує команду 'ip routing').
    /// </summary>
    public bool IsPureL2Switch => Family == CiscoPlatformFamily.Catalyst2960 || Family == CiscoPlatformFamily.Catalyst2950_Legacy;

    /// <summary>
    /// Чи є пристрій багаторівневим L3 комутатором (підтримує 'ip routing' та маршрутизацію між SVI).
    /// </summary>
    public bool IsMultilayerSwitch => Family == CiscoPlatformFamily.Catalyst3560_3750 || Family == CiscoPlatformFamily.CatalystIOSXE;

    /// <summary>
    /// Чи є пристрій класичним маршрутизатором (ISR architecture).
    /// </summary>
    public bool IsRouter => Family == CiscoPlatformFamily.CiscoRouterISR;

    /// <summary>
    /// Чи підтримує пристрій активацію IP-маршрутизації.
    /// </summary>
    public bool SupportsIpRouting => IsMultilayerSwitch || IsRouter;

    /// <summary>
    /// Рекомендована бітність RSA ключів (1024 для старих 2950, 2048 для сучасних).
    /// </summary>
    public int RecommendedRsaModulus => Family == CiscoPlatformFamily.Catalyst2950_Legacy ? 1024 : 2048;

    /// <summary>
    /// Чи підтримує пристрій сучасний тип хешування паролів SHA-256 (IOS >= 15.3 або IOS-XE).
    /// </summary>
    public bool SupportsSha256Secret => IsSha256Supported();

    public string PlatformSummary => Family switch
    {
        CiscoPlatformFamily.Catalyst2950_Legacy => "Catalyst Legacy L2 (IOS 12.1, 1024-bit RSA, Native 802.1Q)",
        CiscoPlatformFamily.Catalyst2960 => "Catalyst L2 Switch (IEEE 802.1Q Native, без ISL інкапсуляції)",
        CiscoPlatformFamily.Catalyst3560_3750 => "Catalyst L3 Multilayer Switch (Вимагає 'switchport trunk encapsulation dot1q' та 'ip routing')",
        CiscoPlatformFamily.CatalystIOSXE => "Cisco Enterprise IOS-XE Platform (L2/L3 Unified)",
        CiscoPlatformFamily.CiscoRouterISR => "Cisco Integrated Services Router (ISR L3 Architecture)",
        _ => "Універсальний профіль Cisco IOS"
    };

    private CiscoPlatformFamily DetectFamily()
    {
        var model = ModelName.ToUpperInvariant();
        var ver = IosVersion.ToUpperInvariant();

        if (model.Contains("3560") || model.Contains("3750") || model.Contains("3550"))
            return CiscoPlatformFamily.Catalyst3560_3750;

        if (model.Contains("2950") || model.Contains("2940") || model.Contains("3500XL") || model.Contains("2900XL"))
            return CiscoPlatformFamily.Catalyst2950_Legacy;

        if (model.Contains("2960") || model.Contains("C1000") || model.Contains("CATALYST 2960"))
            return CiscoPlatformFamily.Catalyst2960;

        if (model.Contains("9200") || model.Contains("9300") || model.Contains("9500") ||
            model.Contains("3650") || model.Contains("3850") || ver.Contains("IOS-XE") || ver.Contains("IOS XE"))
            return CiscoPlatformFamily.CatalystIOSXE;

        if (model.Contains("ISR") || model.Contains("1941") || model.Contains("2901") ||
            model.Contains("2911") || model.Contains("2921") || model.Contains("4331") ||
            model.Contains("4321") || model.Contains("4431") || model.Contains("4451") ||
            model.Contains("1841") || model.Contains("2801") || model.Contains("2811") ||
            model.Contains("C921") || model.Contains("C900") || model.Contains("C92") ||
            model.Contains("C93") || model.Contains("C89") || model.Contains("C88") ||
            model.Contains("C8") || model.Contains("C11") || ver.Contains("C900") ||
            ver.Contains("C800") || ver.Contains("ISR"))
            return CiscoPlatformFamily.CiscoRouterISR;

        return CiscoPlatformFamily.Unknown;
    }

    private bool IsSha256Supported()
    {
        if (Family == CiscoPlatformFamily.CatalystIOSXE) return true;
        if (IosVersion.StartsWith("15.") || IosVersion.Contains("15."))
        {
            if (IosVersion.Contains("15.3") || IosVersion.Contains("15.4") || IosVersion.Contains("15.5") ||
                IosVersion.Contains("15.6") || IosVersion.Contains("15.7") || IosVersion.Contains("15.8") ||
                IosVersion.Contains("15.9"))
            {
                return true;
            }
        }
        return false;
    }
}
