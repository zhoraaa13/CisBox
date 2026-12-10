using System;
using System.Collections.Generic;
using System.Text;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;

namespace CiscoConfigDeployer.Services;

public sealed class CiscoConfigGenerator : ICiscoConfigGenerator
{
    public string GenerateConfiguration(CiscoConfigModel model)
    {
        var sb = new StringBuilder();

        sb.AppendLine("! ===========================================================");
        sb.AppendLine("! Cisco IOS / IOS-XE Automated Provisioning Configuration");
        sb.AppendLine($"! Роль пристрою: {(model.Role == DeviceRole.RouterL3 ? "L3 Router & Edge Gateway" : "L2/L3 Enterprise Switch")}");
        sb.AppendLine($"! Згенеровано: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine("! ===========================================================");
        sb.AppendLine();
        sb.AppendLine("configure terminal");
        sb.AppendLine();

        // 1. Day-0 Security & Base System Setup (з урахуванням сумісності IOS)
        AppendDay0Section(sb, model.Security, model.TargetAuditInfo);

        // 2. DHCP Server Pool Setup (працює як на роутерах, так і на L3 комутаторах)
        AppendDhcpServerSection(sb, model.DhcpPools);

        if (model.Role == DeviceRole.SwitchL2)
        {
            // 3. L2/L3 VLAN Configuration & SVI (з урахуванням маршрутизації)
            AppendVlanSection(sb, model.Vlans, model.DefaultGateway, model.TargetAuditInfo);

            // 4. Interface Ranges (діапазони портів з урахуванням 3560/3750 dot1q)
            AppendInterfaceRangesSection(sb, model.Ranges, model.RequiresTrunkEncapsulation);

            // 5. Індивідуальні Switchport порти (з урахуванням 3560/3750 dot1q)
            AppendInterfacesSection(sb, model.Interfaces, model.RequiresTrunkEncapsulation);

            // 6. DHCP Snooping Security
            AppendDhcpSnoopingSection(sb, model.DhcpSnooping);
        }
        else // RouterL3
        {
            // 3. Router-on-a-Stick Sub-interfaces
            AppendRouterSubInterfacesSection(sb, model.SubInterfaces);

            // 4. WAN Interface (DHCP Client або Static)
            AppendWanSection(sb, model.Wan);

            // 5. Static Routes
            AppendStaticRoutesSection(sb, model.StaticRoutes);

            // 6. Dynamic Routing OSPF
            AppendOspfSection(sb, model.Ospf);

            // 7. NAT / PAT Overload
            AppendNatSection(sb, model.Nat, model.Wan.InterfaceName);
        }

        // Завершення та збереження у NVRAM
        sb.AppendLine("!");
        sb.AppendLine("! --- Фіксація змін у NVRAM ---");
        sb.AppendLine("end");
        sb.AppendLine("write memory");

        return sb.ToString();
    }

    public IReadOnlyList<string> GenerateCommandLines(CiscoConfigModel model)
    {
        var fullText = GenerateConfiguration(model);
        return ParseCommandLines(fullText);
    }

    /// <summary>
    /// Парсить будь-який текст конфігурації Cisco IOS (автоматично згенерований, відредагований
    /// або вставлений користувачем з готового файлу) у чистий список команд для построкової заливки:
    /// - Відфільтровує коментарі '!' та порожні рядки;
    /// - Гарантує перехід у режим конфігурації ('configure terminal') для блоків налаштувань;
    /// - Гарантує вихід з режиму конфігурації ('end').
    /// </summary>
    public static IReadOnlyList<string> ParseCommandLines(string fullText)
    {
        if (string.IsNullOrWhiteSpace(fullText))
            return Array.Empty<string>();

        var lines = fullText.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
        var commands = new List<string>();

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith('!'))
                continue;

            commands.Add(trimmed);
        }

        if (commands.Count > 0)
        {
            var first = commands[0];
            bool isAlreadyInConfigMode = first.StartsWith("conf", StringComparison.OrdinalIgnoreCase);
            bool isExecCommand = first.StartsWith("show ", StringComparison.OrdinalIgnoreCase) ||
                                 first.StartsWith("ping ", StringComparison.OrdinalIgnoreCase) ||
                                 first.StartsWith("copy ", StringComparison.OrdinalIgnoreCase) ||
                                 first.StartsWith("write", StringComparison.OrdinalIgnoreCase) ||
                                 first.StartsWith("traceroute ", StringComparison.OrdinalIgnoreCase) ||
                                 first.StartsWith("debug ", StringComparison.OrdinalIgnoreCase) ||
                                 first.StartsWith("terminal ", StringComparison.OrdinalIgnoreCase) ||
                                 first.StartsWith("reload", StringComparison.OrdinalIgnoreCase);

            if (!isAlreadyInConfigMode && !isExecCommand)
            {
                commands.Insert(0, "configure terminal");
            }

            if (commands.Any(c => c.StartsWith("conf", StringComparison.OrdinalIgnoreCase)) &&
                !commands.Any(c => c.Equals("end", StringComparison.OrdinalIgnoreCase)))
            {
                commands.Add("end");
            }
        }

        return commands;
    }

    private static void AppendDay0Section(StringBuilder sb, Day0SecurityConfig sec, DeviceAuditInfo? auditInfo = null)
    {
        sb.AppendLine("! --- [1] Базові налаштування системи та Day-0 Security ---");

        var cleanHostname = string.IsNullOrWhiteSpace(sec.Hostname) ? "Device" : TransliterateToAscii(sec.Hostname).Replace(" ", "-");
        sb.AppendLine($"hostname {cleanHostname}");

        if (!string.IsNullOrWhiteSpace(sec.DomainName))
            sb.AppendLine($"ip domain-name {sec.DomainName.Trim()}");

        if (sec.DisableDnsLookup)
            sb.AppendLine("no ip domain-lookup");

        if (sec.ServicePasswordEncryption)
            sb.AppendLine("service password-encryption");

        if (!string.IsNullOrWhiteSpace(sec.EnableSecret))
        {
            // Адаптація під версію IOS: якщо пристрій не підтримує SHA-256 (IOS < 15.3), примусово Type 5 MD5
            bool useSha = sec.UseSha256Secret;
            if (auditInfo != null && !auditInfo.SupportsSha256Secret)
            {
                useSha = false;
            }

            if (useSha)
                sb.AppendLine($"enable secret algorithm-type sha256 {sec.EnableSecret}");
            else
                sb.AppendLine($"enable secret {sec.EnableSecret}");
        }

        bool hasLocalUser = !string.IsNullOrWhiteSpace(sec.AdminUsername) && !string.IsNullOrWhiteSpace(sec.AdminPassword);
        bool hasOnlyConsolePassword = string.IsNullOrWhiteSpace(sec.AdminUsername) && !string.IsNullOrWhiteSpace(sec.AdminPassword);

        if (hasLocalUser)
            sb.AppendLine($"username {sec.AdminUsername.Trim()} privilege {sec.AdminPrivilege} secret {sec.AdminPassword.Trim()}");

        if (sec.EnableSshV2)
        {
            int modulus = auditInfo?.RecommendedRsaModulus ?? 2048;
            sb.AppendLine($"crypto key generate rsa modulus {modulus}");
            sb.AppendLine("ip ssh version 2");
        }

        // --- Консольний порт (line con 0) ---
        sb.AppendLine("line con 0");
        sb.AppendLine($" exec-timeout {sec.ExecTimeoutMinutes} {sec.ExecTimeoutSeconds}");
        if (sec.LoggingSynchronous) sb.AppendLine(" logging synchronous");

        if (hasLocalUser)
        {
            sb.AppendLine(" login local");
        }
        else if (hasOnlyConsolePassword)
        {
            // Якщо логін не ввели, а пароль ввели - класичний пароль на лінію
            sb.AppendLine($" password {sec.AdminPassword.Trim()}");
            sb.AppendLine(" login");
        }
        else
        {
            // Якщо поля порожні - повний відкритий доступ без блокування (нульовий ризик lockout)
            sb.AppendLine(" no login");
        }
        sb.AppendLine(" exit");

        // --- Термінальні лінії (line vty 0 15) ---
        sb.AppendLine("line vty 0 15");
        sb.AppendLine($" exec-timeout {sec.ExecTimeoutMinutes} {sec.ExecTimeoutSeconds}");
        if (sec.LoggingSynchronous) sb.AppendLine(" logging synchronous");
        if (sec.DisableTelnet) sb.AppendLine(" transport input ssh");

        if (hasLocalUser)
        {
            sb.AppendLine(" login local");
        }
        else if (hasOnlyConsolePassword)
        {
            sb.AppendLine($" password {sec.AdminPassword.Trim()}");
            sb.AppendLine(" login");
        }
        else
        {
            sb.AppendLine(" no login");
        }
        sb.AppendLine(" exit");

        if (!string.IsNullOrWhiteSpace(sec.BannerMotd))
        {
            sb.AppendLine("banner motd ^C");
            sb.AppendLine(TransliterateToAscii(sec.BannerMotd.Trim()));
            sb.AppendLine("^C");
        }

        sb.AppendLine();
    }

    private static void AppendDhcpServerSection(StringBuilder sb, IEnumerable<DhcpPoolConfig> pools)
    {
        bool hasPools = false;
        foreach (var p in pools)
        {
            if (string.IsNullOrWhiteSpace(p.PoolName) || string.IsNullOrWhiteSpace(p.Network))
                continue;

            if (!hasPools)
            {
                sb.AppendLine("! --- [DHCP Server] Пули та виключення адрес ---");
                sb.AppendLine("service dhcp");
                hasPools = true;
            }

            // Excluded addresses
            if (!string.IsNullOrWhiteSpace(p.ExcludedStartIp))
            {
                if (!string.IsNullOrWhiteSpace(p.ExcludedEndIp) && p.ExcludedStartIp != p.ExcludedEndIp)
                    sb.AppendLine($"ip dhcp excluded-address {p.ExcludedStartIp.Trim()} {p.ExcludedEndIp.Trim()}");
                else
                    sb.AppendLine($"ip dhcp excluded-address {p.ExcludedStartIp.Trim()}");
            }

            sb.AppendLine($"ip dhcp pool {p.PoolName.Trim()}");
            sb.AppendLine($" network {p.Network.Trim()} {p.SubnetMask.Trim()}");
            if (!string.IsNullOrWhiteSpace(p.DefaultRouter))
                sb.AppendLine($" default-router {p.DefaultRouter.Trim()}");
            if (!string.IsNullOrWhiteSpace(p.DnsServer))
                sb.AppendLine($" dns-server {p.DnsServer.Trim()}");
            if (!string.IsNullOrWhiteSpace(p.DomainName))
                sb.AppendLine($" domain-name {p.DomainName.Trim()}");
            if (p.LeaseDays > 0)
                sb.AppendLine($" lease {p.LeaseDays}");
            if (!string.IsNullOrWhiteSpace(p.Option150Ip))
                sb.AppendLine($" option 150 ip {p.Option150Ip.Trim()}");
            sb.AppendLine(" exit");
        }

        if (hasPools) sb.AppendLine();
    }

    private static void AppendVlanSection(StringBuilder sb, IEnumerable<VlanItem> vlans, string? defaultGateway = null, DeviceAuditInfo? auditInfo = null)
    {
        sb.AppendLine("! --- [L2/L3 Switching] VLAN та SVI інтерфейси ---");

        // Захист від пастки VTP Client: б/в комутатори можуть бути у режимі Client,
        // що блокує команду 'vlan XX'. Примусово переводимо у Transparent.
        sb.AppendLine("vtp mode transparent");

        var sviList = new List<VlanItem>();

        foreach (var vlan in vlans)
        {
            if (vlan.VlanId < 1 || vlan.VlanId > 4094) continue;
            sb.AppendLine($"vlan {vlan.VlanId}");
            if (!string.IsNullOrWhiteSpace(vlan.Name))
                sb.AppendLine($" name {TransliterateToAscii(vlan.Name.Trim()).Replace(" ", "_")}");
            sb.AppendLine(" exit");

            if (!string.IsNullOrWhiteSpace(vlan.SviIp) && !string.IsNullOrWhiteSpace(vlan.SubnetMask))
                sviList.Add(vlan);
        }

        foreach (var svi in sviList)
        {
            sb.AppendLine($"interface Vlan{svi.VlanId}");
            sb.AppendLine($" ip address {svi.SviIp!.Trim()} {svi.SubnetMask!.Trim()}");
            if (!string.IsNullOrWhiteSpace(svi.HelperAddress))
                sb.AppendLine($" ip helper-address {svi.HelperAddress.Trim()}");
            sb.AppendLine(" no shutdown");
            sb.AppendLine(" exit");
        }

        // Адаптація L2 vs L3: якщо на Multilayer L3 комутаторі налаштовано декілька SVI,
        // обов'язково активуємо апаратну маршрутизацію між ними через 'ip routing'.
        // Якщо це чистий L2 комутатор (2960/2950), 'ip routing' заборонено і НЕ генерується!
        bool isMultilayerRouting = sviList.Count > 1 && (auditInfo == null || auditInfo.SupportsIpRouting);
        if (isMultilayerRouting)
        {
            sb.AppendLine("! --- [L3 Multilayer] Активація апаратної маршрутизації між VLAN ---");
            sb.AppendLine("ip routing");
        }

        // Шлюз за замовчуванням: для L2 - виключно 'ip default-gateway',
        // для Multilayer L3 з ip routing - 'ip route 0.0.0.0 0.0.0.0'
        if (!string.IsNullOrWhiteSpace(defaultGateway))
        {
            if (isMultilayerRouting)
            {
                sb.AppendLine($"ip route 0.0.0.0 0.0.0.0 {defaultGateway.Trim()}");
            }
            else
            {
                sb.AppendLine($"ip default-gateway {defaultGateway.Trim()}");
            }
        }

        sb.AppendLine();
    }

    private static void AppendInterfaceRangesSection(StringBuilder sb, IEnumerable<InterfaceRangeConfig> ranges, bool requiresTrunkEncapsulation = false)
    {
        foreach (var r in ranges)
        {
            if (string.IsNullOrWhiteSpace(r.RangeString)) continue;

            sb.AppendLine($"! --- Діапазон портів: {r.RangeString} ---");
            sb.AppendLine($"interface range {r.RangeString.Trim()}");
            if (!string.IsNullOrWhiteSpace(r.Description))
                sb.AppendLine($" description {TransliterateToAscii(r.Description.Trim()).Replace(" ", "_")}");

            if (r.Mode == SwitchportMode.Access)
            {
                sb.AppendLine(" switchport mode access");
                sb.AppendLine($" switchport access vlan {r.AccessVlan}");
                if (r.PortFast) sb.AppendLine(" spanning-tree portfast");
                if (r.BpduGuard) sb.AppendLine(" spanning-tree bpduguard enable");
            }
            else
            {
                // Для Catalyst 3560/3750 Cisco вимагає спочатку задати інкапсуляцію
                if (requiresTrunkEncapsulation)
                    sb.AppendLine(" switchport trunk encapsulation dot1q");

                sb.AppendLine(" switchport mode trunk");
            }

            if (r.NoShutdown) sb.AppendLine(" no shutdown");
            sb.AppendLine(" exit");
        }
        sb.AppendLine();
    }

    private static void AppendInterfacesSection(StringBuilder sb, IEnumerable<SwitchportConfig> interfaces, bool requiresTrunkEncapsulation = false)
    {
        sb.AppendLine("! --- Індивідуальні інтерфейси комутатора ---");
        foreach (var iface in interfaces)
        {
            if (string.IsNullOrWhiteSpace(iface.InterfaceName)) continue;
            sb.AppendLine($"interface {iface.InterfaceName.Trim()}");
            if (!string.IsNullOrWhiteSpace(iface.Description))
                sb.AppendLine($" description {TransliterateToAscii(iface.Description.Trim()).Replace(" ", "_")}");

            if (iface.Mode == SwitchportMode.Access)
            {
                sb.AppendLine(" switchport mode access");
                sb.AppendLine($" switchport access vlan {iface.AccessVlan}");
                if (iface.PortFast) sb.AppendLine(" spanning-tree portfast");
                if (iface.BpduGuard) sb.AppendLine(" spanning-tree bpduguard enable");
            }
            else
            {
                // Для Catalyst 3560/3750 Cisco вимагає спочатку задати інкапсуляцію
                if (requiresTrunkEncapsulation)
                    sb.AppendLine(" switchport trunk encapsulation dot1q");

                sb.AppendLine(" switchport mode trunk");
                if (iface.NativeVlan > 0) sb.AppendLine($" switchport trunk native vlan {iface.NativeVlan}");
                if (!string.IsNullOrWhiteSpace(iface.AllowedVlans)) sb.AppendLine($" switchport trunk allowed vlan {iface.AllowedVlans.Trim()}");
            }

            sb.AppendLine(" no shutdown");
            sb.AppendLine(" exit");
        }
        sb.AppendLine();
    }

    private static void AppendDhcpSnoopingSection(StringBuilder sb, DhcpSnoopingConfig snooping)
    {
        if (!snooping.Enabled) return;

        sb.AppendLine("! --- Захист комутатора: DHCP Snooping ---");
        sb.AppendLine("ip dhcp snooping");
        if (!string.IsNullOrWhiteSpace(snooping.VlanList))
            sb.AppendLine($"ip dhcp snooping vlan {snooping.VlanList.Trim()}");
        sb.AppendLine("no ip dhcp snooping information option");

        if (!string.IsNullOrWhiteSpace(snooping.TrustedInterface))
        {
            sb.AppendLine($"interface {snooping.TrustedInterface.Trim()}");
            sb.AppendLine(" ip dhcp snooping trust");
            sb.AppendLine(" exit");
        }
        sb.AppendLine();
    }

    private static void AppendRouterSubInterfacesSection(StringBuilder sb, IEnumerable<RouterSubInterface> subIfs)
    {
        sb.AppendLine("! --- [L3 Routing] Router-on-a-Stick (802.1Q) ---");
        var enabledParents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var sub in subIfs)
        {
            if (string.IsNullOrWhiteSpace(sub.ParentInterface)) continue;

            // Вмикаємо батьківський інтерфейс один раз
            if (enabledParents.Add(sub.ParentInterface))
            {
                sb.AppendLine($"interface {sub.ParentInterface.Trim()}");
                sb.AppendLine(" no shutdown");
                sb.AppendLine(" exit");
            }

            sb.AppendLine($"interface {sub.FullInterfaceName}");
            if (!string.IsNullOrWhiteSpace(sub.Description))
                sb.AppendLine($" description {TransliterateToAscii(sub.Description.Trim()).Replace(" ", "_")}");
            sb.AppendLine($" encapsulation dot1Q {sub.VlanId}");
            sb.AppendLine($" ip address {sub.IpAddress.Trim()} {sub.SubnetMask.Trim()}");
            if (!string.IsNullOrWhiteSpace(sub.HelperAddress))
                sb.AppendLine($" ip helper-address {sub.HelperAddress.Trim()}");
            sb.AppendLine(" ip nat inside");
            sb.AppendLine(" no shutdown");
            sb.AppendLine(" exit");
        }
        sb.AppendLine();
    }

    private static void AppendWanSection(StringBuilder sb, WanInterfaceConfig wan)
    {
        if (string.IsNullOrWhiteSpace(wan.InterfaceName)) return;

        sb.AppendLine("! --- [WAN Interface] Підключення до інтернет-провайдера ---");
        sb.AppendLine($"interface {wan.InterfaceName.Trim()}");
        if (!string.IsNullOrWhiteSpace(wan.Description))
            sb.AppendLine($" description {TransliterateToAscii(wan.Description.Trim()).Replace(" ", "_")}");

        if (wan.UseDhcpClient)
        {
            sb.AppendLine(" ip address dhcp");
        }
        else if (!string.IsNullOrWhiteSpace(wan.StaticIp) && !string.IsNullOrWhiteSpace(wan.StaticMask))
        {
            sb.AppendLine($" ip address {wan.StaticIp.Trim()} {wan.StaticMask.Trim()}");
        }

        if (wan.EnableNatOutside)
            sb.AppendLine(" ip nat outside");

        sb.AppendLine(" no shutdown");
        sb.AppendLine(" exit");
        sb.AppendLine();
    }

    private static void AppendStaticRoutesSection(StringBuilder sb, IEnumerable<StaticRouteItem> routes)
    {
        bool hasRoutes = false;
        foreach (var r in routes)
        {
            if (string.IsNullOrWhiteSpace(r.DestinationPrefix) || string.IsNullOrWhiteSpace(r.NextHopOrInterface))
                continue;

            if (!hasRoutes)
            {
                sb.AppendLine("! --- [Routing] Статичні маршрути та Default Gateway ---");
                sb.AppendLine("ip routing");
                hasRoutes = true;
            }

            sb.AppendLine($"ip route {r.DestinationPrefix.Trim()} {r.SubnetMask.Trim()} {r.NextHopOrInterface.Trim()}");
        }

        if (hasRoutes) sb.AppendLine();
    }

    private static void AppendOspfSection(StringBuilder sb, OspfConfig ospf)
    {
        if (!ospf.Enabled) return;

        sb.AppendLine("! --- [Routing] Динамічна маршрутизація OSPF ---");
        sb.AppendLine($"router ospf {ospf.ProcessId}");
        if (!string.IsNullOrWhiteSpace(ospf.RouterId))
            sb.AppendLine($" router-id {ospf.RouterId.Trim()}");

        foreach (var net in ospf.Networks)
        {
            sb.AppendLine($" network {net.Network.Trim()} {net.WildcardMask.Trim()} area {net.Area}");
        }

        foreach (var p in ospf.PassiveInterfaces)
        {
            if (!string.IsNullOrWhiteSpace(p))
                sb.AppendLine($" passive-interface {p.Trim()}");
        }

        sb.AppendLine(" exit");
        sb.AppendLine();
    }

    private static void AppendNatSection(StringBuilder sb, NatConfig nat, string wanInterface)
    {
        if (!nat.Enabled) return;

        // Пріоритет віддається wanInterface (на якому налаштовано 'ip nat outside').
        // Якщо він не заданий, використовуємо nat.OutsideInterface.
        var outIface = !string.IsNullOrWhiteSpace(wanInterface)
            ? wanInterface.Trim()
            : (!string.IsNullOrWhiteSpace(nat.OutsideInterface) ? nat.OutsideInterface.Trim() : string.Empty);

        if (string.IsNullOrWhiteSpace(outIface))
            return;

        sb.AppendLine("! --- [NAT / PAT] Трансляція мережевих адрес (Overload) ---");
        sb.AppendLine($"access-list {nat.AclNumber} permit {nat.InternalSubnet.Trim()} {nat.InternalWildcard.Trim()}");

        if (nat.UseOverload)
            sb.AppendLine($"ip nat inside source list {nat.AclNumber} interface {outIface} overload");
        else
            sb.AppendLine($"ip nat inside source list {nat.AclNumber} interface {outIface}");

        sb.AppendLine();
    }

    /// <summary>
    /// Автоматична транслітерація українського/кириличного тексту в чистий 7-бітний ASCII.
    /// Запобігає появі знаків питання (????) у Cisco CLI (консоль UART / Telnet).
    /// </summary>
    public static string TransliterateToAscii(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var sb = new StringBuilder(text.Length * 2);

        foreach (char c in text)
        {
            switch (c)
            {
                case 'А': sb.Append("A"); break;
                case 'а': sb.Append("a"); break;
                case 'Б': sb.Append("B"); break;
                case 'б': sb.Append("b"); break;
                case 'В': sb.Append("V"); break;
                case 'в': sb.Append("v"); break;
                case 'Г': sb.Append("H"); break;
                case 'г': sb.Append("h"); break;
                case 'Ґ': sb.Append("G"); break;
                case 'ґ': sb.Append("g"); break;
                case 'Д': sb.Append("D"); break;
                case 'д': sb.Append("d"); break;
                case 'Е': sb.Append("E"); break;
                case 'е': sb.Append("e"); break;
                case 'Є': sb.Append("Ye"); break;
                case 'є': sb.Append("ye"); break;
                case 'Ж': sb.Append("Zh"); break;
                case 'ж': sb.Append("zh"); break;
                case 'З': sb.Append("Z"); break;
                case 'з': sb.Append("z"); break;
                case 'И': sb.Append("Y"); break;
                case 'и': sb.Append("y"); break;
                case 'І': sb.Append("I"); break;
                case 'і': sb.Append("i"); break;
                case 'Ї': sb.Append("Yi"); break;
                case 'ї': sb.Append("yi"); break;
                case 'Й': sb.Append("Y"); break;
                case 'й': sb.Append("i"); break;
                case 'К': sb.Append("K"); break;
                case 'к': sb.Append("k"); break;
                case 'Л': sb.Append("L"); break;
                case 'л': sb.Append("l"); break;
                case 'М': sb.Append("M"); break;
                case 'м': sb.Append("m"); break;
                case 'Н': sb.Append("N"); break;
                case 'н': sb.Append("n"); break;
                case 'О': sb.Append("O"); break;
                case 'о': sb.Append("o"); break;
                case 'П': sb.Append("P"); break;
                case 'п': sb.Append("p"); break;
                case 'Р': sb.Append("R"); break;
                case 'р': sb.Append("r"); break;
                case 'С': sb.Append("S"); break;
                case 'с': sb.Append("s"); break;
                case 'Т': sb.Append("T"); break;
                case 'т': sb.Append("t"); break;
                case 'У': sb.Append("U"); break;
                case 'у': sb.Append("u"); break;
                case 'Ф': sb.Append("F"); break;
                case 'ф': sb.Append("f"); break;
                case 'Х': sb.Append("Kh"); break;
                case 'х': sb.Append("kh"); break;
                case 'Ц': sb.Append("Ts"); break;
                case 'ц': sb.Append("ts"); break;
                case 'Ч': sb.Append("Ch"); break;
                case 'ч': sb.Append("ch"); break;
                case 'Ш': sb.Append("Sh"); break;
                case 'ш': sb.Append("sh"); break;
                case 'Щ': sb.Append("Shch"); break;
                case 'щ': sb.Append("shch"); break;
                case 'Ь': break;
                case 'ь': break;
                case 'Ю': sb.Append("Yu"); break;
                case 'ю': sb.Append("yu"); break;
                case 'Я': sb.Append("Ya"); break;
                case 'я': sb.Append("ya"); break;
                case '\'':
                case '’':
                case '`':
                case '‘': sb.Append("'"); break;
                case '«':
                case '»':
                case '“':
                case '”': sb.Append("\""); break;
                case '—':
                case '–':
                case '−': sb.Append("-"); break;
                case '№': sb.Append("No"); break;
                case 'Ы': sb.Append("Y"); break;
                case 'ы': sb.Append("y"); break;
                case 'Э': sb.Append("E"); break;
                case 'э': sb.Append("e"); break;
                case 'Ё': sb.Append("Yo"); break;
                case 'ё': sb.Append("yo"); break;
                case 'Ъ':
                case 'ъ': break;
                default:
                    if (c <= 127)
                    {
                        sb.Append(c);
                    }
                    else
                    {
                        sb.Append('?');
                    }
                    break;
            }
        }

        return sb.ToString();
    }
}
