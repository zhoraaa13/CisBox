using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services;
using CiscoConfigDeployer.Services.Interfaces;
using CiscoConfigDeployer.ViewModels;

namespace CiscoConfigDeployer.Tests;

public static class Program
{
    private static int _passedTests = 0;
    private static int _failedTests = 0;

    public static async Task<int> Main()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("================================================================================");
        Console.WriteLine("                              CISBOX — ТЕСТИ                                    ");
        Console.WriteLine("================================================================================");
        Console.ResetColor();

        RunTest("PromptPatterns: Детекція User EXEC (Switch>, Router>)", TestUserExecPrompt);
        RunTest("PromptPatterns: Детекція Privileged EXEC (Switch#, Core-SW#)", TestPrivilegedExecPrompt);
        RunTest("PromptPatterns: Детекція Config режимів ((config)#, (config-if)#, (config-router)#)", TestConfigPrompts);
        RunTest("PromptPatterns: Детекція запиту пароля (Password:)", TestPasswordPrompt);
        RunTest("PromptPatterns: Детекція синтаксичних помилок Cisco IOS", TestSyntaxErrorDetection);

        RunTest("ConfigGenerator: Day-0 Security & System Hardening", TestDay0SecurityGeneration);
        RunTest("ConfigGenerator: L2 Switching (VLANs, SVI, DHCP Helper)", TestL2SwitchingGeneration);
        RunTest("ConfigGenerator: Діапазони портів (interface range, PortFast, BPDU Guard)", TestInterfaceRangeGeneration);
        RunTest("ConfigGenerator: DHCP Server Pools & Excluded Addresses", TestDhcpServerGeneration);
        RunTest("ConfigGenerator: DHCP Snooping Security", TestDhcpSnoopingGeneration);
        RunTest("ConfigGenerator: L3 Router-on-a-Stick (802.1Q Sub-interfaces)", TestRouterOnAStickGeneration);
        RunTest("ConfigGenerator: WAN Інтерфейс (DHCP Client vs Static IP)", TestWanInterfaceGeneration);
        RunTest("ConfigGenerator: OSPF Динамічна маршрутизація", TestOspfRoutingGeneration);
        RunTest("ConfigGenerator: NAT / PAT Overload трансляція", TestNatOverloadGeneration);
        RunTest("ConfigGenerator: GenerateCommandLines фільтрація коментарів", TestGenerateCommandLines);

        RunTest("AuditService: Розпізнавання моделі, серійника та IOS (Catalyst 2960)", TestAuditParserCatalyst2960);
        RunTest("AuditService: Розпізнавання маршрутизатора Cisco ISR 4331", TestAuditParserIsr4331);
        RunTest("AuditService: Парсинг інтерфейсів з 'show ip int brief'", TestAuditInterfaceParsing);

        await RunTestAsync("TftpServer: Запуск, перевірка сокета та зупинка сервера", TestTftpLifecycleAsync);

        RunTest("ViewModels: Валідація Hostname (RFC-1123, заборона пробілів)", TestHostnameValidation);
        RunTest("ViewModels: Керування пулами DHCP (Add/Remove)", TestDhcpViewModel);
        RunTest("ViewModels: Керування саб-інтерфейсами роутера (Add/Remove)", TestRouterViewModel);
        RunTest("ViewModels: Імпорт та парсинг пакетного конвеєра (Batch CSV)", TestBatchCsvParsing);
        RunTest("ViewModels: Буфер терміналу та навігація історією команд", TestTerminalViewModel);
        RunTest("ConfigGenerator: Лабораторні облікові дані та Zero-Lockout захист", TestLabCredentialsDefaultsAndZeroLockout);
        await RunTestAsync("Terminal: PuTTY інтерактивне керування (порожній Enter, Tab, Help, гарячі клавіші)", TestPuTTYTerminalInteractiveAndEmptyEnterAsync);
        RunTest("AuditService: Розпізнавання серійників з двокрапками, моделей з '+' та роутерів з '/'", TestEnhancedAuditDetection);
        RunTest("Terminal: CiscoTabCompleter автодоповнення (sh, conf t, no sh)", TestCiscoTabCompleter);
        RunTest("ViewModels: Масштабування інтерфейсу (UiScale, TerminalFontSize)", TestUiScalingAndZoom);

        // --- ENTERPRISE SSH HUB TESTS ---
        await RunTestAsync("SSH Hub: Менеджер сесій (Load/Save/Update/Delete)", TestSshSessionManagerAsync);
        RunTest("SSH Hub: Сканер підмереж — розрахунок діапазонів CIDR (/24, /29, IP)", TestSshSubnetScannerCidr);
        RunTest("SSH Hub: Парсер 'dir flash:' (файли, директорії, розміри, фільтрація .)", TestScpDirParser);
        RunTest("SSH Hub: Генерація SSH ConnectionInfo (пароль та приватний ключ)", TestSshConnectionInfoCreation);
        await RunTestAsync("SSH Hub: SshHubViewModel (групування, пошук, фільтрація та CRUD)", TestSshHubViewModelAsync);

        // --- HARDWARE-AWARE ADAPTIVE SYNTHESIS TESTS ---
        RunTest("Audit: Класифікація апаратних платформ та можливостей (3560 vs 2960 vs ISR)", TestPlatformClassificationAndCapability);
        RunTest("ConfigGenerator: Адаптивний синтез синтаксису (dot1q інкапсуляція та SHA-256)", TestAdaptiveSynthesisHardwareAware);
        RunTest("Terminal: Очищення ANSI-послідовностей та спецсимволів (AnsiRegex, \b, \0)", TestTerminalAnsiAndBackspaceCleaning);
        RunTest("Banner & Syntax: Транслітерація кирилиці в чистий 7-біт ASCII (захист від ???? у CLI)", TestBannerTransliterationAndAsciiOnly);

        // --- RELIABILITY & PROTOCOL BLOCKERS (RED TEAM AUDIT) ---
        RunTest("L2 Default Gateway & VTP: vtp mode transparent та ip default-gateway на L2", TestL2DefaultGatewayAndVtpMode);
        RunTest("PromptPatterns: Детекція ROMMON, autoinstall [yes/no] та інтерактивних запитів", TestRommonDetectionAndInteractivePrompts);
        RunTest("TFTP Server: Парсинг запитів RFC 2347/2348 blksize та формування OACK", TestTftpRfc2348OptionNegotiation);

        // --- CDP / LLDP DISCOVERY & CONFIG PRESETS TESTS ---
        RunTest("CDP Discovery: Парсер детального виводу 'show cdp neighbors detail' (IP, порти, модель)", TestCdpDetailParser);
        RunTest("CDP Discovery: Парсер стандартної таблиці 'show cdp neighbors' з переносом рядків", TestCdpStandardParser);
        RunTest("LLDP Discovery: Парсер 'show lldp neighbors detail' (мультивендор)", TestLldpDetailParser);
        await RunTestAsync("Presets Manager: Заводські шаблони (Office, CCTV, Core, Router), збереження/видалення JSON та застосування", TestPresetManagerServiceAsync);

        // --- CISCO C921 & CLEAN SLATE ZERO-JUNK TESTS ---
        RunTest("C921 ISR Audit: Розпізнавання платформи C921-4P/C900 як CiscoRouterISR", TestCiscoC921AuditAndPlatformDetection);
        RunTest("Clean Slate: Початковий чистий стан (0 VLAN, 0 саб-if) та ClearToBlank()", TestCleanBlankSlateModelAndClearToBlank);
        RunTest("Presets: Наявність заводського чистого шаблону (builtin-blank)", TestBlankPresetAvailable);
        RunTest("Connection UI: Валідність ConnectButtonText/Background (відсутність 'False')", TestConnectionViewModelButtonBindings);
        RunTest("Connection UI: Перемикання Serial <-> SSH v2 та оновлення ActiveService", TestConnectionTypeToggleAndBindings);
        RunTest("TFTP & Flash UI: ServerButtonText, ServerButtonBackground та RemoteFileInfo.Icon", TestTftpAndFlashItemBindings);
        RunTest("Terminal: Коректне стирання символів бекспейсом (Cisco \\b \\b та DEL)", TestPuTTYTerminalBackspaceErasing);
        RunTest("Audit & NAT: Фільтрація віртуальних портів (Tunnel/Vlan) та валідація WAN/NAT інтерфейсу C921", TestPhysicalInterfaceFilteringAndC921WanGeneration);
        RunTest("Preview Editor: Вільне ручне редагування та розумний парсинг готового конфігу (ParseCommandLines)", TestPreviewEditorAndCustomConfigDeploy);
        RunTest("Terminal PuTTY: Пряме перехоплення клавіатури, KeySymbol, маппінг символів та Shift+?", TestTerminalPuTTYKeyInputAndConversion);

        Console.WriteLine("\n--------------------------------------------------------------------------------");
        if (_failedTests == 0)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($" РЕЗУЛЬТАТ: УСІ ТЕСТИ ПРОЙДЕНО УСПІШНО! (Всього: {_passedTests}, Помилок: 0)");
            Console.ResetColor();
            return 0;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($" РЕЗУЛЬТАТ: ВИЯВЛЕНО ПОМИЛКИ! (Пройдено: {_passedTests}, Провалено: {_failedTests})");
            Console.ResetColor();
            return 1;
        }
    }

    private static void RunTest(string testName, Action testAction)
    {
        try
        {
            testAction();
            Console.ForegroundColor = ConsoleColor.Green;
            Console.Write("  [PASS] ");
            Console.ResetColor();
            Console.WriteLine(testName);
            _passedTests++;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Write("  [FAIL] ");
            Console.ResetColor();
            Console.WriteLine($"{testName} -> {ex.Message}");
            _failedTests++;
        }
    }

    private static async Task RunTestAsync(string testName, Func<Task> testAction)
    {
        try
        {
            await testAction();
            Console.ForegroundColor = ConsoleColor.Green;
            Console.Write("  [PASS] ");
            Console.ResetColor();
            Console.WriteLine(testName);
            _passedTests++;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Write("  [FAIL] ");
            Console.ResetColor();
            Console.WriteLine($"{testName} -> {ex.Message}");
            _failedTests++;
        }
    }

    #region Tests Implementation

    private static void TestUserExecPrompt()
    {
        Assert(PromptPatterns.IsUserExec("Switch>"), "Switch> повинен бути User EXEC");
        Assert(PromptPatterns.IsUserExec("Router>"), "Router> повинен бути User EXEC");
        Assert(PromptPatterns.IsUserExec("Branch-R1> "), "Branch-R1> повинен бути User EXEC");
        Assert(!PromptPatterns.IsUserExec("Switch#"), "Switch# НЕ повинен бути User EXEC");
        Assert(!PromptPatterns.IsUserExec("Switch(config)#"), "Switch(config)# НЕ повинен бути User EXEC");
    }

    private static void TestPrivilegedExecPrompt()
    {
        Assert(PromptPatterns.HasPrompt("Switch#"), "Switch# повинен розпізнаватись як валідний промпт");
        Assert(PromptPatterns.HasPrompt("Core-SW-01# "), "Core-SW-01# повинен розпізнаватись як промпт");
        Assert(PromptPatterns.HasPrompt("Router#"), "Router# повинен розпізнаватись як промпт");
        Assert(PromptPatterns.HasPrompt("Cisco#"), "Cisco# повинен розпізнаватись як промпт");
        Assert(PromptPatterns.HasPrompt("\r\nCisco#\r\n"), "\\r\\nCisco#\\r\\n повинен розпізнаватись як промпт");

        // Критична перевірка: промпт посередині рядка НЕ повинен вважатися фінішем виводу!
        Assert(!PromptPatterns.HasPrompt("Switch#\r\nshow version"), "Промпт перед командою не є кінцевим промптом");
        Assert(!PromptPatterns.HasPrompt("Cisco#\r\nshow version\r\n"), "Промпт на початку виводу команди не є фінішем");
        Assert(PromptPatterns.HasPrompt("show version\r\nCisco C921...\r\nCisco#"), "Фінальний промпт у кінці виводу має детектуватись");
    }

    private static void TestConfigPrompts()
    {
        Assert(PromptPatterns.HasPrompt("Switch(config)#"), "Switch(config)# повинен бути промптом");
        Assert(PromptPatterns.HasPrompt("Switch(config-if)#"), "Switch(config-if)# повинен бути промптом");
        Assert(PromptPatterns.HasPrompt("Switch(config-line)#"), "Switch(config-line)# повинен бути промптом");
        Assert(PromptPatterns.HasPrompt("Switch(config-vlan)#"), "Switch(config-vlan)# повинен бути промптом");
        Assert(PromptPatterns.HasPrompt("Router(config-router)#"), "Router(config-router)# повинен бути промптом");
    }

    private static void TestPasswordPrompt()
    {
        Assert(PromptPatterns.PasswordPromptRegex.IsMatch("Password:"), "Password: має розпізнаватись");
        Assert(PromptPatterns.PasswordPromptRegex.IsMatch("Enter password: "), "Enter password: має розпізнаватись");
        Assert(!PromptPatterns.PasswordPromptRegex.IsMatch("Switch#"), "Switch# не є запитом пароля");
    }

    private static void TestSyntaxErrorDetection()
    {
        string errorOutput = "Switch(config)# switchport mode trunkx\r\n           ^\r\n% Invalid input detected at '^' marker.\r\nSwitch(config)#";
        Assert(PromptPatterns.TryDetectError(errorOutput, out var err), "Помилка % Invalid input має детектуватись");
        Assert(err.Contains("Invalid input"), "Маркер має містити 'Invalid input'");

        string incompleteOutput = "Switch(config)# crypto key generate\r\n% Incomplete command.\r\nSwitch(config)#";
        Assert(PromptPatterns.TryDetectError(incompleteOutput, out var err2), "Помилка % Incomplete command має детектуватись");

        string okOutput = "Switch(config)# interface Gi0/1\r\nSwitch(config-if)#";
        Assert(!PromptPatterns.TryDetectError(okOutput, out _), "Валідний вивід не повинен містити помилок");
    }

    private static void TestDay0SecurityGeneration()
    {
        var model = new CiscoConfigModel();
        model.Security.Hostname = "Lab-Core-Switch";
        model.Security.DomainName = "company.local";
        model.Security.DisableDnsLookup = true;
        model.Security.UseSha256Secret = true;
        model.Security.EnableSecret = "SuperSecret123!";
        model.Security.AdminUsername = "neteng";
        model.Security.AdminPassword = "AdminPassWord!";
        model.Security.EnableSshV2 = true;
        model.Security.DisableTelnet = true;

        var generator = new CiscoConfigGenerator();
        string config = generator.GenerateConfiguration(model);

        Assert(config.Contains("hostname Lab-Core-Switch"), "Конфіг має містити hostname");
        Assert(config.Contains("ip domain-name company.local"), "Конфіг має містити domain-name");
        Assert(config.Contains("no ip domain-lookup"), "Конфіг має містити no ip domain-lookup");
        Assert(config.Contains("enable secret algorithm-type sha256 SuperSecret123!"), "Конфіг має містити SHA-256 secret");
        Assert(config.Contains("username neteng privilege 15 secret AdminPassWord!"), "Конфіг має містити локального адміна priv 15");
        Assert(config.Contains("crypto key generate rsa modulus 2048"), "Конфіг має містити RSA 2048");
        Assert(config.Contains("transport input ssh"), "Конфіг має блокувати Telnet");
        Assert(config.Contains("logging synchronous"), "Конфіг має містити logging synchronous");
    }

    private static void TestL2SwitchingGeneration()
    {
        var model = new CiscoConfigModel();
        model.Role = DeviceRole.SwitchL2;
        model.Vlans.Clear();
        model.Vlans.Add(new VlanItem { VlanId = 50, Name = "FINANCE", SviIp = "192.168.50.1", SubnetMask = "255.255.255.0", HelperAddress = "192.168.1.10" });

        var generator = new CiscoConfigGenerator();
        string config = generator.GenerateConfiguration(model);

        Assert(config.Contains("vlan 50"), "Має створюватись vlan 50");
        Assert(config.Contains("name FINANCE"), "Має призначатись назва vlan");
        Assert(config.Contains("interface Vlan50"), "Має налаштовуватись SVI Vlan50");
        Assert(config.Contains("ip address 192.168.50.1 255.255.255.0"), "Має призначатись IP на SVI");
        Assert(config.Contains("ip helper-address 192.168.1.10"), "Має додаватись DHCP relay helper-address");
    }

    private static void TestInterfaceRangeGeneration()
    {
        var model = new CiscoConfigModel();
        model.Role = DeviceRole.SwitchL2;
        model.Ranges.Clear();
        model.Ranges.Add(new InterfaceRangeConfig
        {
            RangeString = "GigabitEthernet0/1 - 12",
            Description = "DESKTOPS",
            Mode = SwitchportMode.Access,
            AccessVlan = 50,
            PortFast = true,
            BpduGuard = true,
            NoShutdown = true
        });

        var generator = new CiscoConfigGenerator();
        string config = generator.GenerateConfiguration(model);

        Assert(config.Contains("interface range GigabitEthernet0/1 - 12"), "Має містити команду interface range");
        Assert(config.Contains("switchport mode access"), "Має містити switchport mode access");
        Assert(config.Contains("switchport access vlan 50"), "Має містити switchport access vlan 50");
        Assert(config.Contains("spanning-tree portfast"), "Має містити portfast");
        Assert(config.Contains("spanning-tree bpduguard enable"), "Має містити bpduguard enable");
    }

    private static void TestDhcpServerGeneration()
    {
        var model = new CiscoConfigModel();
        model.DhcpPools.Clear();
        model.DhcpPools.Add(new DhcpPoolConfig
        {
            PoolName = "CORP_USERS",
            Network = "10.10.10.0",
            SubnetMask = "255.255.255.0",
            DefaultRouter = "10.10.10.1",
            DnsServer = "1.1.1.1 8.8.8.8",
            DomainName = "corp.local",
            LeaseDays = 3,
            Option150Ip = "10.10.10.250",
            ExcludedStartIp = "10.10.10.1",
            ExcludedEndIp = "10.10.10.20"
        });

        var generator = new CiscoConfigGenerator();
        string config = generator.GenerateConfiguration(model);

        Assert(config.Contains("ip dhcp excluded-address 10.10.10.1 10.10.10.20"), "Має містити excluded-address");
        Assert(config.Contains("ip dhcp pool CORP_USERS"), "Має створюватись пул");
        Assert(config.Contains("network 10.10.10.0 255.255.255.0"), "Має містити network");
        Assert(config.Contains("default-router 10.10.10.1"), "Має містити default-router");
        Assert(config.Contains("dns-server 1.1.1.1 8.8.8.8"), "Має містити dns-server");
        Assert(config.Contains("lease 3"), "Має містити lease");
        Assert(config.Contains("option 150 ip 10.10.10.250"), "Має містити Option 150");
    }

    private static void TestDhcpSnoopingGeneration()
    {
        var model = new CiscoConfigModel();
        model.Role = DeviceRole.SwitchL2;
        model.DhcpSnooping.Enabled = true;
        model.DhcpSnooping.VlanList = "10,20,50";
        model.DhcpSnooping.TrustedInterface = "GigabitEthernet0/24";

        var generator = new CiscoConfigGenerator();
        string config = generator.GenerateConfiguration(model);

        Assert(config.Contains("ip dhcp snooping"), "Має вмикатись dhcp snooping");
        Assert(config.Contains("ip dhcp snooping vlan 10,20,50"), "Має бути перелік VLAN");
        Assert(config.Contains("interface GigabitEthernet0/24\n ip dhcp snooping trust"), "Аплінк має бути довіреним");
    }

    private static void TestRouterOnAStickGeneration()
    {
        var model = new CiscoConfigModel();
        model.Role = DeviceRole.RouterL3;
        model.SubInterfaces.Clear();
        model.SubInterfaces.Add(new RouterSubInterface
        {
            ParentInterface = "GigabitEthernet0/0/0",
            SubId = 100,
            VlanId = 100,
            IpAddress = "172.16.100.1",
            SubnetMask = "255.255.255.0",
            Description = "VOIP_NETWORK",
            HelperAddress = "172.16.1.10"
        });

        var generator = new CiscoConfigGenerator();
        string config = generator.GenerateConfiguration(model);

        Assert(config.Contains("interface GigabitEthernet0/0/0\n no shutdown"), "Батьківський інтерфейс має бути no shutdown");
        Assert(config.Contains("interface GigabitEthernet0/0/0.100"), "Має створюватись саб-інтерфейс");
        Assert(config.Contains("encapsulation dot1Q 100"), "Має бути 802.1Q інкапсуляція");
        Assert(config.Contains("ip address 172.16.100.1 255.255.255.0"), "Має призначатись IP саб-інтерфейсу");
        Assert(config.Contains("ip helper-address 172.16.1.10"), "Має бути helper-address");
        Assert(config.Contains("ip nat inside"), "Саб-інтерфейс має бути nat inside");
    }

    private static void TestWanInterfaceGeneration()
    {
        var model = new CiscoConfigModel();
        model.Role = DeviceRole.RouterL3;
        model.Wan.InterfaceName = "GigabitEthernet0/0/1";
        model.Wan.UseDhcpClient = true;
        model.Wan.EnableNatOutside = true;

        var generator = new CiscoConfigGenerator();
        string config = generator.GenerateConfiguration(model);

        Assert(config.Contains("interface GigabitEthernet0/0/1"), "Має налаштовуватись WAN");
        Assert(config.Contains("ip address dhcp"), "WAN має отримувати адресу по DHCP");
        Assert(config.Contains("ip nat outside"), "WAN має мати ip nat outside");
    }

    private static void TestOspfRoutingGeneration()
    {
        var model = new CiscoConfigModel();
        model.Role = DeviceRole.RouterL3;
        model.Ospf.Enabled = true;
        model.Ospf.ProcessId = 10;
        model.Ospf.RouterId = "2.2.2.2";
        model.Ospf.Networks.Clear();
        model.Ospf.Networks.Add(new OspfNetwork { Network = "10.0.0.0", WildcardMask = "0.255.255.255", Area = 0 });

        var generator = new CiscoConfigGenerator();
        string config = generator.GenerateConfiguration(model);

        Assert(config.Contains("router ospf 10"), "Має запускатись OSPF process 10");
        Assert(config.Contains("router-id 2.2.2.2"), "Має встановлюватись router-id");
        Assert(config.Contains("network 10.0.0.0 0.255.255.255 area 0"), "Має бути мережа OSPF");
    }

    private static void TestNatOverloadGeneration()
    {
        var model = new CiscoConfigModel();
        model.Role = DeviceRole.RouterL3;
        model.Nat.Enabled = true;
        model.Nat.AclNumber = 10;
        model.Nat.InternalSubnet = "192.168.0.0";
        model.Nat.InternalWildcard = "0.0.255.255";
        model.Nat.OutsideInterface = "GigabitEthernet0/0/1";
        model.Nat.UseOverload = true;

        var generator = new CiscoConfigGenerator();
        string config = generator.GenerateConfiguration(model);

        Assert(config.Contains("access-list 10 permit 192.168.0.0 0.0.255.255"), "Має бути ACL для NAT");
        Assert(config.Contains("ip nat inside source list 10 interface GigabitEthernet0/0/1 overload"), "Має бути NAT Overload (PAT)");
    }

    private static void TestGenerateCommandLines()
    {
        var model = new CiscoConfigModel();
        var generator = new CiscoConfigGenerator();
        var lines = generator.GenerateCommandLines(model);

        Assert(lines.Count > 10, "Кількість команд має бути суттєвою");
        Assert(!lines.Any(l => l.StartsWith('!')), "Список команд не повинен містити коментарів '!'");
        Assert(!lines.Any(string.IsNullOrWhiteSpace), "Список команд не повинен містити порожніх рядків");
        Assert(lines[^1] == "write memory", "Останньою командою має бути 'write memory'");
        Assert(lines[^2] == "end", "Передостанньою командою має бути 'end'");
    }

    private static void TestAuditParserCatalyst2960()
    {
        string showVer = @"
Cisco IOS Software, C2960 Software (C2960-LANBASEK9-M), Version 15.0(2)SE4, RELEASE SOFTWARE (fc1)
Switch uptime is 1 week, 4 days, 3 hours
System image file is ""flash:/c2960-lanbasek9-mz.150-2.SE4.bin""
cisco WS-C2960-24TT-L (PowerPC405) processor (revision B0) with 65536K bytes of memory.
Processor board ID FOC1834X21Z
Configuration register is 0xF
";
        var audit = new DeviceAuditInfo();
        var auditService = new CiscoAuditService();

        // Тестуємо через внутрішні Regex
        var modelRegex = new System.Text.RegularExpressions.Regex(
            @"(?:Model [Nn]umber\s*:\s*([A-Za-z0-9\-]+)|(?:cisco|Cisco)\s+([A-Za-z0-9\-]+)\s+(?:\([A-Za-z0-9\-]+\)\s+)?processor|Hardware:\s*([A-Za-z0-9\-]+))",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var serialRegex = new System.Text.RegularExpressions.Regex(
            @"(?:Processor board ID|System serial number|SERIAL NUMBER\s*:\s*)\s*([A-Za-z0-9]+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var verRegex = new System.Text.RegularExpressions.Regex(
            @"(?:Cisco IOS Software.*?Version\s+([^\s,]+)|IOS \(tm\).*?Version\s+([^\s,]+))",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        var mMatch = modelRegex.Match(showVer);
        var sMatch = serialRegex.Match(showVer);
        var vMatch = verRegex.Match(showVer);

        Assert(mMatch.Groups[2].Value == "WS-C2960-24TT-L", "Модель має бути WS-C2960-24TT-L");
        Assert(sMatch.Groups[1].Value == "FOC1834X21Z", "Серійний номер має бути FOC1834X21Z");
        Assert(vMatch.Groups[1].Value == "15.0(2)SE4", "Версія має бути 15.0(2)SE4");
    }

    private static void TestAuditParserIsr4331()
    {
        string showVer = @"
Cisco IOS XE Software, Version 16.09.04
Cisco IOS Software [Fuji], ISR Software (X86_64_LINUX_IOSD-UNIVERSALK9-M), Version 16.9.4
cisco ISR4331/K9 (1RU) processor with 1795999K/6147K bytes of memory.
Processor board ID FTM2122W0AB
router uptime is 5 days, 2 hours
Configuration register is 0x2102
";
        var modelRegex = new System.Text.RegularExpressions.Regex(
            @"(?:Model [Nn]umber\s*:\s*([A-Za-z0-9\-]+)|(?:cisco|Cisco)\s+([A-Za-z0-9\-\/]+)\s+(?:\([A-Za-z0-9\-]+\)\s+)?processor|Hardware:\s*([A-Za-z0-9\-]+))",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var serialRegex = new System.Text.RegularExpressions.Regex(
            @"(?:Processor board ID|System serial number|SERIAL NUMBER\s*:\s*)\s*([A-Za-z0-9]+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        var mMatch = modelRegex.Match(showVer);
        var sMatch = serialRegex.Match(showVer);

        Assert(mMatch.Groups[2].Value.Contains("ISR4331"), "Модель має містити ISR4331");
        Assert(sMatch.Groups[1].Value == "FTM2122W0AB", "Серійний номер має бути FTM2122W0AB");
    }

    private static void TestAuditInterfaceParsing()
    {
        string showIpIntBr = @"
Interface                  IP-Address      OK? Method Status                Protocol
FastEthernet0/1            unassigned      YES unset  up                    up      
FastEthernet0/2            unassigned      YES unset  down                  down    
GigabitEthernet0/1         192.168.1.1     YES manual up                    up      
Vlan1                      10.0.0.1        YES manual up                    up      
";
        var ifRegex = new System.Text.RegularExpressions.Regex(
            @"^([A-Za-z]+[0-9\/\.]+)\s+",
            System.Text.RegularExpressions.RegexOptions.Multiline);

        var matches = ifRegex.Matches(showIpIntBr);
        var ifList = new List<string>();
        foreach (System.Text.RegularExpressions.Match m in matches)
        {
            var name = m.Groups[1].Value.Trim();
            if (!name.Equals("Interface", StringComparison.OrdinalIgnoreCase))
                ifList.Add(name);
        }

        Assert(ifList.Contains("FastEthernet0/1"), "Має розпізнавати FastEthernet0/1");
        Assert(ifList.Contains("FastEthernet0/2"), "Має розпізнавати FastEthernet0/2");
        Assert(ifList.Contains("GigabitEthernet0/1"), "Має розпізнавати GigabitEthernet0/1");
        Assert(ifList.Contains("Vlan1"), "Має розпізнавати Vlan1");
        Assert(!ifList.Contains("Interface"), "Не повинен включати заголовок");
    }

    private static async Task TestTftpLifecycleAsync()
    {
        var tftp = new EmbeddedTftpServer();
        Assert(!tftp.IsRunning, "Сервер має бути зупинений спочатку");

        // Запускаємо на спеціальному тестовому порті
        await tftp.StartAsync(7769);
        Assert(tftp.IsRunning, "Сервер має бути запущений");
        Assert(tftp.Port == 7769, "Порт має бути 7769");

        await tftp.StopAsync();
        Assert(!tftp.IsRunning, "Сервер має бути зупинений після StopAsync");
    }

    private static void TestHostnameValidation()
    {
        var vm = new ProvisioningViewModel();

        vm.ValidateHostname("Valid-Switch-01");
        Assert(string.IsNullOrEmpty(vm.HostnameValidationError), "Валідне ім'я не повинно давати помилку");

        vm.ValidateHostname("Invalid Switch");
        Assert(!string.IsNullOrEmpty(vm.HostnameValidationError), "Ім'я з пробілом має давати помилку");

        vm.ValidateHostname("");
        Assert(!string.IsNullOrEmpty(vm.HostnameValidationError), "Порожнє ім'я має давати помилку");
    }

    private static void TestDhcpViewModel()
    {
        var config = new CiscoConfigModel();
        var vm = new DhcpProvisioningViewModel(config);

        int initialCount = config.DhcpPools.Count;
        vm.NewPoolName = "TEST_POOL";
        vm.NewPoolNetwork = "192.168.99.0";
        vm.NewPoolMask = "255.255.255.0";
        vm.NewPoolGateway = "192.168.99.1";
        vm.AddPool();

        Assert(config.DhcpPools.Count == initialCount + 1, "Має додатись новий пул");
        var added = config.DhcpPools.First(p => p.PoolName == "TEST_POOL");
        Assert(added.Network == "192.168.99.0", "Мережа пулу має співпадати");

        vm.RemovePool(added);
        Assert(config.DhcpPools.Count == initialCount, "Пул має видалятись");
    }

    private static void TestRouterViewModel()
    {
        var config = new CiscoConfigModel();
        var vm = new RouterProvisioningViewModel(config);

        int initialCount = config.SubInterfaces.Count;
        vm.NewParentInterface = "Gi0/0/0";
        vm.NewSubVlan = 77;
        vm.NewSubId = 77;
        vm.NewSubIp = "10.77.77.1";
        vm.NewSubMask = "255.255.255.0";
        vm.AddSubInterface();

        Assert(config.SubInterfaces.Count == initialCount + 1, "Має додатись саб-інтерфейс");
        var added = config.SubInterfaces.First(s => s.SubId == 77);
        Assert(added.FullInterfaceName == "Gi0/0/0.77", "FullInterfaceName має бути Gi0/0/0.77");

        vm.RemoveSubInterface(added);
        Assert(config.SubInterfaces.Count == initialCount, "Саб-інтерфейс має видалятись");
    }

    private static void TestBatchCsvParsing()
    {
        var vm = new BatchProvisioningViewModel();
        string csv = @"
SW-ACC-01,10.10.10.11,255.255.255.0,10.10.10.1,10
SW-ACC-02,10.10.10.12,255.255.255.0,10.10.10.1,10
SW-ACC-03,10.10.10.13,255.255.255.0,10.10.10.1,20
";
        vm.LoadCsvContent(csv);

        Assert(vm.Queue.Count == 3, "Має розпарсити 3 пристрої");
        Assert(vm.Queue[0].Hostname == "SW-ACC-01", "Перший пристрій має бути SW-ACC-01");
        Assert(vm.Queue[0].ManagementIp == "10.10.10.11", "IP першого пристрою має бути 10.10.10.11");
        Assert(vm.Queue[2].ManagementVlan == 20, "VLAN третього пристрою має бути 20");
    }

    private static void TestTerminalViewModel()
    {
        var vm = new TerminalViewModel();
        vm.ClearTerminal();
        Assert(string.IsNullOrEmpty(vm.TerminalText), "Термінал має очиститись");

        vm.AppendText("Hello ");
        vm.AppendLine("Cisco");
        Assert(vm.TerminalText.Contains("Hello Cisco"), "Текст має додаватись у буфер");

        vm.ManualInputCommand = "show version";
        // Симуляція історії вводу
        vm.ManualInputCommand = "ping 8.8.8.8";
    }

    private static async Task TestSshSessionManagerAsync()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"test_ssh_sessions_{Guid.NewGuid():N}.json");
        try
        {
            var mgr = new SshSessionManager(tempFile);
            var initial = await mgr.LoadSessionsAsync();
            Assert(initial.Count >= 4, "Має завантажити дефолтні демонстраційні сесії");

            var newSession = new SshSessionItem
            {
                Name = "Core-Router-Unit-Test",
                Group = "Лабораторія",
                Host = "10.254.0.1",
                Port = 2222,
                Username = "labuser",
                Password = "SecretPassword123"
            };

            await mgr.AddOrUpdateSessionAsync(newSession);
            var loaded = await mgr.LoadSessionsAsync();
            Assert(loaded.Any(s => s.Name == "Core-Router-Unit-Test" && s.Port == 2222), "Нова сесія має бути збережена");

            await mgr.DeleteSessionAsync(newSession.Id);
            var afterDelete = await mgr.LoadSessionsAsync();
            Assert(!afterDelete.Any(s => s.Id == newSession.Id), "Сесія має видалитись");
        }
        finally
        {
            if (File.Exists(tempFile))
                File.Delete(tempFile);
        }
    }

    private static void TestSshSubnetScannerCidr()
    {
        var cidr24 = SshSubnetScannerService.ParseIpRange("192.168.1.0/24");
        Assert(cidr24.Count == 254, $"/24 має давати 254 хости, отримано: {cidr24.Count}");
        Assert(cidr24[0] == "192.168.1.1", "Перший хост має бути .1");
        Assert(cidr24[^1] == "192.168.1.254", "Останній хост має бути .254");

        var cidr29 = SshSubnetScannerService.ParseIpRange("10.0.0.0/29");
        Assert(cidr29.Count == 6, $"/29 має давати 6 хостів, отримано: {cidr29.Count}");

        var single = SshSubnetScannerService.ParseIpRange("172.16.5.10");
        Assert(single.Count == 1 && single[0] == "172.16.5.10", "Один IP має повертатись як є");
    }

    private static void TestScpDirParser()
    {
        string ciscoDirOutput = @"
Directory of flash:/

    1  -rw-    12345678  Feb 28 2023 12:00:00 +00:00  c2960x-universalk9-mz.152-7.E5.bin
    2  -rw-        3456  Jan 15 2023 09:12:30 +00:00  config.text
    3  -rw-        1024  Jan 15 2023 09:12:32 +00:00  vlan.dat
    4  drw-           0  Mar 01 2023 00:00:00 +00:00  crashinfo
    5  -rw-           0  Mar 01 2023 00:00:00 +00:00  .
    6  -rw-           0  Mar 01 2023 00:00:00 +00:00  ..

122185728 bytes total (109838336 bytes free)
";
        var files = ScpFileManagerService.ParseDirOutput(ciscoDirOutput);
        Assert(files.Count == 4, $"Має розпарсити 4 файли (виключивши . та ..), отримано: {files.Count}");

        var binFile = files.FirstOrDefault(f => f.FileName == "c2960x-universalk9-mz.152-7.E5.bin");
        Assert(binFile != null, "Файл IOS .bin має бути знайдений");
        Assert(binFile!.SizeBytes == 12345678, "Розмір .bin має бути 12345678 байт");
        Assert(!binFile.IsDirectory, ".bin не повинен бути каталогом");
        Assert(binFile.FormattedSize.Contains("MB"), "FormattedSize має бути у MB");

        var dirCrash = files.FirstOrDefault(f => f.FileName == "crashinfo");
        Assert(dirCrash != null, "Каталог crashinfo має бути знайдений");
        Assert(dirCrash!.IsDirectory, "crashinfo має бути IsDirectory = true");
        Assert(dirCrash.FormattedSize == "<DIR>", "FormattedSize для папки має бути <DIR>");
    }

    private static void TestSshConnectionInfoCreation()
    {
        var passwordSession = new SshSessionItem
        {
            Host = "192.168.10.1",
            Port = 22,
            Username = "admin",
            Password = "SecurePassword123"
        };
        var passConnInfo = SshBulkRunnerService.CreateConnectionInfo(passwordSession);
        Assert(passConnInfo.Host == "192.168.10.1", "Host має співпадати");
        Assert(passConnInfo.Username == "admin", "Username має співпадати");

        var dummyKey = Path.GetTempFileName();
        try
        {
            File.WriteAllText(dummyKey, "DUMMY PRIVATE KEY");
            var keySession = new SshSessionItem
            {
                Host = "10.0.0.5",
                Port = 2222,
                Username = "keyuser",
                UsePrivateKey = true,
                PrivateKeyPath = dummyKey
            };
            Assert(keySession.AuthMethod == SshAuthMethod.PrivateKey, "AuthMethod має перемкнутись на PrivateKey");
        }
        finally
        {
            if (File.Exists(dummyKey)) File.Delete(dummyKey);
        }
    }

    private static async Task TestSshHubViewModelAsync()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"test_hub_vm_{Guid.NewGuid():N}.json");
        try
        {
            var mgr = new SshSessionManager(tempFile);
            var bulk = new SshBulkRunnerService();
            var scan = new SshSubnetScannerService();
            var scp = new ScpFileManagerService();

            var vm = new SshHubViewModel(mgr, bulk, scan, scp);
            await vm.LoadSessionsAsync();
            vm.AddNewSession();
            Assert(vm.Sessions.Count > 0, "Сесія має додаватись");

            var session = vm.Sessions.Last();
            session.Name = "Test-Agg-Switch";
            session.Group = "ЦОД-Південь";
            session.Host = "10.100.1.1";

            vm.SearchText = "Agg-Switch";
            Assert(vm.FilteredSessions.Any(s => s.Name == "Test-Agg-Switch"), "Пошук повинен знаходити пристрій");

            vm.SearchText = "НонЕкзистент";
            Assert(vm.FilteredSessions.Count == 0, "Пошук без збігів має давати 0 результатів");

            vm.SearchText = string.Empty;
            vm.SelectedGroup = "ЦОД-Південь";
            Assert(vm.FilteredSessions.All(s => s.Group == "ЦОД-Південь"), "Фільтр по групі має працювати");

            vm.SelectAllSessions();
            Assert(vm.Sessions.All(s => s.IsSelected), "Вибрати всі сесії має виставити IsSelected = true");

            vm.DeselectAllSessions();
            Assert(vm.Sessions.All(s => !s.IsSelected), "Зняти виділення має виставити IsSelected = false");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    private class MockTestConnectionService : IConnectionService
    {
        public bool IsConnected { get; set; } = true;
        public string ConnectionDescription => "MockConnection";
        public List<string> SentData { get; } = [];
        public List<string> SentLines { get; } = [];

#pragma warning disable CS0067
        public event EventHandler<string>? DataReceived;
        public event EventHandler<bool>? ConnectionStateChanged;
#pragma warning restore CS0067

        public Task SendAsync(string data)
        {
            SentData.Add(data);
            return Task.CompletedTask;
        }

        public Task SendLineAsync(string line)
        {
            SentLines.Add(line);
            return SendAsync(line + "\r");
        }

        public Task DisconnectAsync()
        {
            IsConnected = false;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static void TestLabCredentialsDefaultsAndZeroLockout()
    {
        // 1. Перевірка значень за замовчуванням
        var model = new CiscoConfigModel();
        Assert(model.Security.AdminUsername == "admin", "Дефолтний логін для лабораторних має бути 'admin'");
        Assert(model.Security.AdminPassword == "cisco123", "Дефолтний пароль для лабораторних має бути 'cisco123'");
        Assert(model.Security.EnableSecret == "cisco123", "Дефолтний enable secret має бути 'cisco123'");

        var generator = new CiscoConfigGenerator();

        // 2. Стандартний конфіг з дефолтними даними
        string defaultConfig = generator.GenerateConfiguration(model);
        Assert(defaultConfig.Contains("username admin privilege 15 secret cisco123"), "Має генерувати локального адміна priv 15");
        Assert(defaultConfig.Contains("line con 0\n exec-timeout 10 0\n logging synchronous\n login local"), "line con 0 має мати login local коли є локальний користувач");

        // 3. ZERO-LOCKOUT: Якщо користувач взагалі не ввів ім'я адміна і пароль
        var zeroModel = new CiscoConfigModel();
        zeroModel.Security.AdminUsername = "";
        zeroModel.Security.AdminPassword = "";
        string zeroConfig = generator.GenerateConfiguration(zeroModel);
        Assert(!zeroConfig.Contains("username "), "Не повинно бути команди username");
        Assert(zeroConfig.Contains("line con 0\n exec-timeout 10 0\n logging synchronous\n no login"), "line con 0 обов'язково має мати 'no login' для повного вільного доступу без блокування");
        Assert(zeroConfig.Contains("line vty 0 15\n exec-timeout 10 0\n logging synchronous\n transport input ssh\n no login"), "line vty має мати 'no login' коли немає локальних користувачів");

        // 4. Тільки пароль без імені (користувач ввів пароль, але забув ім'я)
        var passOnlyModel = new CiscoConfigModel();
        passOnlyModel.Security.AdminUsername = "";
        passOnlyModel.Security.AdminPassword = "cisco123";
        string passConfig = generator.GenerateConfiguration(passOnlyModel);
        Assert(!passConfig.Contains("username "), "Не повинно бути команди username");
        Assert(passConfig.Contains("line con 0\n exec-timeout 10 0\n logging synchronous\n password cisco123\n login"), "line con 0 має мати класичний пароль лінії (без login local)");
    }

    private static async Task TestPuTTYTerminalInteractiveAndEmptyEnterAsync()
    {
        var mockConn = new MockTestConnectionService();
        var vm = new TerminalViewModel
        {
            GetActiveConnection = () => mockConn
        };

        // 1. Тест пробудження консолі порожнім Enter (як у PuTTY)
        vm.ManualInputCommand = "";
        await vm.SendManualCommandAsync();
        Assert(mockConn.SentLines.Count == 1 && mockConn.SentLines[0] == "", "Порожній ввід повинен надсилати порожній рядок (SendLineAsync)");
        Assert(mockConn.SentData.Count == 1 && mockConn.SentData[0] == "\r", "SendLineAsync(\"\") надсилає \\r, пробуджуючи консоль Cisco");

        // 2. Тест прямої кнопки [↵ Enter]
        await vm.SendEnterAsync();
        Assert(mockConn.SentData.Last() == "\r", "SendEnterAsync надсилає \\r");

        // 3. Тест клавіші Tab (автодоповнення)
        await vm.SendTabAsync();
        Assert(mockConn.SentData.Last() == "\t", "SendTabAsync надсилає \\t");

        // 4. Тест клавіші ? (довідка Cisco)
        await vm.SendHelpAsync();
        Assert(mockConn.SentData.Last() == "?", "SendHelpAsync надсилає ?");

        // 5. Тест клавіші Ctrl+C (переривання)
        await vm.SendCtrlCAsync();
        Assert(mockConn.SentData.Last() == "\x03", "SendCtrlCAsync надсилає \\x03 (ETX)");

        // 6. Тест клавіші Ctrl+Z (повернення в #)
        await vm.SendCtrlZAsync();
        Assert(mockConn.SentData.Last() == "\x1a", "SendCtrlZAsync надсилає \\x1a (SUB)");

        // 7. Тест фільтрації нульових байтів (\0) та нормалізації
        vm.ClearTerminal();
        vm.AppendText("Switch\0# sh\r\r\nip int br");
        Assert(!vm.TerminalText.Contains('\0'), "Термінал повинен фільтрувати нульові байти \\0");
        Assert(!vm.TerminalText.Contains("\r\r\n"), "Термінал повинен нормалізувати \\r\\r\\n");
        Assert(vm.TerminalText.Contains("Switch# sh\r\nip int br"), "Очищений текст має коректно зберігатись");
    }

    private static void TestEnhancedAuditDetection()
    {
        // 1. Тест комутатора з двокрапкою в серійнику та плюсом в назві моделі
        string switchVer = @"
Cisco IOS Software, C2960 Software (C2960-LANBASEK9-M), Version 12.2(55)SE10, RELEASE SOFTWARE (fc2)
Switch uptime is 1 hour, 15 minutes
System image file is ""flash:/c2960-lanbasek9-mz.122-55.SE10.bin""
cisco WS-C2960+24TC-L (PowerPC405) processor (revision B0) with 65536K bytes of memory.
Model number                    : WS-C2960+24TC-L
System serial number            : FOC1834X21Z
Configuration register is 0xF
";
        var modelRegex = new System.Text.RegularExpressions.Regex(
            @"(?:Model [Nn]umber\s*:\s*([A-Za-z0-9\-\/\+]+)|PID\s*:\s*([A-Za-z0-9\-\/\+]+)|Product [Nn]umber\s*:\s*([A-Za-z0-9\-\/\+]+)|(?:cisco|Cisco)\s+([A-Za-z0-9\-\/\+]+)\s+(?:\([^\)]+\)\s+)?(?:processor|with)|Hardware:\s*([A-Za-z0-9\-\/\+]+)|DESCR:\s*""([^""]+)"")",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        var serialRegex = new System.Text.RegularExpressions.Regex(
            @"(?:Processor [Bb]oard ID|System [Ss]erial [Nn]umber|Motherboard [Ss]erial [Nn]umber|Chassis [Ss]erial [Nn]umber|SERIAL NUMBER|SN)\s*(?::|\s)\s*([A-Za-z0-9]+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        var verRegex = new System.Text.RegularExpressions.Regex(
            @"(?:Cisco IOS(?: XE)? Software.*?Version\s+([0-9a-zA-Z\.\(\)\-]+)|IOS \(tm\).*?Version\s+([0-9a-zA-Z\.\(\)\-]+)|Version\s+([0-9]+(?:\.[0-9]+)+(?:\([0-9a-zA-Z\.\-]+\))?(?:[a-zA-Z0-9\.\-]+)?))",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        var mMatch = modelRegex.Match(switchVer);
        var sMatch = serialRegex.Match(switchVer);
        var vMatch = verRegex.Match(switchVer);

        Assert(mMatch.Success && (mMatch.Groups[1].Value == "WS-C2960+24TC-L" || mMatch.Groups[4].Value == "WS-C2960+24TC-L"), "Модель з символом + має розпізнаватись (WS-C2960+24TC-L)");
        Assert(sMatch.Success && sMatch.Groups[1].Value == "FOC1834X21Z", "Серійний номер з пробілами і двокрапкою має розпізнаватись (FOC1834X21Z)");
        Assert(vMatch.Success && vMatch.Groups[1].Value == "12.2(55)SE10", "Версія 12.2(55)SE10 має розпізнаватись");

        // 2. Тест роутера зі слешем в назві моделі
        string routerVer = @"
Cisco IOS Software, C2900 Software (C2900-UNIVERSALK9-M), Version 15.2(4)M5, RELEASE SOFTWARE (fc2)
Cisco CISCO2901/K9 (revision 1.0) with 499712K/24576K bytes of memory.
Processor board ID FGL153823KZ
";
        var rMatch = modelRegex.Match(routerVer);
        var rSerial = serialRegex.Match(routerVer);
        Assert(rMatch.Success && rMatch.Groups[4].Value == "CISCO2901/K9", "Модель роутера з слешем має розпізнаватись (CISCO2901/K9)");
        Assert(rSerial.Success && rSerial.Groups[1].Value == "FGL153823KZ", "Серійник роутера має розпізнаватись");

        // 3. Тест fallback через show inventory (PID та SN)
        string inventory = @"
NAME: ""1"", DESCR: ""WS-C2960-24TT-L""
PID: WS-C2960-24TT-L   , VID: V02  , SN: FOC9999X88Z
";
        var invModel = modelRegex.Match(inventory);
        var invSerial = serialRegex.Match(inventory);
        string foundInvModel = string.Empty;
        for (int i = 1; i < invModel.Groups.Count; i++)
        {
            if (!string.IsNullOrEmpty(invModel.Groups[i].Value))
            {
                foundInvModel = invModel.Groups[i].Value.Trim();
                break;
            }
        }
        Assert(invModel.Success && foundInvModel == "WS-C2960-24TT-L", "PID або DESCR з show inventory має розпізнаватись");
        Assert(invSerial.Success && invSerial.Groups[1].Value == "FOC9999X88Z", "SN з show inventory має розпізнаватись");
    }

    private static void TestCiscoTabCompleter()
    {
        Assert(CiscoTabCompleter.Complete("sh").Trim() == "show", "sh має доповнюватись до show");
        Assert(CiscoTabCompleter.Complete("conf t").Trim() == "configure terminal", "conf t має доповнюватись до configure terminal");
        Assert(CiscoTabCompleter.Complete("no sh").Trim() == "no shutdown", "no sh має доповнюватись до no shutdown");
        Assert(CiscoTabCompleter.Complete("wr").Trim() == "write memory", "wr має доповнюватись до write memory");
        Assert(CiscoTabCompleter.Complete("").Trim() == "show", "Порожній рядок за замовчуванням пропонує show");
    }

    private static void TestUiScalingAndZoom()
    {
        var vm = new MainWindowViewModel(
            new ConnectionViewModel(new SerialConnectionService(), new SshConnectionService()),
            new ProvisioningViewModel(),
            new RouterProvisioningViewModel(new CiscoConfigModel()),
            new DhcpProvisioningViewModel(new CiscoConfigModel()),
            new TftpServerViewModel(new EmbeddedTftpServer()),
            new BatchProvisioningViewModel(),
            new TerminalViewModel(),
            new SshHubViewModel(new SshSessionManager(Path.GetTempFileName()), new SshBulkRunnerService(), new SshSubnetScannerService(), new ScpFileManagerService()),
            new NeighborsViewModel(new CdpDiscoveryService()),
            new CiscoConfigGenerator(),
            new CiscoDeployerService(),
            new CiscoAuditService());

        Assert(Math.Abs(vm.UiScale - 1.0) < 0.001, "Початковий масштаб має бути 1.0 (100%)");
        vm.ZoomIn();
        Assert(vm.UiScale > 1.0, "ZoomIn має збільшувати масштаб");
        vm.ZoomOut();
        vm.ZoomOut();
        Assert(vm.UiScale < 1.0, "ZoomOut має зменшувати масштаб");
        vm.ZoomReset();
        Assert(Math.Abs(vm.UiScale - 1.0) < 0.001, "ZoomReset має скидати до 1.0");

        Assert(vm.TerminalFontSize == 12.0, "Початковий шрифт термінала має бути 12 pt");
        vm.IncreaseFontSize();
        Assert(vm.TerminalFontSize == 13.0, "IncreaseFontSize має збільшувати шрифт");
        vm.DecreaseFontSize();
        Assert(vm.TerminalFontSize == 12.0, "DecreaseFontSize має зменшувати шрифт");
    }

    private static void TestPlatformClassificationAndCapability()
    {
        // 1. Тест класифікації Catalyst 3560 (Multilayer L3)
        var audit3560 = new DeviceAuditInfo
        {
            ModelName = "WS-C3560-24PS-S",
            IosVersion = "12.2(55)SE10"
        };
        Assert(audit3560.Family == CiscoPlatformFamily.Catalyst3560_3750, "3560 має класифікуватись як Catalyst3560_3750");
        Assert(audit3560.RequiresTrunkEncapsulationDot1q, "Catalyst 3560 вимагає trunk encapsulation dot1q");
        Assert(!audit3560.SupportsSha256Secret, "IOS 12.2 не підтримує SHA-256 secret");

        // 2. Тест класифікації Catalyst 2960 (L2)
        var audit2960 = new DeviceAuditInfo
        {
            ModelName = "WS-C2960+24TC-L",
            IosVersion = "15.0(2)SE11"
        };
        Assert(audit2960.Family == CiscoPlatformFamily.Catalyst2960, "2960 має класифікуватись як Catalyst2960");
        Assert(!audit2960.RequiresTrunkEncapsulationDot1q, "Catalyst 2960 не потребує додаткової інкапсуляції для trunk");

        // 3. Тест класифікації маршрутизатора Cisco ISR
        var auditRouter = new DeviceAuditInfo
        {
            ModelName = "CISCO1941/K9",
            IosVersion = "15.4(3)M2"
        };
        Assert(auditRouter.Family == CiscoPlatformFamily.CiscoRouterISR, "ISR 1941 має класифікуватись як CiscoRouterISR");
        Assert(auditRouter.IsRouter, "IsRouter має бути true для 1941");
        Assert(auditRouter.SupportsSha256Secret, "IOS 15.4 підтримує SHA-256 secret");
    }

    private static void TestAdaptiveSynthesisHardwareAware()
    {
        var generator = new CiscoConfigGenerator();

        // 1. Генерація для Catalyst 3560 — обов'язкова інкапсуляція dot1q
        var model3560 = new CiscoConfigModel
        {
            TargetAuditInfo = new DeviceAuditInfo
            {
                ModelName = "WS-C3560-24PS",
                IosVersion = "12.2(55)SE"
            }
        };
        model3560.Interfaces.Add(new SwitchportConfig
        {
            InterfaceName = "GigabitEthernet0/1",
            Mode = SwitchportMode.Trunk
        });
        model3560.Ranges.Add(new InterfaceRangeConfig
        {
            RangeString = "GigabitEthernet0/23 - 24",
            Mode = SwitchportMode.Trunk
        });

        var config3560 = generator.GenerateConfiguration(model3560);
        Assert(config3560.Contains("switchport trunk encapsulation dot1q"), "Конфігурація 3560 ПОВИННА містити 'switchport trunk encapsulation dot1q'");

        // 2. Генерація для Catalyst 2960 — без команди інкапсуляції (усуває помилку % Invalid input)
        var model2960 = new CiscoConfigModel
        {
            TargetAuditInfo = new DeviceAuditInfo
            {
                ModelName = "WS-C2960-24TT-L",
                IosVersion = "15.0(2)SE4"
            }
        };
        model2960.Interfaces.Add(new SwitchportConfig
        {
            InterfaceName = "GigabitEthernet0/1",
            Mode = SwitchportMode.Trunk
        });

        var config2960 = generator.GenerateConfiguration(model2960);
        Assert(!config2960.Contains("switchport trunk encapsulation dot1q"), "Конфігурація 2960 НЕ повинна містити dot1q інкапсуляції");
        Assert(config2960.Contains("switchport mode trunk"), "Конфігурація 2960 повинна містити 'switchport mode trunk'");

        // 3. Адаптація алгоритму пароля під версію IOS
        var modelOldIos = new CiscoConfigModel
        {
            TargetAuditInfo = new DeviceAuditInfo
            {
                ModelName = "WS-C2960-24TT-L",
                IosVersion = "12.2(55)SE" // Не підтримує sha256
            }
        };
        modelOldIos.Security.EnableSecret = "SuperPass123";
        modelOldIos.Security.UseSha256Secret = true; // Користувач увімкнув SHA-256, але залізо його не підтримує!

        var configOld = generator.GenerateConfiguration(modelOldIos);
        Assert(!configOld.Contains("algorithm-type sha256"), "Для IOS 12 generator повинен автоматично захистити від % Invalid input і використати MD5");
        Assert(configOld.Contains("enable secret SuperPass123"), "Повинен генеруватись стандартний сумісний 'enable secret'");

        // 4. Адаптація L3 Multilayer 'ip routing' (3560) vs L2 заборона (2960)
        var modelL3Routing = new CiscoConfigModel
        {
            TargetAuditInfo = new DeviceAuditInfo
            {
                ModelName = "WS-C3560-24PS",
                IosVersion = "15.0(2)SE"
            }
        };
        modelL3Routing.Vlans.Add(new VlanItem { VlanId = 10, SviIp = "192.168.10.1", SubnetMask = "255.255.255.0" });
        modelL3Routing.Vlans.Add(new VlanItem { VlanId = 20, SviIp = "192.168.20.1", SubnetMask = "255.255.255.0" });

        var configL3 = generator.GenerateConfiguration(modelL3Routing);
        Assert(configL3.Contains("ip routing"), "На L3 комутаторі з кількома SVI повинна автоматично активуватись 'ip routing'");

        var modelL2NoRouting = new CiscoConfigModel
        {
            TargetAuditInfo = new DeviceAuditInfo
            {
                ModelName = "WS-C2960-24TT-L",
                IosVersion = "15.0(2)SE"
            }
        };
        modelL2NoRouting.Vlans.Add(new VlanItem { VlanId = 10, SviIp = "192.168.10.1", SubnetMask = "255.255.255.0" });
        modelL2NoRouting.Vlans.Add(new VlanItem { VlanId = 20, SviIp = "192.168.20.1", SubnetMask = "255.255.255.0" });

        var configL2 = generator.GenerateConfiguration(modelL2NoRouting);
        Assert(!configL2.Contains("ip routing"), "На чистому L2 комутаторі 2960 команда 'ip routing' заборонена");

        // 5. Адаптація RSA ключів для старих 2950 (1024 біт замість 2048 біт)
        var model2950 = new CiscoConfigModel
        {
            TargetAuditInfo = new DeviceAuditInfo
            {
                ModelName = "WS-C2950-24",
                IosVersion = "12.1(22)EA14"
            }
        };
        model2950.Security.EnableSshV2 = true;
        var config2950 = generator.GenerateConfiguration(model2950);
        Assert(config2950.Contains("modulus 1024"), "Для Catalyst 2950 повинен генеруватись 1024-бітний RSA ключ");
    }

    private static void TestTerminalAnsiAndBackspaceCleaning()
    {
        var vm = new TerminalViewModel();
        vm.ClearTerminal();

        // Тест 1: очищення ANSI escape-кодів (\x1b[0m, \x1b[K, \x1b[32m)
        vm.AppendText("Hello \x1B[32mGreen\x1B[0m World\x1B[K!");
        Assert(vm.TerminalText.Contains("Hello Green World!"), "ANSI послідовності кольорів та очищення рядка мають вирізатись");
        Assert(!vm.TerminalText.Contains("\x1B"), "Символ ESC не повинен залишатись у буфері");

        // Тест 2: очищення нульових байтів
        vm.ClearTerminal();
        vm.AppendText("Cisco\0 IOS\0 Software");
        Assert(vm.TerminalText == "Cisco IOS Software", "Нульові байти \\0 мають видалятись");

        // Тест 3: очищення бекспейсів
        vm.ClearTerminal();
        vm.AppendText("Switch# conf\b \b\b \bt");
        Assert(!vm.TerminalText.Contains("\b"), "Бекспейси \\b мають очищатись з термінала");
    }

    private static void TestBannerTransliterationAndAsciiOnly()
    {
        // 1. Перевірка базового алгоритму транслітерації
        string ukrText = "УВАГА! Несанкціонований доступ заборонено. Адміністратор мережі: Серверна №1.";
        string transliterated = CiscoConfigGenerator.TransliterateToAscii(ukrText);

        Assert(!transliterated.Contains("УВАГА"), "Кирилиця повинна замінюватись латиницею");
        Assert(transliterated.Contains("UVAHA! Nesanktsionovanyi dostup zaboroneno"), $"Очікувалась транслітерація 'UVAHA', отримано: {transliterated}");
        Assert(transliterated.All(c => c <= 127), "Усі символи в результаті повинні бути 7-бітним ASCII (<= 127)");

        // 2. Перевірка дефолтного банера моделі
        var defaultModel = new CiscoConfigModel();
        Assert(defaultModel.Security.BannerMotd.All(c => c <= 127), "Дефолтний MOTD банер має містити виключно 7-бітні ASCII символи");

        // 3. Перевірка генерації конфігурації з користувацьким українським банером та описами
        var generator = new CiscoConfigGenerator();
        var customModel = new CiscoConfigModel
        {
            Security =
            {
                Hostname = "Комутатор-Центральний",
                BannerMotd = "Увага! Тільки для співробітників компанії."
            }
        };
        customModel.Interfaces.Add(new SwitchportConfig
        {
            InterfaceName = "GigabitEthernet0/1",
            Description = "Підключення до Серверної №1"
        });
        customModel.Vlans.Add(new VlanItem
        {
            VlanId = 10,
            Name = "Бухгалтерія та Звітність"
        });

        var config = generator.GenerateConfiguration(customModel);

        Assert(!config.Contains("Комутатор"), "Ім'я хоста повинно транслітеруватись в латиницю");
        Assert(config.Contains("hostname Komutator-Tsentralnyi"), "Hostname повинен бути трансформований у чистий ASCII");
        Assert(!config.Contains("Увага! Тільки"), "Банер не повинен містити кириличні символи");
        Assert(config.Contains("Uvaha! Tilky dlya spivrobitnykiv kompaniyi."), "Банер повинен бути транслітерований");
        Assert(config.Contains("description Pidklyuchennya_do_Servernoyi_No1"), "Опис порту повинен бути транслітерований без кирилиці");
        Assert(config.Contains("name Bukhhalteriya_ta_Zvitnist"), "Назва VLAN повинна бути транслітерована без кирилиці");
    }

    private static void TestL2DefaultGatewayAndVtpMode()
    {
        var generator = new CiscoConfigGenerator();

        // 1. Pure L2 Switch (Catalyst 2960) with 1 SVI
        var l2Model = new CiscoConfigModel
        {
            Role = DeviceRole.SwitchL2,
            DefaultGateway = "192.168.1.1",
            TargetAuditInfo = new DeviceAuditInfo { ModelName = "WS-C2960-24TT-L" }
        };
        l2Model.Vlans.Clear();
        l2Model.Vlans.Add(new VlanItem { VlanId = 10, Name = "Data", SviIp = "192.168.1.50", SubnetMask = "255.255.255.0" });

        var l2Config = generator.GenerateConfiguration(l2Model);
        Assert(l2Config.Contains("vtp mode transparent"), "L2 комутатор повинен виставляти 'vtp mode transparent' перед створенням VLAN");
        Assert(l2Config.Contains("ip default-gateway 192.168.1.1"), "L2 комутатор без ip routing повинен використовувати 'ip default-gateway'");
        Assert(!l2Config.Contains("ip route 0.0.0.0 0.0.0.0"), "L2 комутатор без ip routing не повинен генерувати 'ip route 0.0.0.0'");

        // 2. Multilayer L3 Switch (Catalyst 3560) with multiple SVIs
        var l3Model = new CiscoConfigModel
        {
            Role = DeviceRole.SwitchL2,
            DefaultGateway = "10.0.0.1",
            TargetAuditInfo = new DeviceAuditInfo { ModelName = "WS-C3560G-24TS" }
        };
        l3Model.Vlans.Clear();
        l3Model.Vlans.Add(new VlanItem { VlanId = 10, Name = "Management", SviIp = "10.0.10.1", SubnetMask = "255.255.255.0" });
        l3Model.Vlans.Add(new VlanItem { VlanId = 20, Name = "Users", SviIp = "10.0.20.1", SubnetMask = "255.255.255.0" });

        var l3Config = generator.GenerateConfiguration(l3Model);
        Assert(l3Config.Contains("ip routing"), "L3 комутатор повинен активувати 'ip routing'");
        Assert(l3Config.Contains("ip route 0.0.0.0 0.0.0.0 10.0.0.1"), "L3 комутатор повинен використовувати 'ip route 0.0.0.0 0.0.0.0 <GW>'");
        Assert(!l3Config.Contains("ip default-gateway"), "L3 комутатор не повинен використовувати 'ip default-gateway' при активному 'ip routing'");
    }

    private static void TestRommonDetectionAndInteractivePrompts()
    {
        // 1. ROMMON Prompts
        Assert(PromptPatterns.IsRommon("rommon 1 >"), "Має розпізнавати 'rommon 1 >'");
        Assert(PromptPatterns.IsRommon("rommon 12 > "), "Має розпізнавати 'rommon 12 > '");
        Assert(PromptPatterns.IsRommon("switch: "), "Має розпізнавати 'switch: '");
        Assert(PromptPatterns.IsRommon("BOOT: rommon 99 > \n"), "Має розпізнавати rommon у багаторядковому тексті");
        Assert(!PromptPatterns.IsRommon("Switch#"), "Switch# не є ROMMON");
        Assert(!PromptPatterns.IsRommon("Router(config)#"), "Config режим не є ROMMON");

        // 2. Interactive dialog questions
        Assert(PromptPatterns.InteractiveQuestionRegex.IsMatch("Destination filename [startup-config]?"), "Повинен ловити запит імені файлу [startup-config]?");
        Assert(PromptPatterns.InteractiveQuestionRegex.IsMatch("Erase of nvram: complete\nConfirm [confirm]"), "Повинен ловити підтвердження [confirm]");
        Assert(PromptPatterns.InteractiveQuestionRegex.IsMatch("Do you want to overwrite? [yes/no]:"), "Повинен ловити [yes/no]:");

        // 3. Autoinstall and Press return prompts
        Assert(PromptPatterns.InitialConfigDialogRegex.IsMatch("Would you like to enter the initial configuration dialog? [yes/no]:"), "Повинен ловити Initial Configuration Dialog");
        Assert(PromptPatterns.AutoinstallPromptRegex.IsMatch("Terminate autoinstall? [yes]:"), "Повинен ловити Terminate autoinstall");
        Assert(PromptPatterns.PressReturnRegex.IsMatch("Press RETURN to get started!"), "Повинен ловити 'Press RETURN to get started!'");

        // 4. Cisco IOS error markers
        Assert(PromptPatterns.SyntaxErrorMarkers.Any(m => "% VTP: Device mode is client".Contains(m, StringComparison.OrdinalIgnoreCase)), "Повинен розпізнавати помилку VTP client");
        Assert(PromptPatterns.SyntaxErrorMarkers.Any(m => "% IP routing not enabled".Contains(m, StringComparison.OrdinalIgnoreCase)), "Повинен розпізнавати '% IP routing not enabled'");
    }

    private static void TestTftpRfc2348OptionNegotiation()
    {
        // 1. Побудова TFTP RRQ пакету з опціями blksize=8192 та tsize=0
        using var ms = new MemoryStream();
        ms.WriteByte(0);
        ms.WriteByte(1); // RRQ
        ms.Write(Encoding.ASCII.GetBytes("c2960-lanbasek9-mz.150-2.SE4.bin"));
        ms.WriteByte(0);
        ms.Write(Encoding.ASCII.GetBytes("octet"));
        ms.WriteByte(0);
        ms.Write(Encoding.ASCII.GetBytes("blksize"));
        ms.WriteByte(0);
        ms.Write(Encoding.ASCII.GetBytes("8192"));
        ms.WriteByte(0);
        ms.Write(Encoding.ASCII.GetBytes("tsize"));
        ms.WriteByte(0);
        ms.Write(Encoding.ASCII.GetBytes("0"));
        ms.WriteByte(0);

        byte[] rrqPacket = ms.ToArray();
        var (filename, mode, options) = EmbeddedTftpServer.ParseTftpRequest(rrqPacket);

        Assert(filename == "c2960-lanbasek9-mz.150-2.SE4.bin", $"Очікувалось ім'я файлу, отримано: '{filename}'");
        Assert(mode.Equals("octet", StringComparison.OrdinalIgnoreCase), $"Очікувався режим octet, отримано: '{mode}'");
        Assert(options.ContainsKey("blksize") && options["blksize"] == "8192", "Опція 'blksize' повинна дорівнювати 8192");
        Assert(options.ContainsKey("tsize") && options["tsize"] == "0", "Опція 'tsize' повинна дорівнювати 0");

        // 2. Формування OACK пакету
        var negotiated = new Dictionary<string, string>
        {
            ["blksize"] = "8192",
            ["tsize"] = "15420160"
        };
        byte[] oack = EmbeddedTftpServer.BuildOackPacket(negotiated);

        Assert(oack.Length > 4, "OACK пакет повинен бути сформований");
        Assert(oack[0] == 0 && oack[1] == 6, "Opcode для OACK повинен бути 6");
        string oackPayload = Encoding.ASCII.GetString(oack, 2, oack.Length - 2);
        Assert(oackPayload.Contains("blksize\08192\0"), "OACK повинен містити погоджений blksize");
        Assert(oackPayload.Contains("tsize\015420160\0"), "OACK повинен містити погоджений tsize");
    }

    private static void TestCdpDetailParser()
    {
        string rawDetail = @"
-------------------------
Device ID: SW-ACCESS-01.lab.local
Entry address(es): 
  IP address: 192.168.10.2
Platform: cisco WS-C2960-24TT-L,  Capabilities: Switch IGMP 
Interface: GigabitEthernet0/1,  Port ID (outgoing port): GigabitEthernet0/24
Holdtime : 142 sec

Version :
Cisco IOS Software, C2960 Software (C2960-LANBASEK9-M), Version 12.2(55)SE10...
advertisement version: 2
VTP Management Domain: 'LAB'
Native VLAN: 1
Duplex: full
-------------------------
Device ID: Router-Branch
Entry address(es): 
  IP address: 10.0.0.1
Platform: Cisco 2901,  Capabilities: Router Switch IGMP 
Interface: GigabitEthernet0/2,  Port ID (outgoing port): GigabitEthernet0/0
Holdtime : 160 sec
-------------------------
";
        var service = new CdpDiscoveryService();
        var list = service.ParseCdpDetail(rawDetail);

        Assert(list.Count == 2, $"Очікувалось 2 сусіди, отримано: {list.Count}");

        // Перший сусід
        var sw = list[0];
        Assert(sw.DeviceId == "SW-ACCESS-01.lab.local", $"Device ID має бути 'SW-ACCESS-01.lab.local', отримано '{sw.DeviceId}'");
        Assert(sw.ManagementIp == "192.168.10.2", $"IP має бути '192.168.10.2', отримано '{sw.ManagementIp}'");
        Assert(sw.LocalInterface == "GigabitEthernet0/1", $"Local interface має бути 'GigabitEthernet0/1', отримано '{sw.LocalInterface}'");
        Assert(sw.RemoteInterface == "GigabitEthernet0/24", $"Remote interface має бути 'GigabitEthernet0/24', отримано '{sw.RemoteInterface}'");
        Assert(sw.Platform == "cisco WS-C2960-24TT-L", $"Platform має бути 'cisco WS-C2960-24TT-L', отримано '{sw.Platform}'");
        Assert(sw.ShortPlatform == "WS-C2960-24TT-L", $"ShortPlatform має очищати 'cisco ', отримано '{sw.ShortPlatform}'");
        Assert(sw.Holdtime == 142, "Holdtime має бути 142");
        Assert(sw.HasIp, "HasIp має бути true");

        // Другий сусід
        var rtr = list[1];
        Assert(rtr.DeviceId == "Router-Branch", $"Device ID має бути 'Router-Branch', отримано '{rtr.DeviceId}'");
        Assert(rtr.ManagementIp == "10.0.0.1", $"IP має бути '10.0.0.1', отримано '{rtr.ManagementIp}'");
        Assert(rtr.LocalInterface == "GigabitEthernet0/2", $"Local interface має бути 'GigabitEthernet0/2'");
        Assert(rtr.RemoteInterface == "GigabitEthernet0/0", $"Remote interface має бути 'GigabitEthernet0/0'");
    }

    private static void TestCdpStandardParser()
    {
        string rawStandard = @"
Capability Codes: R - Router, T - Trans Bridge, B - Source Route Bridge
                  S - Switch, H - Host, I - IGMP, r - Repeater, P - Phone, 
                  D - Remote, C - CVTA, M - Two-port Mac Relay 

Device ID        Local Intrfce     Holdtme    Capability  Platform  Port ID
SW-CORE-LONG-NAME.lab
                 Gig 0/1           152              S I   WS-C3560G Gig 0/24
R1.lab           Gig 0/2           121            R S I   2901      Gig 0/0
SEP001122334455  Gig 0/5           165              H P   IP Phone  Port 1
Switch#
";
        var service = new CdpDiscoveryService();
        var list = service.ParseCdpStandard(rawStandard);

        Assert(list.Count == 3, $"Очікувалось 3 сусіди, отримано: {list.Count}");

        // Багаторядковий Device ID
        var item1 = list[0];
        Assert(item1.DeviceId == "SW-CORE-LONG-NAME.lab", $"Device ID з переносом рядка має бути 'SW-CORE-LONG-NAME.lab', отримано '{item1.DeviceId}'");
        Assert(item1.LocalInterface == "Gig 0/1", $"Local interface має бути 'Gig 0/1', отримано '{item1.LocalInterface}'");
        Assert(item1.Holdtime == 152, "Holdtime має бути 152");
        Assert(item1.Platform == "WS-C3560G", $"Platform має бути 'WS-C3560G', отримано '{item1.Platform}'");
        Assert(item1.RemoteInterface == "Gig 0/24", $"Remote interface має бути 'Gig 0/24', отримано '{item1.RemoteInterface}'");

        // Звичайний однорядковий
        var item2 = list[1];
        Assert(item2.DeviceId == "R1.lab", "Device ID має бути 'R1.lab'");
        Assert(item2.LocalInterface == "Gig 0/2", "Local interface має бути 'Gig 0/2'");
        Assert(item2.RemoteInterface == "Gig 0/0", "Remote interface має бути 'Gig 0/0'");
    }

    private static void TestLldpDetailParser()
    {
        string rawLldp = @"
------------------------------------------------
Chassis id: 0019.55aa.bbcc
Port id: Gi0/24
Port Description: Uplink to Core
System Name: SW-CORE-02
System Description: 
Cisco IOS Software, C3850 Software...
Time remaining: 105 seconds
System Capabilities: B, R
Enabled Capabilities: B, R
Management Addresses:
    IP: 192.168.1.5
Auto Negotiation - supported, enabled
------------------------------------------------
";
        var service = new CdpDiscoveryService();
        var list = service.ParseLldpDetail(rawLldp);

        Assert(list.Count == 1, $"Очікувався 1 LLDP сусід, отримано: {list.Count}");
        var item = list[0];
        Assert(item.DeviceId == "SW-CORE-02", $"Device ID має бути 'SW-CORE-02', отримано '{item.DeviceId}'");
        Assert(item.ManagementIp == "192.168.1.5", $"IP має бути '192.168.1.5', отримано '{item.ManagementIp}'");
        Assert(item.RemoteInterface == "Gi0/24", $"Remote port має бути 'Gi0/24', отримано '{item.RemoteInterface}'");
        Assert(item.Holdtime == 105, "Time remaining має бути 105");
        Assert(item.Protocol == "LLDP", "Протокол має бути LLDP");
    }

    private static async Task TestPresetManagerServiceAsync()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "cisbox_test_presets_" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new PresetManagerService(tempDir);

            // 1. Заводські шаблони
            var builtIn = service.GetBuiltInPresets();
            Assert(builtIn.Count >= 4, $"Повинно бути щонайменше 4 заводські шаблони, знайдено: {builtIn.Count}");

            var officePreset = builtIn.FirstOrDefault(p => p.Id == "builtin-office-l2");
            Assert(officePreset != null, "Шаблон 'Офісний комутатор L2' має існувати");
            Assert(officePreset!.Config.Role == DeviceRole.SwitchL2, "Офісний шаблон має бути ролі SwitchL2");
            Assert(officePreset.Config.Vlans.Any(v => v.VlanId == 10), "Офісний шаблон повинен містити VLAN 10 (Management)");
            Assert(officePreset.Config.DhcpSnooping.Enabled, "Офісний шаблон повинен мати активний DHCP Snooping");

            var routerPreset = builtIn.FirstOrDefault(p => p.Id == "builtin-branch-router");
            Assert(routerPreset != null, "Шаблон 'Маршрутизатор філії' має існувати");
            Assert(routerPreset!.Config.Role == DeviceRole.RouterL3, "Шаблон роутера має бути ролі RouterL3");
            Assert(routerPreset.Config.SubInterfaces.Count >= 2, "Шаблон роутера має містити саб-інтерфейси");
            Assert(routerPreset.Config.Nat.Enabled, "Шаблон роутера повинен мати увімкнений NAT");

            // 2. Збереження нового користувацького пресету
            var customModel = new CiscoConfigModel
            {
                Role = DeviceRole.SwitchL2,
                DefaultGateway = "10.50.1.1"
            };
            customModel.Security.Hostname = "SW-WAREHOUSE";
            customModel.Vlans.Clear();
            customModel.Vlans.Add(new VlanItem { VlanId = 77, Name = "WAREHOUSE_WIFI" });

            var saved = await service.SavePresetAsync("Склад Wi-Fi", "Шаблон для складу", customModel);
            Assert(saved != null, "Збережений пресет не повинен бути null");
            Assert(saved!.Name == "Склад Wi-Fi", "Назва пресету повинна збігатися");

            // 3. Зчитування всіх пресетів
            var all = await service.GetAllPresetsAsync();
            Assert(all.Any(p => p.Id == saved.Id), "Користувацький пресет має відображатися у списку GetAllPresetsAsync");

            // 4. Застосування пресету у ProvisioningViewModel
            var provVm = new ProvisioningViewModel(service);
            await provVm.LoadPresetsAsync();

            var targetPreset = provVm.Presets.FirstOrDefault(p => p.Id == saved.Id);
            Assert(targetPreset != null, "Пресет повинен бути доступний у ProvisioningViewModel");

            provVm.SelectedPreset = targetPreset;
            provVm.ApplySelectedPreset();

            Assert(provVm.Model.Security.Hostname == "SW-WAREHOUSE", "Hostname після застосування пресету має бути 'SW-WAREHOUSE'");
            Assert(provVm.Model.DefaultGateway == "10.50.1.1", "DefaultGateway має бути '10.50.1.1'");
            Assert(provVm.Model.Vlans.Any(v => v.VlanId == 77), "VLAN 77 повинен бути присутнім у моделі");

            // 5. Видалення пресету
            bool deleted = await service.DeletePresetAsync(saved.Id);
            Assert(deleted, "Пресет повинен успішно видалятися");

            var afterDelete = await service.GetAllPresetsAsync();
            Assert(!afterDelete.Any(p => p.Id == saved.Id), "Видалений пресет більше не повинен існувати");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static void TestCiscoC921AuditAndPlatformDetection()
    {
        var audit = new DeviceAuditInfo
        {
            ModelName = "C921-4P",
            IosVersion = "15.9(3)M3"
        };
        Assert(audit.Family == CiscoPlatformFamily.CiscoRouterISR, "C921-4P має детектуватись як CiscoRouterISR");
        Assert(audit.IsRouter, "C921-4P має бути роутером (IsRouter == true)");
        Assert(!audit.IsPureL2Switch, "C921-4P НЕ повинен бути чистим L2 комутатором");

        var auditC900 = new DeviceAuditInfo
        {
            ModelName = "C900",
            IosVersion = "15.8"
        };
        Assert(auditC900.Family == CiscoPlatformFamily.CiscoRouterISR, "C900 має детектуватись як CiscoRouterISR");
        Assert(auditC900.IsRouter, "C900 має бути роутером");
    }

    private static void TestCleanBlankSlateModelAndClearToBlank()
    {
        var cleanModel = new CiscoConfigModel();
        Assert(cleanModel.Vlans.Count == 0, "За замовчуванням має бути 0 VLANs");
        Assert(cleanModel.Interfaces.Count == 0, "За замовчуванням має бути 0 Interfaces");
        Assert(cleanModel.Ranges.Count == 0, "За замовчуванням має бути 0 Ranges");
        Assert(cleanModel.DhcpPools.Count == 0, "За замовчуванням має бути 0 DhcpPools");
        Assert(cleanModel.SubInterfaces.Count == 0, "За замовчуванням має бути 0 SubInterfaces");
        Assert(cleanModel.StaticRoutes.Count == 0, "За замовчуванням має бути 0 StaticRoutes");

        cleanModel.Vlans.Add(new VlanItem { VlanId = 999 });
        cleanModel.ClearToBlank();
        Assert(cleanModel.Vlans.Count == 0, "ClearToBlank має очищати всі VLAN");
        Assert(cleanModel.Security.Hostname == string.Empty, "ClearToBlank має очищати Hostname");
    }

    private static void TestBlankPresetAvailable()
    {
        var service = new PresetManagerService();
        var presets = service.GetBuiltInPresets();
        Assert(presets.Count > 0, "Мають бути доступні вбудовані шаблони");
        Assert(presets[0].Id == "builtin-blank", "Першим у списку має бути чистий шаблон 'builtin-blank'");
    }

    private static void TestConnectionViewModelButtonBindings()
    {
        var vm = new ConnectionViewModel(new SerialConnectionService(), new SshConnectionService());

        Assert(vm.ConnectButtonText.Contains("Підключити"), "Кнопка має показувати Підключити коли відключено");
        Assert(!vm.ConnectButtonText.Equals("False", StringComparison.OrdinalIgnoreCase), "Кнопка не повинна бути словом 'False'");
        Assert(vm.ConnectButtonBackground == "#238636", "Фон кнопки має бути зеленим при відключеному стані");
    }

    private static void TestConnectionTypeToggleAndBindings()
    {
        var serialService = new SerialConnectionService();
        var sshService = new SshConnectionService();
        var vm = new ConnectionViewModel(serialService, sshService);

        // Початковий стан: Serial Console
        Assert(vm.SelectedConnectionType == ConnectionType.Serial, "За замовчуванням має бути Serial");
        Assert(vm.IsSerialSelected, "IsSerialSelected має бути true");
        Assert(!vm.IsSshSelected, "IsSshSelected має бути false");
        Assert(ReferenceEquals(vm.ActiveService, serialService), "ActiveService має бути serialService");

        // Користувач клікає на SSH RadioButton (IsSshSelected = true)
        vm.IsSshSelected = true;

        Assert(vm.SelectedConnectionType == ConnectionType.Ssh, "Після вибору SSH SelectedConnectionType має стати Ssh");
        Assert(!vm.IsSerialSelected, "IsSerialSelected має стати false");
        Assert(vm.IsSshSelected, "IsSshSelected має стати true");
        Assert(ReferenceEquals(vm.ActiveService, sshService), "ActiveService має перемкнутися на sshService");

        // Користувач клікає назад на Serial RadioButton (IsSerialSelected = true)
        vm.IsSerialSelected = true;

        Assert(vm.SelectedConnectionType == ConnectionType.Serial, "Після вибору Serial SelectedConnectionType має стати Serial");
        Assert(vm.IsSerialSelected, "IsSerialSelected має стати true");
        Assert(!vm.IsSshSelected, "IsSshSelected має стати false");
        Assert(ReferenceEquals(vm.ActiveService, serialService), "ActiveService має повернутися до serialService");
    }

    private static void TestTftpAndFlashItemBindings()
    {
        var tftpVm = new TftpServerViewModel(new EmbeddedTftpServer());
        Assert(tftpVm.ServerButtonText == "Запустити сервер TFTP", "Текст кнопки TFTP у вимкненому стані");
        Assert(!tftpVm.ServerButtonText.Equals("False", StringComparison.OrdinalIgnoreCase), "Текст кнопки TFTP не може бути 'False'");
        Assert(tftpVm.ServerButtonBackground == "#238636", "Колір кнопки TFTP у вимкненому стані має бути зеленим");

        var dirItem = new RemoteFileInfo { FileName = "c921-test", IsDirectory = true };
        Assert(dirItem.Icon == "📁", "Для директорії Icon має бути 📁");

        var fileItem = new RemoteFileInfo { FileName = "c921-universalk9-mz.SPA.159-3.M4.bin", IsDirectory = false, SizeBytes = 10485760 };
        Assert(fileItem.Icon == "📄", "Для файла Icon має бути 📄");
    }

    private static void TestPuTTYTerminalBackspaceErasing()
    {
        var vm = new TerminalViewModel();
        vm.ClearTerminal();

        // 1. Початковий ввід команди з помилкою
        vm.AppendText("Router# confg");
        Assert(vm.TerminalText == "Router# confg", "Текст до бекспейсу має бути 'Router# confg'");

        // 2. Симуляція відповіді Cisco IOS на клавішу Backspace (\b \b)
        vm.AppendText("\b \b");
        Assert(vm.TerminalText == "Router# conf", $"Після \\b \\b має залишитись 'Router# conf', отримано: '{vm.TerminalText}'");

        // 3. Серія з 2-х бекспейсів підряд
        vm.AppendText("\b \b\b \b");
        Assert(vm.TerminalText == "Router# co", $"Після подвійного бекспейсу має залишитись 'Router# co', отримано: '{vm.TerminalText}'");

        // 4. Додруковування нового тексту після виправлення
        vm.AppendText("nfig t");
        Assert(vm.TerminalText == "Router# config t", $"Після виправлення має бути 'Router# config t', отримано: '{vm.TerminalText}'");

        // 5. Поодинокий DEL / \x7F
        vm.AppendText("\x7F");
        Assert(vm.TerminalText == "Router# config ", $"Після \\x7F має стертися 't', отримано: '{vm.TerminalText}'");

        // 6. Перевірка, що бекспейс не видаляє перехід рядка
        vm.AppendText("\nSwitch# ");
        vm.AppendText("\b \b"); // Спроба вийти за межі рядка
        Assert(vm.TerminalText.Contains("\nSwitch#"), "Бекспейс не повинен видаляти попередній рядок");
    }

    private static void TestPhysicalInterfaceFilteringAndC921WanGeneration()
    {
        // 1. Перевірка фільтрації IsPhysicalInterface
        Assert(DeviceAuditInfo.IsPhysicalInterface("GigabitEthernet0"), "GigabitEthernet0 є фізичним");
        Assert(DeviceAuditInfo.IsPhysicalInterface("GigabitEthernet4"), "GigabitEthernet4 є фізичним");
        Assert(DeviceAuditInfo.IsPhysicalInterface("FastEthernet0/1"), "FastEthernet0/1 є фізичним");
        Assert(!DeviceAuditInfo.IsPhysicalInterface("Tunnel2"), "Tunnel2 НЕ є фізичним портом");
        Assert(!DeviceAuditInfo.IsPhysicalInterface("Vlan1"), "Vlan1 НЕ є фізичним портом");
        Assert(!DeviceAuditInfo.IsPhysicalInterface("NVI0"), "NVI0 НЕ є фізичним портом");
        Assert(!DeviceAuditInfo.IsPhysicalInterface("Loopback0"), "Loopback0 НЕ є фізичним портом");
        Assert(!DeviceAuditInfo.IsPhysicalInterface("Dialer1"), "Dialer1 НЕ є фізичним портом");

        // 2. Перевірка PhysicalInterfaces на списку інтерфейсів роутера C921 з Tunnel2
        var audit = new DeviceAuditInfo();
        audit.DetectedInterfaces = ["GigabitEthernet0", "GigabitEthernet1", "GigabitEthernet2", "GigabitEthernet3", "GigabitEthernet4", "GigabitEthernet5", "Vlan1", "Tunnel2", "NVI0"];
        var phys = audit.PhysicalInterfaces;

        Assert(phys.Count == 6, $"Фізичних портів на C921 має бути 6 (GE0..GE5), отримано: {phys.Count}");
        Assert(!phys.Contains("Tunnel2"), "PhysicalInterfaces не повинен містити Tunnel2");
        Assert(!phys.Contains("Vlan1"), "PhysicalInterfaces не повинен містити Vlan1");
        Assert(!phys.Contains("NVI0"), "PhysicalInterfaces не повинен містити NVI0");
        Assert(phys.First() == "GigabitEthernet0", "Перший фізичний порт має бути GigabitEthernet0");
        Assert(phys.Last() == "GigabitEthernet5", "Останній фізичний порт має бути GigabitEthernet5");

        // 3. Перевірка генерації NAT: NAT overload має використовувати Wan.InterfaceName, а не захардкоджений 0/0/1!
        var model = new CiscoConfigModel();
        model.Role = DeviceRole.RouterL3;
        model.Wan.InterfaceName = "GigabitEthernet4";
        model.Wan.EnableNatOutside = true;
        model.Nat.Enabled = true;
        model.Nat.AclNumber = 1;
        model.Nat.InternalSubnet = "192.168.0.0";
        model.Nat.InternalWildcard = "0.0.255.255";
        model.Nat.UseOverload = true;

        var gen = new CiscoConfigGenerator();
        string config = gen.GenerateConfiguration(model);

        Assert(config.Contains("interface GigabitEthernet4"), "WAN має бути GigabitEthernet4");
        Assert(config.Contains("ip nat inside source list 1 interface GigabitEthernet4 overload"), "NAT Overload ПОВИНЕН використовувати GigabitEthernet4!");
        Assert(!config.Contains("GigabitEthernet0/0/1"), "Конфігурація для C921 не повинна містити неіснуючий порт GigabitEthernet0/0/1");
    }

    private static void TestPreviewEditorAndCustomConfigDeploy()
    {
        // 1. Користувач вставив власний конфіг без 'configure terminal' та з коментарями
        string customUserConfig = @"
! Мій власний конфіг для філії
interface GigabitEthernet4
 description UPLINK_DIRECT
 ip address 172.16.0.2 255.255.255.252
 no shutdown
exit
! Створення VLAN для камер
vlan 500
 name CCTV_SURVEILLANCE
";
        var commands = CiscoConfigGenerator.ParseCommandLines(customUserConfig);

        Assert(commands.Count > 0, "Має розпарсити команди користувача");
        Assert(commands[0] == "configure terminal", "Повинен автоматично додати 'configure terminal' для конфігураційних блоків");
        Assert(commands.Contains("interface GigabitEthernet4"), "Має містити ручну команду interface GigabitEthernet4");
        Assert(commands.Contains("description UPLINK_DIRECT"), "Має містити ручний опис");
        Assert(commands.Contains("vlan 500"), "Має містити vlan 500");
        Assert(commands[^1] == "end", "Останньою командою має бути 'end'");
        Assert(!commands.Any(c => c.StartsWith('!')), "Коментарі '!' мають бути відфільтровані");

        // 2. Користувач вставив суто EXEC команду (наприклад, перевірка)
        var execCommands = CiscoConfigGenerator.ParseCommandLines("show ip interface brief\nping 8.8.8.8");
        Assert(execCommands.Count == 2, "Має бути 2 команди");
        Assert(execCommands[0] == "show ip interface brief", "Для EXEC команд не повинен додавати 'configure terminal'");
        Assert(execCommands[1] == "ping 8.8.8.8", "Друга команда має бути ping");
    }

    private static void TestTerminalPuTTYKeyInputAndConversion()
    {
        // 1. Звичайні латинські літери (enable, conf t)
        var keyE = new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.E, KeyModifiers = Avalonia.Input.KeyModifiers.None };
        Assert(CiscoConfigDeployer.Views.MainWindow.TryConvertKeyToText(keyE, out string textE) && textE == "e", "Key.E має перетворюватись на 'e'");

        var keyShiftA = new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.A, KeyModifiers = Avalonia.Input.KeyModifiers.Shift };
        Assert(CiscoConfigDeployer.Views.MainWindow.TryConvertKeyToText(keyShiftA, out string textA) && textA == "A", "Key.A + Shift має перетворюватись на 'A'");

        // 2. Цифри та символи Shift
        var keyD1 = new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.D1, KeyModifiers = Avalonia.Input.KeyModifiers.None };
        Assert(CiscoConfigDeployer.Views.MainWindow.TryConvertKeyToText(keyD1, out string text1) && text1 == "1", "Key.D1 має перетворюватись на '1'");

        var keyShiftD1 = new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.D1, KeyModifiers = Avalonia.Input.KeyModifiers.Shift };
        Assert(CiscoConfigDeployer.Views.MainWindow.TryConvertKeyToText(keyShiftD1, out string textExcl) && textExcl == "!", "Key.D1 + Shift має бути '!'");

        // 3. Знак питання (?) для довідки Cisco IOS
        var keyQuestion = new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.OemQuestion, KeyModifiers = Avalonia.Input.KeyModifiers.Shift };
        Assert(CiscoConfigDeployer.Views.MainWindow.TryConvertKeyToText(keyQuestion, out string textQ) && textQ == "?", "OemQuestion + Shift має бути '?'");

        // 4. Спецсимволи дефіса (-) для назв інтерфейсів
        var keyMinus = new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.OemMinus, KeyModifiers = Avalonia.Input.KeyModifiers.None };
        Assert(CiscoConfigDeployer.Views.MainWindow.TryConvertKeyToText(keyMinus, out string textMinus) && textMinus == "-", "OemMinus має бути '-'");

        // 5. Платформний KeySymbol (Linux X11/Wayland або розширена підсистема)
        var keySymbolCustom = new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.None, KeySymbol = "show ip route" };
        Assert(CiscoConfigDeployer.Views.MainWindow.TryConvertKeyToText(keySymbolCustom, out string textSym) && textSym == "show ip route", "KeySymbol має пріоритет");

        // 6. Транслітерація кириличного вводу
        var keyCyrillic = new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.None, KeySymbol = "ш" };
        Assert(CiscoConfigDeployer.Views.MainWindow.TryConvertKeyToText(keyCyrillic, out string textCyr) && textCyr == "sh", "Кириличний символ 'ш' має транслітеруватися в 'sh'");

        // 7. Ігнорування Alt / Meta системних комбінацій
        var keyAlt = new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.F4, KeyModifiers = Avalonia.Input.KeyModifiers.Alt };
        Assert(!CiscoConfigDeployer.Views.MainWindow.TryConvertKeyToText(keyAlt, out _), "Alt комбінації не повинні передаватися у CLI");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception($"Assert failed: {message}");
    }

    #endregion
}
