using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;

namespace CiscoConfigDeployer.Services;

public sealed class SshSessionManager : ISshSessionManager
{
    private readonly string _storageFilePath;
    private readonly List<SshSessionItem> _sessions = [];
    private readonly SemaphoreSlim _fileLock = new(1, 1);

    public SshSessionManager(string? storagePath = null)
    {
        _storageFilePath = storagePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini", "antigravity", "scratch", "ssh_sessions.json");
    }

    public async Task<IReadOnlyList<SshSessionItem>> LoadSessionsAsync()
    {
        await _fileLock.WaitAsync();
        try
        {
            if (_sessions.Count > 0)
                return _sessions.ToList();

            if (File.Exists(_storageFilePath))
            {
                var json = await File.ReadAllTextAsync(_storageFilePath);
                var loaded = JsonSerializer.Deserialize<List<SshSessionItem>>(json);
                if (loaded != null)
                {
                    _sessions.Clear();
                    _sessions.AddRange(loaded);
                    return _sessions.ToList();
                }
            }

            // Початкові демонстраційні сесії для швидкого старту
            _sessions.Clear();
            _sessions.Add(new SshSessionItem
            {
                Name = "Core-Catalyst-3850",
                Group = "Дата-центр",
                Host = "10.0.0.1",
                Port = 22,
                Username = "cisco",
                Password = "Cisco123!Password",
                Notes = "Ядро мережі головного ЦОД"
            });
            _sessions.Add(new SshSessionItem
            {
                Name = "Distribution-SW-01",
                Group = "Дата-центр",
                Host = "10.0.0.2",
                Port = 22,
                Username = "cisco",
                Password = "Cisco123!Password",
                Notes = "Комутатор агрегації"
            });
            _sessions.Add(new SshSessionItem
            {
                Name = "Floor1-Access-2960",
                Group = "Головний офіс",
                Host = "192.168.1.10",
                Port = 22,
                Username = "admin",
                Password = "AdminPassword!",
                Notes = "Комутатор доступу 1-й поверх"
            });
            _sessions.Add(new SshSessionItem
            {
                Name = "Border-Router-ISR4331",
                Group = "Філіал Львів",
                Host = "172.16.0.1",
                Port = 22,
                Username = "netadmin",
                Password = "AdminSecurePassword!",
                Notes = "Граничний роутер ISP Uplink"
            });

            await SaveInternalAsync();
            return _sessions.ToList();
        }
        finally
        {
            _fileLock.Release();
        }
    }

    public async Task SaveSessionsAsync(IEnumerable<SshSessionItem> sessions)
    {
        await _fileLock.WaitAsync();
        try
        {
            _sessions.Clear();
            _sessions.AddRange(sessions);
            await SaveInternalAsync();
        }
        finally
        {
            _fileLock.Release();
        }
    }

    public async Task AddOrUpdateSessionAsync(SshSessionItem session)
    {
        await _fileLock.WaitAsync();
        try
        {
            int index = _sessions.FindIndex(s => s.Id == session.Id);
            if (index >= 0)
                _sessions[index] = session;
            else
                _sessions.Add(session);

            await SaveInternalAsync();
        }
        finally
        {
            _fileLock.Release();
        }
    }

    public async Task DeleteSessionAsync(Guid id)
    {
        await _fileLock.WaitAsync();
        try
        {
            _sessions.RemoveAll(s => s.Id == id);
            await SaveInternalAsync();
        }
        finally
        {
            _fileLock.Release();
        }
    }

    private async Task SaveInternalAsync()
    {
        var dir = Path.GetDirectoryName(_storageFilePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(_sessions, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_storageFilePath, json);
    }
}
