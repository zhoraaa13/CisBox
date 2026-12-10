using System;
using System.Threading.Tasks;

namespace CiscoConfigDeployer.Services.Interfaces;

/// <summary>
/// Уніфікований інтерфейс для каналів зв'язку з мережевим обладнанням (Serial / SSH).
/// </summary>
public interface IConnectionService : IAsyncDisposable
{
    /// <summary>
    /// Ознака активного підключення.
    /// </summary>
    bool IsConnected { get; }

    /// <summary>
    /// Опис поточного з'єднання (наприклад: "COM3 @ 9600" або "192.168.1.1:22").
    /// </summary>
    string ConnectionDescription { get; }

    /// <summary>
    /// Подія надходження сирих текстових даних від обладнання.
    /// </summary>
    event EventHandler<string>? DataReceived;

    /// <summary>
    /// Подія зміни стану підключення (true = підключено, false = відключено).
    /// </summary>
    event EventHandler<bool>? ConnectionStateChanged;

    /// <summary>
    /// Відправка довільного текстового рядка або символу (наприклад, \r\n або Ctrl+C).
    /// </summary>
    Task SendAsync(string data);

    /// <summary>
    /// Відправка рядка команди із завершальним переводом рядка (\r\n).
    /// </summary>
    Task SendLineAsync(string line);

    /// <summary>
    /// Розірвання активного з'єднання.
    /// </summary>
    Task DisconnectAsync();
}
