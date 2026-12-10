using System.Collections.ObjectModel;
using System.IO.Ports;

namespace CiscoConfigDeployer.Models;

public enum DeviceRole
{
    SwitchL2,
    RouterL3
}

public enum ConnectionType
{
    Serial,
    Ssh
}

public class SerialPortConfig
{
    public string PortName { get; set; } = string.Empty;
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public Parity Parity { get; set; } = Parity.None;
    public StopBits StopBits { get; set; } = StopBits.One;
    public Handshake Handshake { get; set; } = Handshake.None;
}

public class SshConfig
{
    public string Host { get; set; } = "192.168.1.1";
    public int Port { get; set; } = 22;
    public string Username { get; set; } = "admin";
    public string Password { get; set; } = "cisco123";
    public SshAuthMethod AuthMethod { get; set; } = SshAuthMethod.Password;
    public string PrivateKeyPath { get; set; } = string.Empty;
    public string Passphrase { get; set; } = string.Empty;
    public string? EnableSecret { get; set; } = "cisco123";
}

public class Day0SecurityConfig
{
    public string Hostname { get; set; } = "Switch-01";
    public string DomainName { get; set; } = "lab.local";
    public bool DisableDnsLookup { get; set; } = true;
    public string EnableSecret { get; set; } = "cisco123";
    public bool UseSha256Secret { get; set; } = false;
    public string AdminUsername { get; set; } = "admin";
    public string AdminPassword { get; set; } = "cisco123";
    public int AdminPrivilege { get; set; } = 15;
    public bool EnableSshV2 { get; set; } = true;
    public bool DisableTelnet { get; set; } = true;
    public int ExecTimeoutMinutes { get; set; } = 10;
    public int ExecTimeoutSeconds { get; set; } = 0;
    public bool LoggingSynchronous { get; set; } = true;
    public bool ServicePasswordEncryption { get; set; } = true;
    public string BannerMotd { get; set; } =
        "************************************************************************\n" +
        "* WARNING: UNAUTHORIZED ACCESS TO THIS DEVICE IS STRICTLY PROHIBITED.  *\n" +
        "* ALL SESSIONS ARE MONITORED AND LOGGED.                               *\n" +
        "* DISCONNECT IMMEDIATELY IF YOU ARE NOT AN AUTHORIZED ADMINISTRATOR!   *\n" +
        "************************************************************************";
}

public class VlanItem
{
    public int VlanId { get; set; } = 10;
    public string Name { get; set; } = "MANAGEMENT";
    public string? SviIp { get; set; } = "192.168.10.1";
    public string? SubnetMask { get; set; } = "255.255.255.0";
    public string? HelperAddress { get; set; } // DHCP Relay на рівні SVI
}

public enum SwitchportMode
{
    Access,
    Trunk
}

public class SwitchportConfig
{
    public string InterfaceName { get; set; } = "GigabitEthernet0/1";
    public string Description { get; set; } = "Uplink_or_Access";
    public SwitchportMode Mode { get; set; } = SwitchportMode.Access;
    public int AccessVlan { get; set; } = 10;
    public int NativeVlan { get; set; } = 1;
    public string AllowedVlans { get; set; } = "10,20,30,99";
    public bool PortFast { get; set; } = true;
    public bool BpduGuard { get; set; } = true;
}

/// <summary>
/// Налаштування діапазону портів комутатора (interface range).
/// </summary>
public class InterfaceRangeConfig
{
    public string RangeString { get; set; } = "GigabitEthernet0/1 - 24";
    public string Description { get; set; } = "USER_ACCESS_PORTS";
    public SwitchportMode Mode { get; set; } = SwitchportMode.Access;
    public int AccessVlan { get; set; } = 20;
    public bool PortFast { get; set; } = true;
    public bool BpduGuard { get; set; } = true;
    public bool NoShutdown { get; set; } = true;
}

/// <summary>
/// Налаштування пулу адрес Cisco IOS DHCP Server.
/// </summary>
public class DhcpPoolConfig
{
    public string PoolName { get; set; } = "USERS_POOL_VLAN20";
    public string Network { get; set; } = "192.168.20.0";
    public string SubnetMask { get; set; } = "255.255.255.0";
    public string DefaultRouter { get; set; } = "192.168.20.1";
    public string DnsServer { get; set; } = "8.8.8.8 1.1.1.1";
    public string DomainName { get; set; } = "lab.local";
    public int LeaseDays { get; set; } = 1;
    public string? Option150Ip { get; set; } = "192.168.10.10"; // TFTP / IP-PBX для Cisco IP-телефонів
    public string? ExcludedStartIp { get; set; } = "192.168.20.1";
    public string? ExcludedEndIp { get; set; } = "192.168.20.20";
}

/// <summary>
/// Безпека комутатора: DHCP Snooping проти несанкціонованих DHCP серверів.
/// </summary>
public class DhcpSnoopingConfig
{
    public bool Enabled { get; set; } = true;
    public string VlanList { get; set; } = "10,20";
    public string TrustedInterface { get; set; } = "GigabitEthernet0/1";
}

/// <summary>
/// Саб-інтерфейс роутера для Router-on-a-Stick (802.1Q trunking).
/// </summary>
public class RouterSubInterface
{
    public string ParentInterface { get; set; } = "GigabitEthernet0/0/0";
    public int SubId { get; set; } = 10;
    public int VlanId { get; set; } = 10;
    public string IpAddress { get; set; } = "192.168.10.1";
    public string SubnetMask { get; set; } = "255.255.255.0";
    public string Description { get; set; } = "GATEWAY_VLAN_10";
    public string? HelperAddress { get; set; } = "192.168.1.100"; // DHCP Relay

    public string FullInterfaceName => $"{ParentInterface}.{SubId}";
}

/// <summary>
/// Конфігурація WAN інтерфейсу роутера (ISP Uplink).
/// </summary>
public class WanInterfaceConfig
{
    public string InterfaceName { get; set; } = string.Empty;
    public string Description { get; set; } = "UPLINK_TO_ISP";
    public bool UseDhcpClient { get; set; } = true;
    public string? StaticIp { get; set; } = "203.0.113.2";
    public string? StaticMask { get; set; } = "255.255.255.252";
    public bool EnableNatOutside { get; set; } = true;
}

public class StaticRouteItem
{
    public string DestinationPrefix { get; set; } = "0.0.0.0";
    public string SubnetMask { get; set; } = "0.0.0.0";
    public string NextHopOrInterface { get; set; } = "203.0.113.1";
}

public class OspfNetwork
{
    public string Network { get; set; } = "192.168.0.0";
    public string WildcardMask { get; set; } = "0.0.255.255";
    public int Area { get; set; } = 0;
}

public class OspfConfig
{
    public bool Enabled { get; set; } = false;
    public int ProcessId { get; set; } = 1;
    public string RouterId { get; set; } = "1.1.1.1";
    public ObservableCollection<OspfNetwork> Networks { get; set; } = [];
    public ObservableCollection<string> PassiveInterfaces { get; set; } = [];
}

public class NatConfig
{
    public bool Enabled { get; set; } = true;
    public int AclNumber { get; set; } = 1;
    public string InternalSubnet { get; set; } = "192.168.0.0";
    public string InternalWildcard { get; set; } = "0.0.255.255";
    public string OutsideInterface { get; set; } = string.Empty;
    public bool UseOverload { get; set; } = true; // PAT
}

/// <summary>
/// Комплексна модель повної конфігурації пристроїв Cisco (комутатори та маршрутизатори).
/// </summary>
public class CiscoConfigModel
{
    public DeviceRole Role { get; set; } = DeviceRole.SwitchL2;
    public Day0SecurityConfig Security { get; set; } = new();

    /// <summary>
    /// Апаратний контекст аудиту цільового пристрою (для адаптивного синтезу синтаксису).
    /// </summary>
    public DeviceAuditInfo? TargetAuditInfo { get; set; }

    /// <summary>
    /// Ознака обов'язковості 802.1Q інкапсуляції для trunk (автоматично true для Catalyst 3560/3750).
    /// </summary>
    public bool RequiresTrunkEncapsulation => TargetAuditInfo?.RequiresTrunkEncapsulationDot1q ?? false;

    // L2 Switching
    public ObservableCollection<VlanItem> Vlans { get; set; } = [];
    public ObservableCollection<SwitchportConfig> Interfaces { get; set; } = [];
    public ObservableCollection<InterfaceRangeConfig> Ranges { get; set; } = [];
    public DhcpSnoopingConfig DhcpSnooping { get; set; } = new();

    /// <summary>
    /// Шлюз за замовчуванням для L2 комутатора (команда 'ip default-gateway').
    /// Критично важливий для віддаленого доступу по SSH/Telnet з інших підмереж.
    /// </summary>
    public string DefaultGateway { get; set; } = "192.168.10.254";

    // DHCP Server
    public ObservableCollection<DhcpPoolConfig> DhcpPools { get; set; } = [];

    // L3 Router Modules
    public ObservableCollection<RouterSubInterface> SubInterfaces { get; set; } = [];
    public WanInterfaceConfig Wan { get; set; } = new();
    public ObservableCollection<StaticRouteItem> StaticRoutes { get; set; } = [];
    public OspfConfig Ospf { get; set; } = new();
    public NatConfig Nat { get; set; } = new();

    public CiscoConfigModel()
    {
        // Чистий старт за замовчуванням (без тестового сміття у вкладках)
    }

    /// <summary>
    /// Повне скидання конфігурації до чистого аркуша (0 VLANs, 0 саб-інтерфейсів, 0 пулів, чисті поля).
    /// </summary>
    public void ClearToBlank()
    {
        Role = DeviceRole.SwitchL2;
        TargetAuditInfo = null;
        DefaultGateway = string.Empty;

        Security.Hostname = string.Empty;
        Security.DomainName = string.Empty;
        Security.DisableDnsLookup = true;
        Security.EnableSecret = string.Empty;
        Security.UseSha256Secret = false;
        Security.AdminUsername = string.Empty;
        Security.AdminPassword = string.Empty;
        Security.BannerMotd = string.Empty;

        Vlans.Clear();
        Interfaces.Clear();
        Ranges.Clear();
        DhcpPools.Clear();
        SubInterfaces.Clear();
        StaticRoutes.Clear();
        Ospf.Networks.Clear();
        Ospf.PassiveInterfaces.Clear();
        Ospf.Enabled = false;

        Wan.InterfaceName = string.Empty;
        Wan.Description = string.Empty;
        Wan.UseDhcpClient = true;
        Wan.StaticIp = null;
        Wan.StaticMask = null;
        Wan.EnableNatOutside = true;

        Nat.Enabled = false;
        Nat.InternalSubnet = string.Empty;
        Nat.InternalWildcard = "0.0.255.255";
        Nat.OutsideInterface = string.Empty;
        Nat.UseOverload = true;

        DhcpSnooping.Enabled = false;
        DhcpSnooping.VlanList = string.Empty;
        DhcpSnooping.TrustedInterface = string.Empty;
    }
}
