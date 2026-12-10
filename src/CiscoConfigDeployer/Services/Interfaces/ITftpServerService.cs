using System;
using System.Threading.Tasks;

namespace CiscoConfigDeployer.Services.Interfaces;

public interface ITftpServerService : IAsyncDisposable
{
    bool IsRunning { get; }
    int Port { get; }
    string RootDirectory { get; set; }
    event EventHandler<string>? LogMessageReceived;
    Task StartAsync(int port = 69);
    Task StopAsync();
}
