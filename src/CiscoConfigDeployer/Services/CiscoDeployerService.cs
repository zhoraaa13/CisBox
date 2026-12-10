using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;

namespace CiscoConfigDeployer.Services;

/// <summary>
/// Інтелектуальний построковий двигун заливки конфігурації в обладнання Cisco.
/// Забезпечує:
/// 1. Автоматичний перехід у привілейований режим (enable).
/// 2. Вимкнення пагінації (terminal length 0).
/// 3. Построкову відправку з очікуванням появи валідного промпту CLI.
/// 4. Детекцію та інтерактивну обробку синтаксичних помилок Cisco IOS.
/// </summary>
public sealed class CiscoDeployerService : ICiscoDeployerService
{
    private readonly object _stateLock = new();
    private CancellationTokenSource? _abortCts;
    public bool IsDeploying { get; private set; }

    public void AbortDeployment()
    {
        lock (_stateLock)
        {
            _abortCts?.Cancel();
        }
    }

    public async Task<bool> DeployConfigurationAsync(
        IConnectionService connection,
        IReadOnlyList<string> commands,
        string? enableSecret,
        IProgress<DeployProgress>? progress,
        Func<DeployErrorContext, Task<DeployResolution>> errorHandler,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(errorHandler);

        if (!connection.IsConnected)
            throw new InvalidOperationException("Неможливо розпочати заливку: з'єднання з пристроєм відсутнє.");

        lock (_stateLock)
        {
            if (IsDeploying)
                throw new InvalidOperationException("Заливка конфігурації вже виконується.");

            IsDeploying = true;
            _abortCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        }

        var linkedCt = _abortCts.Token;

        try
        {
            // 1. Початкова перевірка готовності консолі
            ReportProgress(progress, commands.Count, 0, string.Empty, DeployState.Connecting, "Перевірка зв'язку з пристроєм...", 0);

            // Надсилаємо порожній Enter (\r), щоб розбудити консоль і отримати свіжий промпт
            var initialBuffer = await SendAndCaptureResponseAsync(connection, "", TimeSpan.FromSeconds(3), linkedCt);

            // Перевірка на аварійний стан ROMMON / switch: bootloader
            if (PromptPatterns.IsRommon(initialBuffer))
            {
                ReportProgress(progress, commands.Count, 0, string.Empty, DeployState.Failed,
                    "Пристрій знаходиться в режимі відновлення (ROMMON або switch:). Завантажте Cisco IOS вручну перед заливкою.", 0);
                return false;
            }

            // Якщо пристрій після скидання запитує про майстер первинної конфігурації
            if (PromptPatterns.InitialConfigDialogRegex.IsMatch(initialBuffer))
            {
                initialBuffer = await SendAndCaptureResponseAsync(connection, "no", TimeSpan.FromSeconds(3), linkedCt);
            }

            // Якщо пристрій після скидання запитує про autoinstall
            if (PromptPatterns.AutoinstallPromptRegex.IsMatch(initialBuffer))
            {
                initialBuffer = await SendAndCaptureResponseAsync(connection, "yes", TimeSpan.FromSeconds(3), linkedCt);
            }

            // Якщо пристрій очікує натискання клавіші для початку
            if (PromptPatterns.PressReturnRegex.IsMatch(initialBuffer))
            {
                initialBuffer = await SendAndCaptureResponseAsync(connection, "", TimeSpan.FromSeconds(3), linkedCt);
            }

            // 2. Авто-підвищення привілеїв (User EXEC Switch> -> Privileged EXEC Switch#)
            ReportProgress(progress, commands.Count, 0, string.Empty, DeployState.CheckingPrivilege, "Перевірка рівня привілеїв (EXEC Mode)...", 2);
            await EnsurePrivilegedModeAsync(connection, initialBuffer, enableSecret, linkedCt);

            // 3. Вимикаємо розбиття виводу на сторінки (--More--)
            await SendAndCaptureResponseAsync(connection, "terminal length 0", TimeSpan.FromSeconds(3), linkedCt);
            await SendAndCaptureResponseAsync(connection, "terminal width 0", TimeSpan.FromSeconds(3), linkedCt);

            // 4. Построкова відправка конфігурації
            for (int i = 0; i < commands.Count; i++)
            {
                linkedCt.ThrowIfCancellationRequested();

                var cmd = commands[i];
                double percentage = Math.Round(((double)i / commands.Count) * 100, 1);

                ReportProgress(progress, commands.Count, i + 1, cmd, DeployState.SendingCommand, $"[{i + 1}/{commands.Count}] Відправка: {cmd}", percentage);

                bool retryCommand;
                do
                {
                    retryCommand = false;

                    // Динамічний таймаут: генерація RSA 2048 біт на старих комутаторах (2950/2960) зі слабким MIPS CPU може тривати 1-2+ хвилини.
                    // Ми даємо запас до 3 хвилин, але завдяки детекції [OK] та промпту програма завершує крок миттєво після створення ключів.
                    var cmdTimeout = TimeSpan.FromSeconds(8);
                    if (cmd.StartsWith("crypto key", StringComparison.OrdinalIgnoreCase))
                    {
                        cmdTimeout = TimeSpan.FromMinutes(3);
                    }
                    else if (cmd.StartsWith("write", StringComparison.OrdinalIgnoreCase) ||
                             cmd.StartsWith("copy", StringComparison.OrdinalIgnoreCase))
                    {
                        cmdTimeout = TimeSpan.FromSeconds(35);
                    }

                    // Відправляємо рядок і очікуємо промпт
                    var response = await SendAndCaptureResponseAsync(connection, cmd, cmdTimeout, linkedCt);

                    // Перевіряємо відповідь на наявність помилок синтаксису Cisco IOS
                    if (PromptPatterns.TryDetectError(response, out var detectedError))
                    {
                        ReportProgress(progress, commands.Count, i + 1, cmd, DeployState.PausedOnError, $"УВАГА: Помилка синтаксису: {detectedError}", percentage);

                        var errorContext = new DeployErrorContext
                        {
                            FailedCommand = cmd,
                            ErrorMessage = detectedError,
                            DeviceResponseBuffer = response,
                            LineNumber = i + 1
                        };

                        // Зупиняємося і запитуємо рішення користувача
                        var resolution = await errorHandler(errorContext);

                        switch (resolution)
                        {
                            case DeployResolution.Skip:
                                // Продовжуємо до наступної команди
                                break;

                            case DeployResolution.Retry:
                                retryCommand = true;
                                break;

                            case DeployResolution.Abort:
                            default:
                                // Примусовий вихід з режиму конфігурації
                                await SafeExitConfigModeAsync(connection);
                                ReportProgress(progress, commands.Count, i + 1, cmd, DeployState.Aborted, "Заливку перервано користувачем.", percentage);
                                return false;
                        }
                    }

                    // Невелика затримка для стабілізації заліза (особливо на старіших комутаторах)
                    await Task.Delay(40, linkedCt);

                } while (retryCommand);
            }

            // Успішне завершення
            ReportProgress(progress, commands.Count, commands.Count, string.Empty, DeployState.Success, "Конфігурацію успішно застосовано на пристрій!", 100);
            return true;
        }
        catch (OperationCanceledException)
        {
            await SafeExitConfigModeAsync(connection);
            ReportProgress(progress, commands.Count, 0, string.Empty, DeployState.Aborted, "Процес заливки скасовано.", 0);
            return false;
        }
        catch (IOException ex)
        {
            await SafeExitConfigModeAsync(connection);
            ReportProgress(progress, commands.Count, 0, string.Empty, DeployState.Failed, $"Аварійна зупинка: зв'язок із портом втрачено ({ex.Message})", 0);
            return false;
        }
        catch (Exception ex)
        {
            await SafeExitConfigModeAsync(connection);
            ReportProgress(progress, commands.Count, 0, string.Empty, DeployState.Failed, $"Аварійна зупинка: {ex.Message}", 0);
            throw;
        }
        finally
        {
            lock (_stateLock)
            {
                IsDeploying = false;
                _abortCts?.Dispose();
                _abortCts = null;
            }
        }
    }

    /// <summary>
    /// Перевіряє поточний стан CLI та за потреби переходить у режим 'enable'.
    /// </summary>
    private static async Task EnsurePrivilegedModeAsync(
        IConnectionService connection,
        string currentBuffer,
        string? enableSecret,
        CancellationToken ct)
    {
        // Якщо буфер порожній, робимо запит
        if (string.IsNullOrWhiteSpace(currentBuffer) || !PromptPatterns.HasPrompt(currentBuffer))
        {
            currentBuffer = await SendAndCaptureResponseAsync(connection, "", TimeSpan.FromSeconds(3), ct);
        }

        // Якщо в кінці буфера User EXEC (Switch>)
        if (PromptPatterns.IsUserExec(currentBuffer))
        {
            // Відправляємо 'enable'
            var enableResponse = await SendAndCaptureResponseAsync(connection, "enable", TimeSpan.FromSeconds(4), ct);

            // Якщо запитує пароль
            if (PromptPatterns.PasswordPromptRegex.IsMatch(enableResponse.TrimEnd()))
            {
                if (string.IsNullOrEmpty(enableSecret))
                    throw new InvalidOperationException("Пристрій вимагає пароль для входу в режим 'enable', але пароль не вказано в налаштуваннях.");

                var authResponse = await SendAndCaptureResponseAsync(connection, enableSecret, TimeSpan.FromSeconds(4), ct);

                if (PromptPatterns.PasswordPromptRegex.IsMatch(authResponse.TrimEnd()) ||
                    authResponse.Contains("% Access denied", StringComparison.OrdinalIgnoreCase))
                {
                    throw new UnauthorizedAccessException("Помилка авторизації: введено невірний пароль 'enable secret'.");
                }
            }
        }
    }

    /// <summary>
    /// Відправляє команду та збирає відповідь до появи наступного промпту або таймауту.
    /// </summary>
    private static async Task<string> SendAndCaptureResponseAsync(
        IConnectionService connection,
        string command,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var responseBuffer = new StringBuilder();
        var promptTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int lastHandledIndex = 0;

        void OnDataReceived(object? sender, string text)
        {
            responseBuffer.Append(text);
            var fullBuffer = responseBuffer.ToString();
            var unhandledWindow = fullBuffer[lastHandledIndex..];

            // 1. Автоматичний обхід пагінації --More-- (пробиваємо пробілом)
            if (unhandledWindow.Contains("--More--", StringComparison.OrdinalIgnoreCase) ||
                unhandledWindow.Contains("-- More --", StringComparison.OrdinalIgnoreCase))
            {
                lastHandledIndex = responseBuffer.Length;
                _ = connection.SendAsync(" ");
            }
            // 2. Якщо перевипуск RSA-ключів запитує підтвердження заміни існуючих
            else if (unhandledWindow.Contains("replace them? [yes/no]:", StringComparison.OrdinalIgnoreCase) ||
                     unhandledWindow.Contains("Do you really want to replace them? [yes/no]:", StringComparison.OrdinalIgnoreCase))
            {
                lastHandledIndex = responseBuffer.Length;
                _ = connection.SendLineAsync("yes");
            }
            // 3. Якщо старий IOS вимагає бітність ключа інтерактивно (наприклад Catalyst 2950)
            else if (unhandledWindow.Contains("How many bits in the modulus", StringComparison.OrdinalIgnoreCase))
            {
                lastHandledIndex = responseBuffer.Length;
                _ = connection.SendLineAsync("2048");
            }
            // 4. Якщо випадково з'явився initial config dialog
            else if (unhandledWindow.Contains("[yes/no]:", StringComparison.OrdinalIgnoreCase))
            {
                lastHandledIndex = responseBuffer.Length;
                _ = connection.SendLineAsync("no");
            }
            // 5. Якщо запит підтвердження [confirm] або Destination filename [...]?
            else if (unhandledWindow.Contains("[confirm]", StringComparison.OrdinalIgnoreCase) ||
                     PromptPatterns.InteractiveQuestionRegex.IsMatch(unhandledWindow.TrimEnd()))
            {
                lastHandledIndex = responseBuffer.Length;
                _ = connection.SendLineAsync("");
            }

            // Перевіряємо, чи з'явився валідний промпт або запит пароля
            if (PromptPatterns.HasPrompt(fullBuffer) || PromptPatterns.PasswordPromptRegex.IsMatch(fullBuffer.TrimEnd()))
            {
                var trimmed = fullBuffer.TrimEnd();
                if (!string.IsNullOrEmpty(command) && trimmed.Equals(command.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    // Це лише ехо команди, очікуємо результат та фінальний промпт
                }
                else
                {
                    promptTcs.TrySetResult(true);
                }
            }
        }

        connection.DataReceived += OnDataReceived;

        try
        {
            if (string.IsNullOrEmpty(command))
            {
                await connection.SendAsync("\r");
            }
            else
            {
                await connection.SendLineAsync(command);
            }

            using var timeoutCts = new CancellationTokenSource(timeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

            using (linked.Token.Register(() => promptTcs.TrySetCanceled()))
            {
                try
                {
                    await promptTcs.Task;
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested)
                        throw;

                    // При таймауті не кидаємо фатальний виняток, якщо деякі команди (як write memory або crypto) довго генеруються
                }
            }

            return responseBuffer.ToString();
        }
        finally
        {
            connection.DataReceived -= OnDataReceived;
        }
    }

    /// <summary>
    /// Безпечний вихід із режимів конфігурації назад у Privileged EXEC.
    /// </summary>
    private static async Task SafeExitConfigModeAsync(IConnectionService connection)
    {
        try
        {
            if (connection.IsConnected)
            {
                // Посилаємо Ctrl+C та 'end'
                await connection.SendAsync("\x03\r");
                await Task.Delay(100);
                await connection.SendLineAsync("end");
            }
        }
        catch { }
    }

    private static void ReportProgress(
        IProgress<DeployProgress>? progress,
        int total,
        int current,
        string cmd,
        DeployState state,
        string message,
        double pct)
    {
        progress?.Report(new DeployProgress(total, current, cmd, state, message, pct));
    }
}
