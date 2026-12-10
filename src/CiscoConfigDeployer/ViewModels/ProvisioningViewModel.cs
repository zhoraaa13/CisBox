using System;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services;
using CiscoConfigDeployer.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CiscoConfigDeployer.ViewModels;

public partial class ProvisioningViewModel : ViewModelBase
{
    private readonly IPresetManagerService _presetManager;
    private readonly SemaphoreSlim _presetsLock = new(1, 1);

    [ObservableProperty]
    private CiscoConfigModel _model = new();

    public ObservableCollection<ConfigPreset> Presets { get; } = [];

    public ObservableCollection<string> AvailableInterfaces { get; } = [];

    [ObservableProperty]
    private ConfigPreset? _selectedPreset;

    [ObservableProperty]
    private string _newPresetName = string.Empty;

    [ObservableProperty]
    private string _presetStatusMessage = string.Empty;

    public int SelectedRoleIndex
    {
        get => Model.Role == DeviceRole.RouterL3 ? 1 : 0;
        set
        {
            if (value == 1)
                Model.Role = DeviceRole.RouterL3;
            else
                Model.Role = DeviceRole.SwitchL2;
            OnPropertyChanged();
        }
    }

    // --- Валідація Hostname ---
    [ObservableProperty]
    private string _hostnameValidationError = string.Empty;

    // --- Шаблони банера MOTD ---
    public string[] BannerPresets { get; } =
    [
        "Попереджувальний (За замовчуванням)",
        "Суворий юридичний (Strict Corporate)",
        "Лабораторний стенд (Lab / Testing)",
        "Власний текст (Custom)"
    ];

    [ObservableProperty]
    private int _selectedBannerPresetIndex = 0;

    // --- Поля для додавання нового VLAN ---
    [ObservableProperty]
    private int _newVlanId = 10;

    [ObservableProperty]
    private string _newVlanName = string.Empty;

    [ObservableProperty]
    private string _newVlanSviIp = string.Empty;

    [ObservableProperty]
    private string _newVlanSubnetMask = "255.255.255.0";

    // --- Поля для додавання нового інтерфейсу ---
    [ObservableProperty]
    private string _newInterfaceName = string.Empty;

    [ObservableProperty]
    private string _newInterfaceDesc = string.Empty;

    [ObservableProperty]
    private SwitchportMode _newInterfaceMode = SwitchportMode.Access;

    [ObservableProperty]
    private int _newInterfaceVlan = 10;

    // --- Поля для додавання діапазону портів (interface range) ---
    [ObservableProperty]
    private string _newRangeString = string.Empty;

    [ObservableProperty]
    private string _newRangeDesc = string.Empty;

    [ObservableProperty]
    private int _newRangeVlan = 10;

    [RelayCommand]
    public void ClearConfiguration()
    {
        Model.ClearToBlank();
        SelectedBannerPresetIndex = 0;
        SelectedRoleIndex = 0;
        NewVlanId = 10;
        NewVlanName = string.Empty;
        NewVlanSviIp = string.Empty;
        NewInterfaceName = string.Empty;
        NewInterfaceDesc = string.Empty;
        NewRangeString = string.Empty;
        NewRangeDesc = string.Empty;
        PresetStatusMessage = "Конфігурацію повністю очищено (чистий аркуш).";
    }

    public ProvisioningViewModel(IPresetManagerService? presetManager = null)
    {
        _presetManager = presetManager ?? new PresetManagerService();
        ValidateHostname(Model.Security.Hostname);

        // Синхронна початкова ініціалізація заводськими шаблонами
        foreach (var p in _presetManager.GetBuiltInPresets())
        {
            Presets.Add(p);
        }
        SelectedPreset = Presets.Count > 0 ? Presets[0] : null;

        _ = LoadPresetsAsync();
    }

    [RelayCommand]
    public async Task LoadPresetsAsync()
    {
        await _presetsLock.WaitAsync();
        try
        {
            var list = await _presetManager.GetAllPresetsAsync();
            Presets.Clear();
            foreach (var p in list)
            {
                Presets.Add(p);
            }

            if (SelectedPreset == null && Presets.Count > 0)
            {
                SelectedPreset = Presets[0];
            }
        }
        catch (Exception ex)
        {
            PresetStatusMessage = $"Помилка завантаження пресетів: {ex.Message}";
        }
        finally
        {
            _presetsLock.Release();
        }
    }

    [RelayCommand]
    public void ApplySelectedPreset()
    {
        if (SelectedPreset?.Config == null)
            return;

        ApplyModel(SelectedPreset.Config);
        PresetStatusMessage = $"Застосовано: {SelectedPreset.Name}";
    }

    [RelayCommand]
    public async Task SaveCurrentAsPresetAsync()
    {
        if (string.IsNullOrWhiteSpace(NewPresetName))
        {
            PresetStatusMessage = "Вкажіть назву нового пресету!";
            return;
        }

        try
        {
            var saved = await _presetManager.SavePresetAsync(NewPresetName, $"Створено {DateTime.Now:yyyy-MM-dd HH:mm}", Model);
            NewPresetName = string.Empty;
            await LoadPresetsAsync();
            SelectedPreset = Presets.FirstOrDefault(p => p.Id == saved.Id);
            PresetStatusMessage = $"Пресет '{saved.Name}' успішно збережено!";
        }
        catch (Exception ex)
        {
            PresetStatusMessage = $"Помилка збереження: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task DeleteSelectedPresetAsync()
    {
        if (SelectedPreset == null)
            return;

        if (SelectedPreset.IsBuiltIn)
        {
            PresetStatusMessage = "Неможливо видалити заводський шаблон!";
            return;
        }

        try
        {
            var name = SelectedPreset.Name;
            await _presetManager.DeletePresetAsync(SelectedPreset.Id);
            await LoadPresetsAsync();
            PresetStatusMessage = $"Пресет '{name}' видалено.";
        }
        catch (Exception ex)
        {
            PresetStatusMessage = $"Помилка видалення: {ex.Message}";
        }
    }

    public void ApplyModel(CiscoConfigModel? source)
    {
        if (source == null) return;
        Model.Role = source.Role;
        Model.DefaultGateway = source.DefaultGateway ?? "192.168.10.254";

        if (source.Security != null)
        {
            Model.Security.Hostname = source.Security.Hostname ?? "Device";
            Model.Security.DomainName = source.Security.DomainName ?? string.Empty;
            Model.Security.DisableDnsLookup = source.Security.DisableDnsLookup;
            Model.Security.EnableSecret = source.Security.EnableSecret ?? string.Empty;
            Model.Security.UseSha256Secret = source.Security.UseSha256Secret;
            Model.Security.AdminUsername = source.Security.AdminUsername ?? string.Empty;
            Model.Security.AdminPassword = source.Security.AdminPassword ?? string.Empty;
            Model.Security.AdminPrivilege = source.Security.AdminPrivilege;
            Model.Security.EnableSshV2 = source.Security.EnableSshV2;
            Model.Security.DisableTelnet = source.Security.DisableTelnet;
            Model.Security.ExecTimeoutMinutes = source.Security.ExecTimeoutMinutes;
            Model.Security.ExecTimeoutSeconds = source.Security.ExecTimeoutSeconds;
            Model.Security.LoggingSynchronous = source.Security.LoggingSynchronous;
            Model.Security.ServicePasswordEncryption = source.Security.ServicePasswordEncryption;
            Model.Security.BannerMotd = source.Security.BannerMotd ?? string.Empty;
        }

        if (source.Vlans != null)
        {
            Model.Vlans.Clear();
            foreach (var v in source.Vlans) Model.Vlans.Add(v);
        }

        if (source.Interfaces != null)
        {
            Model.Interfaces.Clear();
            foreach (var i in source.Interfaces) Model.Interfaces.Add(i);
        }

        if (source.Ranges != null)
        {
            Model.Ranges.Clear();
            foreach (var r in source.Ranges) Model.Ranges.Add(r);
        }

        if (source.DhcpSnooping != null)
        {
            Model.DhcpSnooping.Enabled = source.DhcpSnooping.Enabled;
            Model.DhcpSnooping.VlanList = source.DhcpSnooping.VlanList ?? string.Empty;
            Model.DhcpSnooping.TrustedInterface = source.DhcpSnooping.TrustedInterface ?? string.Empty;
        }

        if (source.DhcpPools != null)
        {
            Model.DhcpPools.Clear();
            foreach (var p in source.DhcpPools) Model.DhcpPools.Add(p);
        }

        if (source.SubInterfaces != null)
        {
            Model.SubInterfaces.Clear();
            foreach (var s in source.SubInterfaces) Model.SubInterfaces.Add(s);
        }

        if (source.Wan != null)
        {
            Model.Wan.InterfaceName = source.Wan.InterfaceName ?? string.Empty;
            Model.Wan.Description = source.Wan.Description ?? string.Empty;
            Model.Wan.UseDhcpClient = source.Wan.UseDhcpClient;
            Model.Wan.StaticIp = source.Wan.StaticIp;
            Model.Wan.StaticMask = source.Wan.StaticMask;
            Model.Wan.EnableNatOutside = source.Wan.EnableNatOutside;
        }

        if (source.Nat != null)
        {
            Model.Nat.Enabled = source.Nat.Enabled;
            Model.Nat.AclNumber = source.Nat.AclNumber;
            Model.Nat.InternalSubnet = source.Nat.InternalSubnet ?? string.Empty;
            Model.Nat.InternalWildcard = source.Nat.InternalWildcard ?? string.Empty;
            Model.Nat.OutsideInterface = source.Nat.OutsideInterface ?? string.Empty;
            Model.Nat.UseOverload = source.Nat.UseOverload;
        }

        if (source.StaticRoutes != null)
        {
            Model.StaticRoutes.Clear();
            foreach (var sr in source.StaticRoutes) Model.StaticRoutes.Add(sr);
        }

        if (source.Ospf != null)
        {
            Model.Ospf.Enabled = source.Ospf.Enabled;
            Model.Ospf.ProcessId = source.Ospf.ProcessId;
            Model.Ospf.RouterId = source.Ospf.RouterId ?? string.Empty;
            if (source.Ospf.Networks != null)
            {
                Model.Ospf.Networks.Clear();
                foreach (var n in source.Ospf.Networks) Model.Ospf.Networks.Add(n);
            }
        }

        ValidateHostname(Model.Security.Hostname);
        OnPropertyChanged(nameof(Model));
        OnPropertyChanged(nameof(SelectedRoleIndex));
        OnPropertyChanged(nameof(ActiveCredentialsSummary));
    }

    partial void OnSelectedBannerPresetIndexChanged(int value)
    {
        Model.Security.BannerMotd = value switch
        {
            0 => "************************************************************************\n" +
                 "* WARNING: UNAUTHORIZED ACCESS TO THIS DEVICE IS STRICTLY PROHIBITED.  *\n" +
                 "* ALL SESSIONS ARE MONITORED AND LOGGED.                               *\n" +
                 "* DISCONNECT IMMEDIATELY IF YOU ARE NOT AN AUTHORIZED ADMINISTRATOR!   *\n" +
                 "************************************************************************",

            1 => "########################################################################\n" +
                 "# AUTHORIZED ACCESS ONLY!                                              #\n" +
                 "# Unauthorized access is strictly prohibited and subject to criminal   #\n" +
                 "# and civil penalties under international and national laws.           #\n" +
                 "# Disconnect immediately if you are not an authorized engineer!        #\n" +
                 "########################################################################",

            2 => "------------------------------------------------------------------------\n" +
                 " Cisco Testing & Staging Environment Lab\n" +
                 " Caution: Configurations may be reset without prior notice.\n" +
                 "------------------------------------------------------------------------",

            _ => Model.Security.BannerMotd
        };
    }

    public void ValidateHostname(string hostname)
    {
        if (string.IsNullOrWhiteSpace(hostname))
        {
            HostnameValidationError = "Ім'я хоста не може бути порожнім";
        }
        else if (hostname.Contains(' '))
        {
            HostnameValidationError = "Ім'я хоста не повинно містити пробілів (замініть на '-' або '_')";
        }
        else if (!Regex.IsMatch(hostname, @"^[a-zA-Z0-9\-_]+$"))
        {
            HostnameValidationError = "Дозволені лише літери, цифри, дефіс та підкреслення";
        }
        else
        {
            HostnameValidationError = string.Empty;
        }
    }

    [RelayCommand]
    public void AddVlan()
    {
        if (NewVlanId < 1 || NewVlanId > 4094) return;

        Model.Vlans.Add(new VlanItem
        {
            VlanId = NewVlanId,
            Name = string.IsNullOrWhiteSpace(NewVlanName) ? $"VLAN{NewVlanId}" : NewVlanName.Trim(),
            SviIp = string.IsNullOrWhiteSpace(NewVlanSviIp) ? null : NewVlanSviIp.Trim(),
            SubnetMask = string.IsNullOrWhiteSpace(NewVlanSubnetMask) ? null : NewVlanSubnetMask.Trim()
        });

        NewVlanId++;
        NewVlanName = $"VLAN_{NewVlanId}";
    }

    [RelayCommand]
    public void RemoveVlan(VlanItem? vlan)
    {
        if (vlan != null) Model.Vlans.Remove(vlan);
    }

    [RelayCommand]
    public void AddInterface()
    {
        if (string.IsNullOrWhiteSpace(NewInterfaceName)) return;

        Model.Interfaces.Add(new SwitchportConfig
        {
            InterfaceName = NewInterfaceName.Trim(),
            Description = NewInterfaceDesc.Trim(),
            Mode = NewInterfaceMode,
            AccessVlan = NewInterfaceVlan,
            NativeVlan = 1,
            AllowedVlans = "all",
            PortFast = NewInterfaceMode == SwitchportMode.Access,
            BpduGuard = NewInterfaceMode == SwitchportMode.Access
        });
    }

    [RelayCommand]
    public void RemoveInterface(SwitchportConfig? iface)
    {
        if (iface != null) Model.Interfaces.Remove(iface);
    }

    [RelayCommand]
    public void AddRange()
    {
        if (string.IsNullOrWhiteSpace(NewRangeString)) return;

        Model.Ranges.Add(new InterfaceRangeConfig
        {
            RangeString = NewRangeString.Trim(),
            Description = NewRangeDesc.Trim(),
            Mode = SwitchportMode.Access,
            AccessVlan = NewRangeVlan,
            PortFast = true,
            BpduGuard = true,
            NoShutdown = true
        });
    }

    [RelayCommand]
    public void RemoveRange(InterfaceRangeConfig? range)
    {
        if (range != null) Model.Ranges.Remove(range);
    }

    [RelayCommand]
    public void SetLabDefaults()
    {
        Model.Security.AdminUsername = "admin";
        Model.Security.AdminPassword = "cisco123";
        Model.Security.EnableSecret = "cisco123";
        OnPropertyChanged(nameof(ActiveCredentialsSummary));
    }

    [RelayCommand]
    public void ClearCredentials()
    {
        Model.Security.AdminUsername = string.Empty;
        Model.Security.AdminPassword = string.Empty;
        Model.Security.EnableSecret = string.Empty;
        OnPropertyChanged(nameof(ActiveCredentialsSummary));
    }

    public string ActiveCredentialsSummary
    {
        get
        {
            var u = Model.Security.AdminUsername?.Trim();
            var p = Model.Security.AdminPassword?.Trim();
            var e = Model.Security.EnableSecret?.Trim();

            if (!string.IsNullOrEmpty(u) && !string.IsNullOrEmpty(p))
            {
                return $"👤 Логін: {u}  |  🔑 Пароль: {p}  |  🛡️ Enable: {(string.IsNullOrEmpty(e) ? "(немає)" : e)}";
            }
            if (string.IsNullOrEmpty(u) && !string.IsNullOrEmpty(p))
            {
                return $"🔑 Пароль консолі (без логіна): {p}  |  🛡️ Enable: {(string.IsNullOrEmpty(e) ? "(немає)" : e)}";
            }
            return $"🔓 Консоль відкрита без пароля (no login — нульовий ризик lockout)";
        }
    }
}
