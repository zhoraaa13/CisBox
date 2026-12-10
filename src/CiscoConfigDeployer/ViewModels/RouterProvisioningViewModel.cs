using System.Collections.ObjectModel;
using CiscoConfigDeployer.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CiscoConfigDeployer.ViewModels;

public partial class RouterProvisioningViewModel : ViewModelBase
{
    private readonly CiscoConfigModel _config;

    public CiscoConfigModel Config => _config;

    public ObservableCollection<string> AvailableInterfaces { get; } = [];

    // --- Поля для додавання саб-інтерфейсу (Router-on-a-Stick) ---
    [ObservableProperty]
    private string _newParentInterface = string.Empty;

    [ObservableProperty]
    private int _newSubId = 10;

    [ObservableProperty]
    private int _newSubVlan = 10;

    [ObservableProperty]
    private string _newSubIp = string.Empty;

    [ObservableProperty]
    private string _newSubMask = "255.255.255.0";

    [ObservableProperty]
    private string _newSubHelper = string.Empty;

    // --- Поля для додавання статичного маршруту ---
    [ObservableProperty]
    private string _newRoutePrefix = string.Empty;

    [ObservableProperty]
    private string _newRouteMask = "255.255.255.0";

    [ObservableProperty]
    private string _newRouteNextHop = string.Empty;

    public RouterProvisioningViewModel(CiscoConfigModel config)
    {
        _config = config;
    }

    [RelayCommand]
    public void AddSubInterface()
    {
        if (string.IsNullOrWhiteSpace(NewParentInterface) || string.IsNullOrWhiteSpace(NewSubIp))
            return;

        _config.SubInterfaces.Add(new RouterSubInterface
        {
            ParentInterface = NewParentInterface.Trim(),
            SubId = NewSubId,
            VlanId = NewSubVlan,
            IpAddress = NewSubIp.Trim(),
            SubnetMask = NewSubMask.Trim(),
            Description = $"SUBIF_VLAN_{NewSubVlan}",
            HelperAddress = string.IsNullOrWhiteSpace(NewSubHelper) ? null : NewSubHelper.Trim()
        });

        NewSubId += 10;
        NewSubVlan += 10;
    }

    [RelayCommand]
    public void RemoveSubInterface(RouterSubInterface? sub)
    {
        if (sub != null)
        {
            _config.SubInterfaces.Remove(sub);
        }
    }

    [RelayCommand]
    public void AddStaticRoute()
    {
        if (string.IsNullOrWhiteSpace(NewRoutePrefix) || string.IsNullOrWhiteSpace(NewRouteNextHop))
            return;

        _config.StaticRoutes.Add(new StaticRouteItem
        {
            DestinationPrefix = NewRoutePrefix.Trim(),
            SubnetMask = NewRouteMask.Trim(),
            NextHopOrInterface = NewRouteNextHop.Trim()
        });
    }

    [RelayCommand]
    public void RemoveStaticRoute(StaticRouteItem? route)
    {
        if (route != null)
        {
            _config.StaticRoutes.Remove(route);
        }
    }
}
