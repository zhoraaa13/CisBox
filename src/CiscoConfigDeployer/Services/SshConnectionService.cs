using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;
using Renci.SshNet;

namespace CiscoConfigDeployer.Services;

/// <summary>
/// Реалізація віддаленого термінального підключення по протоколу SSH v2 за допомогою SSH.NET.
/// Працює через інтерактивний ShellStream (емуляція VT100/xterm).
/// </summary>
public sealed class SshConnectionService : ISshConnectionService
{
    private SshClient? _client;
    private ShellStream? _shellStream;
    private CancellationTokenSource? _readCts;
    private Task? _readTask;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private bool _disposed;

    public bool IsConnected => _client is { IsConnected: true } && _shellStream != null;
    public string ConnectionDescription => _client != null && _client.IsConnected
        ? $"{_client.ConnectionInfo.Username}@{_client.ConnectionInfo.Host}:{_client.ConnectionInfo.Port} (SSH)"
        : "Не підключено";

    public event EventHandler<string>? DataReceived;
    public event EventHandler<bool>? ConnectionStateChanged;

    public async Task ConnectAsync(SshConfig config, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsConnected)
            await DisconnectAsync();

        if (string.IsNullOrWhiteSpace(config.Host))
            throw new ArgumentException("Не вказано IP-адресу або хост для підключення.", nameof(config));

        try
        {
            ConnectionInfo connInfo;
            if (config.AuthMethod == SshAuthMethod.PrivateKey && File.Exists(config.PrivateKeyPath))
            {
                var keyFile = string.IsNullOrEmpty(config.Passphrase)
                    ? new PrivateKeyFile(config.PrivateKeyPath)
                    : new PrivateKeyFile(config.PrivateKeyPath, config.Passphrase);

                connInfo = new PrivateKeyConnectionInfo(config.Host, config.Port, config.Username, keyFile)
                {
                    Timeout = TimeSpan.FromSeconds(10)
                };
            }
            else
            {
                connInfo = new PasswordConnectionInfo(config.Host, config.Port, config.Username, config.Password)
                {
                    Timeout = TimeSpan.FromSeconds(10)
                };
            }

            var client = new SshClient(connInfo);

            await Task.Run(() => client.Connect(), cancellationToken);

            // Створюємо псевдотермінал для повноцінної інтерактивної роботи з Cisco IOS
            var shell = client.CreateShellStream("vt100", 120, 40, 800, 600, 4096);

            _client = client;
            _shellStream = shell;
            _readCts = new CancellationTokenSource();

            _readTask = Task.Run(() => ReadLoopAsync(_readCts.Token), CancellationToken.None);

            ConnectionStateChanged?.Invoke(this, true);
        }
        catch (Exception ex)
        {
            await CleanupAsync();
            throw new InvalidOperationException($"Помилка встановлення SSH з'єднання з {config.Host}: {ex.Message}", ex);
        }
    }

    public async Task SendAsync(string data)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!IsConnected || _shellStream == null)
            throw new InvalidOperationException("SSH підключення не встановлено.");

        await _writeLock.WaitAsync();
        try
        {
            byte[] bytes = Encoding.ASCII.GetBytes(data);
            _shellStream.Write(bytes, 0, bytes.Length);
            _shellStream.Flush();
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task SendLineAsync(string line)
    {
        await SendAsync(line + "\r\n");
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        byte[] buffer = new byte[4096];

        while (!ct.IsCancellationRequested && IsConnected && _shellStream != null)
        {
            try
            {
                int bytesRead = await _shellStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct);
                if (bytesRead > 0)
                {
                    string text = Encoding.ASCII.GetString(buffer, 0, bytesRead);
                    if (text.Contains('\0'))
                        text = text.Replace("\0", string.Empty);

                    if (!string.IsNullOrEmpty(text))
                        DataReceived?.Invoke(this, text);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception)
            {
                break;
            }
        }

        if (IsConnected)
        {
            _ = Task.Run(async () => await DisconnectAsync(), CancellationToken.None);
        }
    }

    public async Task DisconnectAsync()
    {
        if (!IsConnected && _client == null)
            return;

        await CleanupAsync();
        ConnectionStateChanged?.Invoke(this, false);
    }

    private async Task CleanupAsync()
    {
        if (_readCts != null)
        {
            try { _readCts.Cancel(); } catch { }
        }

        if (_readTask != null)
        {
            try { await _readTask.WaitAsync(TimeSpan.FromMilliseconds(500)); } catch { }
            _readTask = null;
        }

        if (_shellStream != null)
        {
            try { _shellStream.Close(); _shellStream.Dispose(); } catch { }
            _shellStream = null;
        }

        if (_client != null)
        {
            try
            {
                if (_client.IsConnected)
                    _client.Disconnect();
                _client.Dispose();
            }
            catch { }
            _client = null;
        }

        _readCts?.Dispose();
        _readCts = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        await DisconnectAsync();
        _writeLock.Dispose();
    }
}
