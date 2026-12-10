using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;

namespace CiscoConfigDeployer.Services;

/// <summary>
/// Реалізація менеджера пресетів та готових шаблонів конфігурацій.
/// </summary>
public class PresetManagerService : IPresetManagerService
{
    private readonly string _presetsDir;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string PresetsDirectory => _presetsDir;

    public PresetManagerService(string? customDir = null)
    {
        if (!string.IsNullOrWhiteSpace(customDir))
        {
            _presetsDir = customDir;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _presetsDir = Path.Combine(appData, "cisbox", "presets");
        }

        try
        {
            if (!Directory.Exists(_presetsDir))
                Directory.CreateDirectory(_presetsDir);
        }
        catch
        {
            // Якщо системний шлях недоступний, використовуємо локальну папку
            _presetsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "presets");
            Directory.CreateDirectory(_presetsDir);
        }
    }

    public async Task<List<ConfigPreset>> GetAllPresetsAsync()
    {
        var result = new List<ConfigPreset>();

        // 1. Спочатку додаємо заводські шаблони
        result.AddRange(GetBuiltInPresets());

        // 2. Зчитуємо користувацькі JSON-файли з папки пресетів
        try
        {
            if (Directory.Exists(_presetsDir))
            {
                var files = Directory.GetFiles(_presetsDir, "*.json");
                foreach (var file in files)
                {
                    try
                    {
                        var json = await File.ReadAllTextAsync(file);
                        var preset = JsonSerializer.Deserialize<ConfigPreset>(json, JsonOptions);
                        if (preset != null)
                        {
                            preset.IsBuiltIn = false;
                            preset.Category = "Користувацький";
                            result.Add(preset);
                        }
                    }
                    catch
                    {
                        // Пропускаємо пошкоджений файл пресету
                    }
                }
            }
        }
        catch
        {
            // Ігноруємо помилки доступу до каталогу
        }

        return result;
    }

    public async Task<ConfigPreset> SavePresetAsync(string name, string description, CiscoConfigModel model)
    {
        var preset = new ConfigPreset
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? $"Пресет_{DateTime.Now:yyyyMMdd_HHmm}" : name.Trim(),
            Description = description.Trim(),
            Category = "Користувацький",
            IsBuiltIn = false,
            CreatedAt = DateTime.Now,
            Config = CloneConfig(model)
        };

        string safeFileName = string.Concat(preset.Name.Split(Path.GetInvalidFileNameChars())).Replace(" ", "_");
        if (string.IsNullOrWhiteSpace(safeFileName)) safeFileName = preset.Id;

        string filePath = Path.Combine(_presetsDir, $"{safeFileName}_{preset.Id.Substring(0, 6)}.json");
        var json = JsonSerializer.Serialize(preset, JsonOptions);
        await File.WriteAllTextAsync(filePath, json);

        return preset;
    }

    public Task<bool> DeletePresetAsync(string presetId)
    {
        try
        {
            if (!Directory.Exists(_presetsDir))
                return Task.FromResult(false);

            var files = Directory.GetFiles(_presetsDir, "*.json");
            foreach (var file in files)
            {
                try
                {
                    var text = File.ReadAllText(file);
                    if (text.Contains($"\"Id\": \"{presetId}\"", StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(file);
                        return Task.FromResult(true);
                    }
                }
                catch
                {
                    // Ігноруємо окремі помилки читання
                }
            }
        }
        catch
        {
            // Ігноруємо помилки
        }

        return Task.FromResult(false);
    }

    public List<ConfigPreset> GetBuiltInPresets()
    {
        return
        [
            CreateBlankPreset(),
            CreateOfficeL2Preset(),
            CreateCctvL2Preset(),
            CreateCoreL3Preset(),
            CreateBranchRouterPreset()
        ];
    }

    private static ConfigPreset CreateBlankPreset()
    {
        var model = new CiscoConfigModel();
        model.ClearToBlank();

        return new ConfigPreset
        {
            Id = "builtin-blank",
            Name = "✨ Чистий конфіг (Порожній)",
            Description = "Повний скид усіх полів. Чистий аркуш для власного налаштування з нуля.",
            Category = "Заводський",
            IsBuiltIn = true,
            Config = model
        };
    }

    private static ConfigPreset CreateOfficeL2Preset()
    {
        var model = new CiscoConfigModel
        {
            Role = DeviceRole.SwitchL2,
            DefaultGateway = "192.168.10.1"
        };
        model.Security.Hostname = "SW-OFFICE-ACCESS";
        model.Security.DomainName = "office.local";
        model.Security.AdminUsername = "admin";
        model.Security.AdminPassword = "cisco";
        model.Security.EnableSecret = "cisco";

        model.Vlans.Clear();
        model.Vlans.Add(new VlanItem { VlanId = 10, Name = "MANAGEMENT", SviIp = "192.168.10.2", SubnetMask = "255.255.255.0" });
        model.Vlans.Add(new VlanItem { VlanId = 20, Name = "OFFICE_USERS", SviIp = null, SubnetMask = null });
        model.Vlans.Add(new VlanItem { VlanId = 99, Name = "NATIVE_UNTAGGED", SviIp = null, SubnetMask = null });

        model.Ranges.Clear();
        model.Ranges.Add(new InterfaceRangeConfig
        {
            RangeString = "GigabitEthernet0/1 - 20",
            Description = "OFFICE_WORKSTATIONS",
            Mode = SwitchportMode.Access,
            AccessVlan = 20,
            PortFast = true,
            BpduGuard = true
        });

        model.Interfaces.Clear();
        model.Interfaces.Add(new SwitchportConfig
        {
            InterfaceName = "GigabitEthernet0/24",
            Description = "UPLINK_TO_CORE_TRUNK",
            Mode = SwitchportMode.Trunk,
            NativeVlan = 99,
            AllowedVlans = "10,20,99"
        });

        model.DhcpSnooping.Enabled = true;
        model.DhcpSnooping.VlanList = "10,20";
        model.DhcpSnooping.TrustedInterface = "GigabitEthernet0/24";

        return new ConfigPreset
        {
            Id = "builtin-office-l2",
            Name = "Офісний комутатор L2 (Стандарт)",
            Description = "VLAN 10/20, PortFast, BPDU Guard на портах 1-20, Trunk на 24 порту, DHCP Snooping",
            Category = "Заводський",
            IsBuiltIn = true,
            Config = model
        };
    }

    private static ConfigPreset CreateCctvL2Preset()
    {
        var model = new CiscoConfigModel
        {
            Role = DeviceRole.SwitchL2,
            DefaultGateway = "192.168.10.1"
        };
        model.Security.Hostname = "SW-CCTV-CAMERAS";
        model.Security.DomainName = "security.local";
        model.Security.AdminUsername = "admin";
        model.Security.AdminPassword = "cisco";
        model.Security.EnableSecret = "cisco";

        model.Vlans.Clear();
        model.Vlans.Add(new VlanItem { VlanId = 10, Name = "MANAGEMENT", SviIp = "192.168.10.3", SubnetMask = "255.255.255.0" });
        model.Vlans.Add(new VlanItem { VlanId = 50, Name = "CCTV_CAMERAS", SviIp = null, SubnetMask = null });
        model.Vlans.Add(new VlanItem { VlanId = 99, Name = "NATIVE_UNTAGGED", SviIp = null, SubnetMask = null });

        model.Ranges.Clear();
        model.Ranges.Add(new InterfaceRangeConfig
        {
            RangeString = "GigabitEthernet0/1 - 22",
            Description = "IP_SURVEILLANCE_CAMERAS",
            Mode = SwitchportMode.Access,
            AccessVlan = 50,
            PortFast = true,
            BpduGuard = true
        });

        model.Interfaces.Clear();
        model.Interfaces.Add(new SwitchportConfig
        {
            InterfaceName = "GigabitEthernet0/23",
            Description = "VIDEO_RECORDER_NVR",
            Mode = SwitchportMode.Access,
            AccessVlan = 50,
            PortFast = true,
            BpduGuard = false
        });
        model.Interfaces.Add(new SwitchportConfig
        {
            InterfaceName = "GigabitEthernet0/24",
            Description = "UPLINK_TRUNK",
            Mode = SwitchportMode.Trunk,
            NativeVlan = 99,
            AllowedVlans = "10,50,99"
        });

        return new ConfigPreset
        {
            Id = "builtin-cctv-l2",
            Name = "Відеоспостереження та СКУД (CCTV)",
            Description = "Ізольована VLAN 50 для камер, порт NVR-сервера, PortFast, Trunk Uplink",
            Category = "Заводський",
            IsBuiltIn = true,
            Config = model
        };
    }

    private static ConfigPreset CreateCoreL3Preset()
    {
        var model = new CiscoConfigModel
        {
            Role = DeviceRole.SwitchL2,
            DefaultGateway = "10.0.0.1"
        };
        model.Security.Hostname = "SW-CORE-DIST";
        model.Security.DomainName = "corp.local";
        model.Security.AdminUsername = "admin";
        model.Security.AdminPassword = "cisco";
        model.Security.EnableSecret = "cisco";

        model.Vlans.Clear();
        model.Vlans.Add(new VlanItem { VlanId = 10, Name = "MANAGEMENT", SviIp = "10.0.10.1", SubnetMask = "255.255.255.0" });
        model.Vlans.Add(new VlanItem { VlanId = 20, Name = "USERS", SviIp = "10.0.20.1", SubnetMask = "255.255.255.0" });
        model.Vlans.Add(new VlanItem { VlanId = 30, Name = "SERVERS", SviIp = "10.0.30.1", SubnetMask = "255.255.255.0" });
        model.Vlans.Add(new VlanItem { VlanId = 99, Name = "NATIVE_UNTAGGED", SviIp = null, SubnetMask = null });

        model.Interfaces.Clear();
        model.Interfaces.Add(new SwitchportConfig
        {
            InterfaceName = "GigabitEthernet0/1",
            Description = "TO_ACCESS_SW1",
            Mode = SwitchportMode.Trunk,
            NativeVlan = 99,
            AllowedVlans = "10,20,30,99"
        });
        model.Interfaces.Add(new SwitchportConfig
        {
            InterfaceName = "GigabitEthernet0/2",
            Description = "TO_ACCESS_SW2",
            Mode = SwitchportMode.Trunk,
            NativeVlan = 99,
            AllowedVlans = "10,20,30,99"
        });

        return new ConfigPreset
        {
            Id = "builtin-core-l3",
            Name = "L3 Core / Distribution комутатор",
            Description = "Маршрутизація між SVI 10/20/30 (ip routing), Trunk аплінки до комутаторів доступу",
            Category = "Заводський",
            IsBuiltIn = true,
            Config = model
        };
    }

    private static ConfigPreset CreateBranchRouterPreset()
    {
        var model = new CiscoConfigModel
        {
            Role = DeviceRole.RouterL3
        };
        model.Security.Hostname = "RTR-BRANCH-01";
        model.Security.DomainName = "corp.local";
        model.Security.AdminUsername = "admin";
        model.Security.AdminPassword = "cisco";
        model.Security.EnableSecret = "cisco";

        model.SubInterfaces.Clear();
        model.SubInterfaces.Add(new RouterSubInterface
        {
            ParentInterface = "GigabitEthernet0/0/0",
            SubId = 10,
            VlanId = 10,
            IpAddress = "192.168.10.1",
            SubnetMask = "255.255.255.0",
            Description = "MANAGEMENT_GW"
        });
        model.SubInterfaces.Add(new RouterSubInterface
        {
            ParentInterface = "GigabitEthernet0/0/0",
            SubId = 20,
            VlanId = 20,
            IpAddress = "192.168.20.1",
            SubnetMask = "255.255.255.0",
            Description = "USERS_LAN_GW"
        });

        model.DhcpPools.Clear();
        model.DhcpPools.Add(new DhcpPoolConfig
        {
            PoolName = "BRANCH_USERS",
            Network = "192.168.20.0",
            SubnetMask = "255.255.255.0",
            DefaultRouter = "192.168.20.1",
            DnsServer = "8.8.8.8 1.1.1.1",
            DomainName = "corp.local",
            ExcludedStartIp = "192.168.20.1",
            ExcludedEndIp = "192.168.20.20"
        });

        model.Wan.InterfaceName = "GigabitEthernet0/0/1";
        model.Wan.Description = "ISP_INTERNET";
        model.Wan.UseDhcpClient = true;
        model.Wan.EnableNatOutside = true;

        model.Nat.Enabled = true;
        model.Nat.InternalSubnet = "192.168.0.0";
        model.Nat.InternalWildcard = "0.0.255.255";
        model.Nat.OutsideInterface = "GigabitEthernet0/0/1";
        model.Nat.UseOverload = true;

        return new ConfigPreset
        {
            Id = "builtin-branch-router",
            Name = "Маршрутизатор філії (Branch Router)",
            Description = "Саб-інтерфейси 802.1Q (Router-on-a-stick), DHCP пул, WAN DHCP клієнт, NAT Overload (PAT)",
            Category = "Заводський",
            IsBuiltIn = true,
            Config = model
        };
    }

    private static CiscoConfigModel CloneConfig(CiscoConfigModel source)
    {
        var json = JsonSerializer.Serialize(source, JsonOptions);
        return JsonSerializer.Deserialize<CiscoConfigModel>(json, JsonOptions) ?? new CiscoConfigModel();
    }
}
