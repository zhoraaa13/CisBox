using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Services.Interfaces;

namespace CiscoConfigDeployer.Services;

/// <summary>
/// Повністю керований вбудований TFTP-сервер (RFC 1350) на C# для заливки прошивок IOS (.bin)
/// та отримання резервних копій конфігурацій безпосередньо з пристрою Cisco (copy run tftp:).
/// </summary>
public sealed class EmbeddedTftpServer : ITftpServerService
{
    private UdpClient? _listener;
    private CancellationTokenSource? _serverCts;
    private Task? _listenerTask;
    private bool _disposed;

    public bool IsRunning => _listener != null;
    public int Port { get; private set; } = 69;
    public string RootDirectory { get; set; }

    public event EventHandler<string>? LogMessageReceived;

    public EmbeddedTftpServer()
    {
        RootDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini", "antigravity", "scratch", "tftp_root");

        if (!Directory.Exists(RootDirectory))
        {
            Directory.CreateDirectory(RootDirectory);
        }
    }

    public Task StartAsync(int port = 69)
    {
        if (IsRunning) return Task.CompletedTask;

        Port = port;
        try
        {
            _listener = new UdpClient(new IPEndPoint(IPAddress.Any, Port));
        }
        catch (SocketException ex)
        {
            // Якщо порт 69 зайнятий або вимагає root-прав, запускаємо на альтернативному
            Port = 6969;
            LogMessage($"[TFTP УВАГА] Не вдалося прив'язати порт 69 ({ex.Message}).");
            LogMessage("[TFTP ПІДКАЗКА] У Linux порт 69 вимагає root-прав. Щоб дозволити роботу без sudo, виконайте:");
            LogMessage("  sudo setcap 'cap_net_bind_service=+ep' <шлях_до_CiscoConfigDeployer>");
            LogMessage($"[TFTP] Тимчасовий запуск на порті {Port} (Cisco 'copy run tftp:' використовує порт 69 за замовчуванням).");
            _listener = new UdpClient(new IPEndPoint(IPAddress.Any, Port));
        }

        _serverCts = new CancellationTokenSource();
        _listenerTask = Task.Run(() => ListenLoopAsync(_serverCts.Token));

        LogMessage($"[TFTP] Сервер успішно запущено на порті {Port}. Коренева папка: {RootDirectory}");
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        if (!IsRunning) return;

        _serverCts?.Cancel();
        _listener?.Close();
        _listener?.Dispose();
        _listener = null;

        if (_listenerTask != null)
        {
            try { await _listenerTask.WaitAsync(TimeSpan.FromMilliseconds(500)); } catch { }
            _listenerTask = null;
        }

        _serverCts?.Dispose();
        _serverCts = null;

        LogMessage("[TFTP] Сервер зупинено.");
    }

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener != null)
        {
            try
            {
                var result = await _listener.ReceiveAsync(ct);
                _ = Task.Run(() => HandleClientRequestAsync(result.Buffer, result.RemoteEndPoint), CancellationToken.None);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    LogMessage($"[TFTP Помилка] {ex.Message}");
                }
                break;
            }
        }
    }

    private async Task HandleClientRequestAsync(byte[] requestPacket, IPEndPoint clientEp)
    {
        if (requestPacket.Length < 4) return;

        ushort opcode = (ushort)((requestPacket[0] << 8) | requestPacket[1]);
        var (filename, mode, options) = ParseTftpRequest(requestPacket);

        if (string.IsNullOrWhiteSpace(filename)) return;

        // Захист від Path Traversal
        filename = Path.GetFileName(filename);
        string fullPath = Path.Combine(RootDirectory, filename);

        using var sessionClient = new UdpClient(); // Новий сокет на випадковому порту (TID)

        // Перевіряємо опцію blksize (RFC 2348)
        int blockSize = 512;
        var negotiatedOptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (options.TryGetValue("blksize", out var blksizeStr) && int.TryParse(blksizeStr, out var requestedBlockSize))
        {
            // Обмежуємо розмір блоку від 512 до 8192 байт
            blockSize = Math.Clamp(requestedBlockSize, 512, 8192);
            negotiatedOptions["blksize"] = blockSize.ToString();
        }

        if (opcode == 1) // RRQ - Read Request (пристрій завантажує файл із сервера)
        {
            LogMessage($"[TFTP RRQ] Запит на читання '{filename}' від {clientEp.Address} (blksize: {blockSize})");
            if (!File.Exists(fullPath))
            {
                await SendErrorPacketAsync(sessionClient, clientEp, 1, "File not found");
                LogMessage($"[TFTP Помилка] Файл '{filename}' не знайдено в кореневій папці.");
                return;
            }

            if (options.ContainsKey("tsize"))
            {
                var fi = new FileInfo(fullPath);
                negotiatedOptions["tsize"] = fi.Length.ToString();
            }

            bool hasOptions = negotiatedOptions.Count > 0;
            if (hasOptions)
            {
                byte[] oack = BuildOackPacket(negotiatedOptions);
                await sessionClient.SendAsync(oack, oack.Length, clientEp);
            }

            await SendFileAsync(sessionClient, clientEp, fullPath, blockSize, hasOptions);
        }
        else if (opcode == 2) // WRQ - Write Request (пристрій завантажує файл на сервер, напр. copy run tftp:)
        {
            LogMessage($"[TFTP WRQ] Запит на запис '{filename}' від {clientEp.Address} (blksize: {blockSize})");

            bool hasOptions = negotiatedOptions.Count > 0;
            if (hasOptions)
            {
                byte[] oack = BuildOackPacket(negotiatedOptions);
                await sessionClient.SendAsync(oack, oack.Length, clientEp);
            }

            await ReceiveFileAsync(sessionClient, clientEp, fullPath, blockSize, hasOptions);
        }
    }

    internal static (string filename, string mode, Dictionary<string, string> options) ParseTftpRequest(byte[] packet)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int offset = 2; // пропускаємо 2 байти opcode

        int null1 = Array.IndexOf(packet, (byte)0, offset);
        if (null1 == -1) return (string.Empty, string.Empty, options);
        string filename = Encoding.ASCII.GetString(packet, offset, null1 - offset);
        offset = null1 + 1;

        int null2 = Array.IndexOf(packet, (byte)0, offset);
        if (null2 == -1) return (filename, string.Empty, options);
        string mode = Encoding.ASCII.GetString(packet, offset, null2 - offset);
        offset = null2 + 1;

        // Зчитуємо пари опцій (RFC 2347 / 2348)
        while (offset < packet.Length)
        {
            int optNameNull = Array.IndexOf(packet, (byte)0, offset);
            if (optNameNull == -1) break;
            string optName = Encoding.ASCII.GetString(packet, offset, optNameNull - offset);
            offset = optNameNull + 1;

            int optValNull = Array.IndexOf(packet, (byte)0, offset);
            if (optValNull == -1) break;
            string optVal = Encoding.ASCII.GetString(packet, offset, optValNull - offset);
            offset = optValNull + 1;

            if (!string.IsNullOrEmpty(optName))
                options[optName] = optVal;
        }

        return (filename, mode, options);
    }

    internal static byte[] BuildOackPacket(Dictionary<string, string> negotiatedOptions)
    {
        using var ms = new MemoryStream();
        ms.WriteByte(0);
        ms.WriteByte(6); // Opcode 6 = OACK

        foreach (var kvp in negotiatedOptions)
        {
            var nameBytes = Encoding.ASCII.GetBytes(kvp.Key);
            var valBytes = Encoding.ASCII.GetBytes(kvp.Value);
            ms.Write(nameBytes, 0, nameBytes.Length);
            ms.WriteByte(0);
            ms.Write(valBytes, 0, valBytes.Length);
            ms.WriteByte(0);
        }

        return ms.ToArray();
    }

    private async Task SendFileAsync(UdpClient socket, IPEndPoint clientEp, string filePath, int blockSize, bool expectOackAck)
    {
        try
        {
            using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, blockSize, useAsync: true);
            byte[] fileChunk = new byte[blockSize];
            ushort blockNum = 1;

            if (expectOackAck)
            {
                // Очікуємо ACK 0 на наш OACK перед відправкою блоку 1
                bool oackAcked = false;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    var receiveTask = socket.ReceiveAsync();
                    var timeoutTask = Task.Delay(2000);
                    var completed = await Task.WhenAny(receiveTask, timeoutTask);
                    if (completed == receiveTask)
                    {
                        var res = await receiveTask;
                        if (res.Buffer.Length >= 4 && res.Buffer[1] == 4) // ACK opcode
                        {
                            ushort ackBlock = (ushort)((res.Buffer[2] << 8) | res.Buffer[3]);
                            if (ackBlock == 0)
                            {
                                oackAcked = true;
                                break;
                            }
                        }
                    }
                }

                if (!oackAcked)
                {
                    LogMessage($"[TFTP] Клієнт {clientEp.Address} не відповів на OACK. Переривання.");
                    return;
                }
            }

            while (true)
            {
                int bytesRead = await fileStream.ReadAsync(fileChunk.AsMemory(0, blockSize));

                byte[] dataPacket = new byte[4 + bytesRead];
                dataPacket[0] = 0; dataPacket[1] = 3; // Opcode DATA (3)
                dataPacket[2] = (byte)(blockNum >> 8);
                dataPacket[3] = (byte)(blockNum & 0xFF);
                if (bytesRead > 0)
                {
                    Array.Copy(fileChunk, 0, dataPacket, 4, bytesRead);
                }

                bool ackReceived = false;
                for (int retry = 0; retry < 3; retry++)
                {
                    await socket.SendAsync(dataPacket, dataPacket.Length, clientEp);

                    var ackTask = socket.ReceiveAsync();
                    var timeoutTask = Task.Delay(2000);
                    var completed = await Task.WhenAny(ackTask, timeoutTask);

                    if (completed == ackTask)
                    {
                        var ackResult = await ackTask;
                        if (ackResult.Buffer.Length >= 4 && ackResult.Buffer[1] == 4) // ACK opcode
                        {
                            ushort ackBlock = (ushort)((ackResult.Buffer[2] << 8) | ackResult.Buffer[3]);
                            if (ackBlock == blockNum)
                            {
                                ackReceived = true;
                                break;
                            }
                        }
                    }
                    else
                    {
                        LogMessage($"[TFTP Повтор] Ретрансмісія блоку {blockNum} до {clientEp.Address} (спроба {retry + 1}/3)");
                    }
                }

                if (!ackReceived)
                {
                    LogMessage($"[TFTP Таймаут] Переривання передачі: клієнт {clientEp.Address} не відповів на блок {blockNum} після 3 спроб.");
                    break;
                }

                unchecked { blockNum++; }

                if (bytesRead < blockSize)
                {
                    break; // Останній блок передано
                }
            }

            LogMessage($"[TFTP Успіх] Файл '{Path.GetFileName(filePath)}' ({fileStream.Length} байт) успішно передано на пристрій.");
        }
        catch (Exception ex)
        {
            LogMessage($"[TFTP Помилка передачі] {ex.Message}");
        }
    }

    private async Task ReceiveFileAsync(UdpClient socket, IPEndPoint clientEp, string destinationPath, int blockSize, bool isOack)
    {
        try
        {
            using var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, blockSize, useAsync: true);
            ushort expectedBlock = 1;

            if (!isOack)
            {
                // Відправляємо початковий ACK 0 для початку передачі без опцій
                byte[] initialAck = [0, 4, 0, 0];
                await socket.SendAsync(initialAck, initialAck.Length, clientEp);
            }

            while (true)
            {
                byte[]? receivedData = null;

                for (int retry = 0; retry < 3; retry++)
                {
                    var receiveTask = socket.ReceiveAsync();
                    var timeoutTask = Task.Delay(5000);
                    var completed = await Task.WhenAny(receiveTask, timeoutTask);

                    if (completed == receiveTask)
                    {
                        var dataResult = await receiveTask;
                        receivedData = dataResult.Buffer;
                        break;
                    }
                    else
                    {
                        LogMessage($"[TFTP Повтор] Очікування даних блоку {expectedBlock} від {clientEp.Address} (спроба {retry + 1}/3)");
                    }
                }

                if (receivedData == null || receivedData.Length < 4)
                {
                    LogMessage($"[TFTP Таймаут] Переривання отримання файлу від {clientEp.Address} (таймаут)");
                    break;
                }

                if (receivedData[1] == 3) // DATA opcode
                {
                    ushort block = (ushort)((receivedData[2] << 8) | receivedData[3]);
                    if (block == expectedBlock)
                    {
                        int dataLength = receivedData.Length - 4;
                        if (dataLength > 0)
                        {
                            await fileStream.WriteAsync(receivedData.AsMemory(4, dataLength));
                        }

                        // Відправляємо ACK
                        byte[] ack = [0, 4, receivedData[2], receivedData[3]];
                        await socket.SendAsync(ack, ack.Length, clientEp);

                        unchecked { expectedBlock++; }
                        if (dataLength < blockSize) break; // Останній пакет
                    }
                    else if (block == (ushort)(expectedBlock - 1))
                    {
                        // Дублікат попереднього блоку через затримку мережі — повторюємо ACK
                        byte[] dupAck = [0, 4, receivedData[2], receivedData[3]];
                        await socket.SendAsync(dupAck, dupAck.Length, clientEp);
                    }
                }
            }

            LogMessage($"[TFTP Збережено] Отримано файл: {Path.GetFileName(destinationPath)} ({fileStream.Length} байт)");
        }
        catch (Exception ex)
        {
            LogMessage($"[TFTP Помилка запису] {ex.Message}");
        }
    }

    private static async Task SendErrorPacketAsync(UdpClient socket, IPEndPoint clientEp, ushort errorCode, string errorMsg)
    {
        byte[] msgBytes = Encoding.ASCII.GetBytes(errorMsg);
        byte[] packet = new byte[4 + msgBytes.Length + 1];
        packet[0] = 0; packet[1] = 5; // ERROR opcode
        packet[2] = (byte)(errorCode >> 8);
        packet[3] = (byte)(errorCode & 0xFF);
        Array.Copy(msgBytes, 0, packet, 4, msgBytes.Length);
        packet[^1] = 0;

        await socket.SendAsync(packet, packet.Length, clientEp);
    }

    private void LogMessage(string msg) => LogMessageReceived?.Invoke(this, msg);

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await StopAsync();
    }
}
