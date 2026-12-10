using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;

namespace CiscoConfigDeployer.Services;

public sealed class SerialConnectionService : ISerialConnectionService
{
    private SerialPort? _serialPort;
    private CancellationTokenSource? _readCts;
    private Task? _readTask;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private bool _disposed;

    public bool IsConnected => _serialPort is { IsOpen: true };
    public string ConnectionDescription => _serialPort != null && _serialPort.IsOpen
        ? $"{_serialPort.PortName} @ {_serialPort.BaudRate} bps ({_serialPort.DataBits}{_serialPort.Parity.ToString()[0]}{_serialPort.StopBits})"
        : "Не підключено";

    public event EventHandler<string>? DataReceived;
    public event EventHandler<bool>? ConnectionStateChanged;

    public IReadOnlyList<string> GetAvailablePorts()
    {
        var ports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var p in SerialPort.GetPortNames())
            {
                if (!string.IsNullOrWhiteSpace(p))
                    ports.Add(p.Trim());
            }
        }
        catch { }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            try
            {
                if (Directory.Exists("/dev"))
                {
                    foreach (var usbPort in Directory.GetFiles("/dev", "ttyUSB*"))
                        ports.Add(usbPort);

                    foreach (var acmPort in Directory.GetFiles("/dev", "ttyACM*"))
                        ports.Add(acmPort);
                }
            }
            catch { }
        }

        if (ports.Count == 0)
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                ports.Add("COM1");
            else
                ports.Add("/dev/ttyUSB0");
        }

        return ports.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<int> AutoDetectBaudRateAsync(string portName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(portName))
            throw new ArgumentException("Не вказано порт.", nameof(portName));

        return await Task.Run(async () =>
        {
            int[] ratesToTest = [9600, 115200, 57600, 38400, 19200];

            foreach (var baud in ratesToTest)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    using var testPort = new SerialPort(portName, baud, Parity.None, 8, StopBits.One)
                    {
                        ReadTimeout = 400,
                        WriteTimeout = 400,
                        DtrEnable = true,
                        RtsEnable = true
                    };

                    testPort.Open();
                    try
                    {
                        testPort.DiscardInBuffer();
                        testPort.DiscardOutBuffer();

                        byte[] enterBytes = Encoding.ASCII.GetBytes("\r");
                        testPort.Write(enterBytes, 0, enterBytes.Length);

                        await Task.Delay(300, cancellationToken);

                        if (testPort.BytesToRead > 0)
                        {
                            byte[] buf = new byte[testPort.BytesToRead];
                            int read = testPort.Read(buf, 0, buf.Length);
                            string resp = Encoding.ASCII.GetString(buf, 0, read);

                            if (PromptPatterns.HasPrompt(resp) || ((resp.Contains('#') || resp.Contains('>')) && !resp.Contains('?') && !resp.Contains('\0')))
                            {
                                return baud;
                            }
                        }
                    }
                    finally
                    {
                        if (testPort.IsOpen)
                            testPort.Close();
                    }
                }
                catch
                {
                    // Продовжуємо тест наступної швидкості
                }
            }

            return 9600; // Стандартний fallback
        }, cancellationToken);
    }

    public async Task ConnectAsync(SerialPortConfig config, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsConnected)
            await DisconnectAsync();

        var port = new SerialPort(config.PortName)
        {
            BaudRate = config.BaudRate,
            DataBits = config.DataBits,
            Parity = config.Parity,
            StopBits = config.StopBits,
            Handshake = config.Handshake,
            ReadBufferSize = 131072, // 128 KB захист від переповнення при великих логах
            WriteBufferSize = 65536,
            ReadTimeout = 1000,
            WriteTimeout = 3000,
            Encoding = Encoding.ASCII
        };

        // Захист від InvalidOperationException: RtsEnable не можна встановлювати вручну, якщо увімкнено RequestToSend
        if (config.Handshake is not (Handshake.RequestToSend or Handshake.RequestToSendXOnXOff))
        {
            port.RtsEnable = true;
        }
        port.DtrEnable = true;

        // Відкриваємо порт у фоновому потоці, щоб UI ніколи не зависав
        await Task.Run(() =>
        {
            port.Open();
            try
            {
                port.DiscardInBuffer();
                port.DiscardOutBuffer();
            }
            catch { }
        }, cancellationToken);

        _serialPort = port;
        _readCts = new CancellationTokenSource();
        _readTask = Task.Run(() => ReadLoopAsync(_readCts.Token), CancellationToken.None);

        ConnectionStateChanged?.Invoke(this, true);
    }

    public async Task SendAsync(string data)
    {
        if (!IsConnected || _serialPort == null)
            throw new InvalidOperationException("Послідовний порт не підключено.");

        bool lockAcquired = await _writeLock.WaitAsync(TimeSpan.FromSeconds(3));
        if (!lockAcquired)
            throw new TimeoutException("Таймаут очікування доступу до послідовного порту.");

        try
        {
            var port = _serialPort;
            if (port == null || !port.IsOpen)
                throw new InvalidOperationException("Послідовний порт закрито.");

            byte[] bytes = Encoding.ASCII.GetBytes(data);
            await Task.Run(() =>
            {
                port.Write(bytes, 0, bytes.Length);
            });
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>
    /// Відправка рядка в консоль Cisco.
    /// Використовує тільки \r (CR) без \n, що є стандартом для консольних портів Cisco (PuTTY/minicom)
    /// та запобігає подвійному спрацьовуванню Enter в інтерактивних діалогах.
    /// </summary>
    public async Task SendLineAsync(string line) => await SendAsync(line + "\r");

    /// <summary>
    /// Відправка сигналу RS-232 BREAK (Space state) для виклику ROMMON / бутлоадера Cisco
    /// або скидання паролів у аварійних ситуаціях (Password Recovery).
    /// </summary>
    public async Task SendBreakAsync(int durationMs = 250)
    {
        if (!IsConnected || _serialPort == null)
            throw new InvalidOperationException("Послідовний порт не підключено.");

        bool lockAcquired = await _writeLock.WaitAsync(TimeSpan.FromSeconds(3));
        if (!lockAcquired)
            throw new TimeoutException("Таймаут очікування доступу до послідовного порту.");

        try
        {
            var port = _serialPort;
            if (port == null || !port.IsOpen)
                throw new InvalidOperationException("Послідовний порт закрито.");

            await Task.Run(async () =>
            {
                try
                {
                    port.BreakState = true;
                    await Task.Delay(Math.Clamp(durationMs, 50, 2000));
                }
                finally
                {
                    try { port.BreakState = false; } catch { }
                }
            });
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>
    /// Неблокуючий цикл зчитування даних із послідовного порту.
    /// Перевіряє наявність байтів у буфері через BytesToRead, що повністю усуває
    /// зависання та дедлоки close() у середовищі Linux.
    /// </summary>
    private async Task ReadLoopAsync(CancellationToken ct)
    {
        byte[] buffer = new byte[4096];

        while (!ct.IsCancellationRequested && IsConnected)
        {
            try
            {
                var port = _serialPort;
                if (port == null || !port.IsOpen)
                    break;

                int bytesToRead = 0;
                try
                {
                    bytesToRead = port.BytesToRead;
                }
                catch
                {
                    break;
                }

                if (bytesToRead > 0)
                {
                    int toRead = Math.Min(bytesToRead, buffer.Length);
                    int bytesRead = port.Read(buffer, 0, toRead);
                    if (bytesRead > 0)
                    {
                        string text = Encoding.ASCII.GetString(buffer, 0, bytesRead);
                        if (text.Contains('\0'))
                            text = text.Replace("\0", string.Empty);

                        if (!string.IsNullOrEmpty(text))
                            DataReceived?.Invoke(this, text);
                    }
                }
                else
                {
                    await Task.Delay(25, ct);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (TimeoutException) { }
            catch (IOException) { break; }
            catch { break; }
        }

        if (IsConnected)
            _ = Task.Run(async () => await DisconnectAsync(), CancellationToken.None);
    }

    public async Task DisconnectAsync()
    {
        if (!IsConnected && _serialPort == null) return;
        await CleanupAsync();
        ConnectionStateChanged?.Invoke(this, false);
    }

    private async Task CleanupAsync()
    {
        _readCts?.Cancel();
        if (_readTask != null)
        {
            try { await _readTask.WaitAsync(TimeSpan.FromMilliseconds(400)); } catch { }
            _readTask = null;
        }

        await Task.Run(() =>
        {
            if (_serialPort != null)
            {
                try
                {
                    if (_serialPort.IsOpen)
                    {
                        _serialPort.DiscardInBuffer();
                        _serialPort.DiscardOutBuffer();
                        _serialPort.Close();
                    }
                    _serialPort.Dispose();
                }
                catch { }
                _serialPort = null;
            }
        });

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
