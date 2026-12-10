using CiscoConfigDeployer.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CiscoConfigDeployer.ViewModels;

public partial class DhcpProvisioningViewModel : ViewModelBase
{
    private readonly CiscoConfigModel _config;

    public CiscoConfigModel Config => _config;

    [ObservableProperty]
    private string _newPoolName = string.Empty;

    [ObservableProperty]
    private string _newPoolNetwork = string.Empty;

    [ObservableProperty]
    private string _newPoolMask = "255.255.255.0";

    [ObservableProperty]
    private string _newPoolGateway = string.Empty;

    [ObservableProperty]
    private string _newPoolDns = string.Empty;

    [ObservableProperty]
    private string _newPoolExcludedStart = string.Empty;

    [ObservableProperty]
    private string _newPoolExcludedEnd = string.Empty;

    public DhcpProvisioningViewModel(CiscoConfigModel config)
    {
        _config = config;
    }

    [RelayCommand]
    public void AddPool()
    {
        if (string.IsNullOrWhiteSpace(NewPoolName) || string.IsNullOrWhiteSpace(NewPoolNetwork))
            return;

        _config.DhcpPools.Add(new DhcpPoolConfig
        {
            PoolName = NewPoolName.Trim(),
            Network = NewPoolNetwork.Trim(),
            SubnetMask = NewPoolMask.Trim(),
            DefaultRouter = NewPoolGateway.Trim(),
            DnsServer = NewPoolDns.Trim(),
            ExcludedStartIp = string.IsNullOrWhiteSpace(NewPoolExcludedStart) ? null : NewPoolExcludedStart.Trim(),
            ExcludedEndIp = string.IsNullOrWhiteSpace(NewPoolExcludedEnd) ? null : NewPoolExcludedEnd.Trim()
        });

        NewPoolName = "NEW_POOL";
    }

    [RelayCommand]
    public void RemovePool(DhcpPoolConfig? pool)
    {
        if (pool != null)
        {
            _config.DhcpPools.Remove(pool);
        }
    }
}
