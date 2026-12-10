using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

/// <summary>
/// Інтерфейс інтелектуального сервісу заливки конфігурації.
/// Забезпечує построкову відправку, детекцію промптів, аналіз синтаксичних помилок та інтерактивну паузу.
/// </summary>
public interface ICiscoDeployerService
{
    /// <summary>
    /// Ознака того, що в даний момент виконується процес автоматизованої заливки.
    /// </summary>
    bool IsDeploying { get; }

    /// <summary>
    /// Асинхронно виконує построкову заливку команд із контролем стану Cisco IOS.
    /// </summary>
    /// <param name="connection">Активне підключення до пристрою.</param>
    /// <param name="commands">Список команд для відправки.</param>
    /// <param name="enableSecret">Пароль 'enable secret' для автоматичного підвищення привілеїв (якщо пристрій у User EXEC).</param>
    /// <param name="progress">Колбек для оновлення прогресу в UI.</param>
    /// <param name="errorHandler">Інтерактивний обробник синтаксичних помилок від Cisco.</param>
    /// <param name="cancellationToken">Токен скасування операції.</param>
    /// <returns>True, якщо заливка завершилась успішно або за рішенням користувача, False при скасуванні/помилці.</returns>
    Task<bool> DeployConfigurationAsync(
        IConnectionService connection,
        IReadOnlyList<string> commands,
        string? enableSecret,
        IProgress<DeployProgress>? progress,
        Func<DeployErrorContext, Task<DeployResolution>> errorHandler,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Примусове екстрене переривання поточної заливки конфігурації.
    /// </summary>
    void AbortDeployment();
}
