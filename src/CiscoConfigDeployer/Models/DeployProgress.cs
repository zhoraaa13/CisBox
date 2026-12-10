namespace CiscoConfigDeployer.Models;

/// <summary>
/// Стани процесу відправки конфігурації.
/// </summary>
public enum DeployState
{
    Idle,
    Connecting,
    CheckingPrivilege,
    SendingCommand,
    AwaitingPrompt,
    PausedOnError,
    Success,
    Aborted,
    Failed
}

/// <summary>
/// Модель прогресу заливки конфігу для UI.
/// </summary>
public record DeployProgress(
    int TotalCommands,
    int CurrentIndex,
    string CurrentCommand,
    DeployState State,
    string StatusMessage,
    double Percentage
);

/// <summary>
/// Контекст помилки синтаксису, що виникла на пристрої.
/// </summary>
public class DeployErrorContext
{
    public required string FailedCommand { get; init; }
    public required string ErrorMessage { get; init; }
    public required string DeviceResponseBuffer { get; init; }
    public int LineNumber { get; init; }
}

/// <summary>
/// Дія користувача при виникненні помилки синтаксису.
/// </summary>
public enum DeployResolution
{
    /// <summary>
    /// Пропустити команду та перейти до наступного рядка.
    /// </summary>
    Skip,

    /// <summary>
    /// Спробувати надіслати цю саму команду ще раз.
    /// </summary>
    Retry,

    /// <summary>
    /// Скасувати всю процедуру заливки конфігурації (надіслати 'end' або Ctrl+C).
    /// </summary>
    Abort
}
