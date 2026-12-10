using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CiscoConfigDeployer.Services;
using CiscoConfigDeployer.ViewModels;
using CiscoConfigDeployer.Views;

namespace CiscoConfigDeployer;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Ініціалізація сервісів зв'язку та автоматизації
            var serialService = new SerialConnectionService();
            var sshService = new SshConnectionService();
            var configGenerator = new CiscoConfigGenerator();
            var deployerService = new CiscoDeployerService();
            var auditService = new CiscoAuditService();
            var tftpService = new EmbeddedTftpServer();
            var sshSessionManager = new SshSessionManager();
            var sshBulkRunner = new SshBulkRunnerService();
            var sshSubnetScanner = new SshSubnetScannerService();
            var scpFileManager = new ScpFileManagerService();
            var cdpDiscoveryService = new CdpDiscoveryService();
            var presetManagerService = new PresetManagerService();

            // Ініціалізація ViewModels
            var connectionVm = new ConnectionViewModel(serialService, sshService);
            var provisioningVm = new ProvisioningViewModel(presetManagerService);
            var routerVm = new RouterProvisioningViewModel(provisioningVm.Model);
            var dhcpVm = new DhcpProvisioningViewModel(provisioningVm.Model);
            var tftpVm = new TftpServerViewModel(tftpService);
            var batchVm = new BatchProvisioningViewModel();
            var terminalVm = new TerminalViewModel();
            var sshHubVm = new SshHubViewModel(sshSessionManager, sshBulkRunner, sshSubnetScanner, scpFileManager);
            var neighborsVm = new NeighborsViewModel(cdpDiscoveryService);

            var mainVm = new MainWindowViewModel(
                connectionVm,
                provisioningVm,
                routerVm,
                dhcpVm,
                tftpVm,
                batchVm,
                terminalVm,
                sshHubVm,
                neighborsVm,
                configGenerator,
                deployerService,
                auditService);

            var mainWindow = new MainWindow
            {
                DataContext = mainVm
            };

            mainVm.CopyToClipboardAction = async (text) =>
            {
                if (mainWindow.Clipboard != null)
                {
                    await mainWindow.Clipboard.SetTextAsync(text);
                }
            };

            desktop.MainWindow = mainWindow;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
