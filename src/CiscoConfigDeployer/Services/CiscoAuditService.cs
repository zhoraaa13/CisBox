using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;
using CiscoConfigDeployer.Services.Interfaces;

namespace CiscoConfigDeployer.Services;

public sealed class CiscoAuditService : ICiscoAuditService
{
    private static readonly Regex ModelRegex = new(
        @"(?:Model [Nn]umber\s*:\s*([A-Za-z0-9\-\/\+]+)|PID\s*:\s*([A-Za-z0-9\-\/\+]+)|Product [Nn]umber\s*:\s*([A-Za-z0-9\-\/\+]+)|(?:cisco|Cisco)\s+([A-Za-z0-9\-\/\+]+)\s+(?:\([^\)]+\)\s+)?(?:processor|with)|Hardware:\s*([A-Za-z0-9\-\/\+]+)|DESCR:\s*""([^""]+)"")",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex SerialRegex = new(
        @"(?:Processor [Bb]oard ID|System [Ss]erial [Nn]umber|Motherboard [Ss]erial [Nn]umber|Chassis [Ss]erial [Nn]umber|SERIAL NUMBER|SN)\s*(?::|\s)\s*([A-Za-z0-9]+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex VersionRegex = new(
        @"(?:Cisco IOS(?: XE)? Software.*?Version\s+([0-9a-zA-Z\.\(\)\-]+)|IOS \(tm\).*?Version\s+([0-9a-zA-Z\.\(\)\-]+)|Version\s+([0-9]+(?:\.[0-9]+)+(?:\([0-9a-zA-Z\.\-]+\))?(?:[a-zA-Z0-9\.\-]+)?))",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ImageRegex = new(
        @"System image file is ""?([^""\r\n]+)""?",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex UptimeRegex = new(
        @"uptime is (.*?)(?:\r|\n)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ConfigRegisterRegex = new(
        @"Configuration register is (0x[0-9a-fA-F]+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex InterfaceRegex = new(
        @"^([A-Za-z]+[0-9\/\.]+)\s+",
        RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex InterfaceBriefLineRegex = new(
        @"^([A-Za-z]+[0-9\/\.]+)\s+([0-9\.]+|unassigned)\s+\w+\s+(\w+)",
        RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.IgnoreCase);

    public async Task<DeviceAuditInfo> AuditDeviceAsync(
        IConnectionService connection,
        string? enableSecret = null,
        Action<string>? progressLogger = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        if (!connection.IsConnected)
            throw new InvalidOperationException("Пристрій не підключено для проведення аудиту.");

        var audit = new DeviceAuditInfo();

        progressLogger?.Invoke("[АУДИТ] Синхронізація терміналу та пробудження консолі...");
        // 1. Пробуджуємо консоль перед аудитом подвійним Enter та очищаємо лінію
        await connection.SendLineAsync("");
        await Task.Delay(200, cancellationToken);
        await connection.SendLineAsync("");
        await Task.Delay(200, cancellationToken);

        // 2. Зондуємо поточний стан консолі
        string probe = await SendAndCaptureAsync(connection, "", TimeSpan.FromMilliseconds(1200), cancellationToken);

        // Перевірка на Initial Configuration Dialog [yes/no]:
        if (probe.Contains("[yes/no]:", StringComparison.OrdinalIgnoreCase) ||
            probe.Contains("initial configuration dialog", StringComparison.OrdinalIgnoreCase))
        {
            progressLogger?.Invoke("[АУДИТ] Виявлено 'Initial Configuration Dialog'. Автоматичний обхід (відправка 'no')...");
            await SendAndCaptureAsync(connection, "no", TimeSpan.FromSeconds(3), cancellationToken);
            await SendAndCaptureAsync(connection, "", TimeSpan.FromMilliseconds(1000), cancellationToken);
        }

        // Перевірка на перебування у режимі конфігурації
        if (probe.Contains("(config", StringComparison.OrdinalIgnoreCase))
        {
            progressLogger?.Invoke("[АУДИТ] Пристрій у режимі конфігурації. Вихід через 'end'...");
            await SendAndCaptureAsync(connection, "end", TimeSpan.FromSeconds(3), cancellationToken);
        }

        // Перевірка на User EXEC (Switch> / Router>) -> спроба увійти в enable
        if (PromptPatterns.IsUserExec(probe))
        {
            progressLogger?.Invoke("[АУДИТ] Виявлено режим користувача (User EXEC). Підвищення привілеїв ('enable')...");
            string enRes = await SendAndCaptureAsync(connection, "enable", TimeSpan.FromSeconds(3), cancellationToken, enableSecret);
            if (PromptPatterns.PasswordPromptRegex.IsMatch(enRes.TrimEnd()) || enRes.Contains("Password:", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(enableSecret))
                {
                    progressLogger?.Invoke("[АУДИТ] Відправка пароля привілейованого режиму...");
                    await SendAndCaptureAsync(connection, enableSecret, TimeSpan.FromSeconds(3), cancellationToken);
                }
                else
                {
                    progressLogger?.Invoke("[АУДИТ УВАГА] Комутатор/роутер захищений паролем enable. Вкажіть його у вкладці Day-0.");
                }
            }
        }

        // 3. Вимикаємо пагінацію та розширюємо термінал (обов'язково чекаємо підтвердження промпта!)
        progressLogger?.Invoke("[АУДИТ] Відключення пагінації ('terminal length 0')...");
        await SendAndCaptureAsync(connection, "terminal length 0", TimeSpan.FromSeconds(3), cancellationToken);
        await SendAndCaptureAsync(connection, "terminal width 512", TimeSpan.FromSeconds(3), cancellationToken);

        // 4. Зчитуємо 'show version'
        progressLogger?.Invoke("[АУДИТ] Запит паспорта системи ('show version')...");
        string verOutput = await SendAndCaptureAsync(connection, "show version", TimeSpan.FromSeconds(15), cancellationToken);

        // Якщо команда була відхилена через режим config, пробуємо 'do show version'
        if (verOutput.Contains("% Invalid input", StringComparison.OrdinalIgnoreCase))
        {
            progressLogger?.Invoke("[АУДИТ] Повторна спроба через 'do show version'...");
            verOutput = await SendAndCaptureAsync(connection, "do show version", TimeSpan.FromSeconds(15), cancellationToken);
        }

        // 5. Зчитуємо 'show inventory'
        progressLogger?.Invoke("[АУДИТ] Запит апаратного каталогу ('show inventory')...");
        string invOutput = await SendAndCaptureAsync(connection, "show inventory", TimeSpan.FromSeconds(8), cancellationToken);
        if (invOutput.Contains("% Invalid input", StringComparison.OrdinalIgnoreCase))
        {
            invOutput = await SendAndCaptureAsync(connection, "do show inventory", TimeSpan.FromSeconds(8), cancellationToken);
        }

        string combinedOutput = verOutput + "\n" + invOutput;

        // Парсинг моделі (спочатку з 'show version', якщо ні - з 'show inventory' PID)
        ParseModel(audit, verOutput, invOutput);

        // Парсинг серійного номера
        var serialMatch = SerialRegex.Match(combinedOutput);
        if (serialMatch.Success)
        {
            audit.SerialNumber = serialMatch.Groups[1].Value.Trim();
        }

        // Парсинг версії IOS
        var verMatch = VersionRegex.Match(verOutput);
        if (verMatch.Success)
        {
            audit.IosVersion = !string.IsNullOrEmpty(verMatch.Groups[1].Value) ? verMatch.Groups[1].Value :
                              !string.IsNullOrEmpty(verMatch.Groups[2].Value) ? verMatch.Groups[2].Value :
                              verMatch.Groups[3].Value;
        }

        // Парсинг образу
        var imgMatch = ImageRegex.Match(verOutput);
        if (imgMatch.Success)
        {
            audit.IosImageFile = imgMatch.Groups[1].Value.Trim();
        }

        // Парсинг аптайму
        var uptimeMatch = UptimeRegex.Match(verOutput);
        if (uptimeMatch.Success)
        {
            audit.SystemUptime = uptimeMatch.Groups[1].Value.Trim();
        }

        // Парсинг Config-Register
        var crMatch = ConfigRegisterRegex.Match(verOutput);
        if (crMatch.Success)
        {
            audit.ConfigRegister = crMatch.Groups[1].Value.Trim();
        }

        // 6. Отримуємо список фізичних інтерфейсів через 'show ip interface brief'
        progressLogger?.Invoke("[АУДИТ] Зчитування списку портів ('show ip int brief')...");
        string ifOutput = await SendAndCaptureAsync(connection, "show ip interface brief", TimeSpan.FromSeconds(10), cancellationToken);
        if (ifOutput.Contains("% Invalid input", StringComparison.OrdinalIgnoreCase))
        {
            ifOutput = await SendAndCaptureAsync(connection, "do show ip interface brief", TimeSpan.FromSeconds(10), cancellationToken);
        }

        var ifMatches = InterfaceRegex.Matches(ifOutput);
        var list = new List<string>();
        foreach (Match m in ifMatches)
        {
            var ifName = m.Groups[1].Value.Trim();
            if (!ifName.Equals("Interface", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(ifName);
            }
        }
        audit.DetectedInterfaces = list;

        // Інтелектуальний пошук активного WAN інтерфейсу серед фізичних портів
        var detailMatches = InterfaceBriefLineRegex.Matches(ifOutput);
        string? candidateWan = null;
        foreach (Match dm in detailMatches)
        {
            var name = dm.Groups[1].Value.Trim();
            var ip = dm.Groups[2].Value.Trim();
            var method = dm.Groups[3].Value.Trim();

            if (DeviceAuditInfo.IsPhysicalInterface(name))
            {
                if (method.Equals("DHCP", StringComparison.OrdinalIgnoreCase))
                {
                    candidateWan = name;
                    break;
                }
                if (!ip.Equals("unassigned", StringComparison.OrdinalIgnoreCase) && candidateWan == null)
                {
                    candidateWan = name;
                }
            }
        }
        audit.DetectedWanInterface = candidateWan;

        progressLogger?.Invoke($"[АУДИТ ЗАВЕРШЕНО] Платформа: {audit.PlatformSummary} (портів: {audit.DetectedInterfaces.Count}, фізичних: {audit.PhysicalInterfaces.Count})");
        return audit;
    }

    private static void ParseModel(DeviceAuditInfo audit, string verOutput, string invOutput)
    {
        // 1. Пошук у 'show version'
        var modelMatch = ModelRegex.Match(verOutput);
        if (modelMatch.Success)
        {
            string found = string.Empty;
            for (int i = 1; i < modelMatch.Groups.Count; i++)
            {
                if (!string.IsNullOrEmpty(modelMatch.Groups[i].Value))
                {
                    found = modelMatch.Groups[i].Value.Trim();
                    break;
                }
            }

            if (!string.IsNullOrEmpty(found))
            {
                audit.ModelName = found;
                return;
            }
        }

        // 2. Якщо в 'show version' не знайдено, шукаємо PID або DESCR у 'show inventory'
        var invMatch = ModelRegex.Match(invOutput);
        if (invMatch.Success)
        {
            for (int i = 1; i < invMatch.Groups.Count; i++)
            {
                if (!string.IsNullOrEmpty(invMatch.Groups[i].Value))
                {
                    audit.ModelName = invMatch.Groups[i].Value.Trim();
                    return;
                }
            }
        }

        // 3. Додатковий евристичний пошук моделей роутерів або комутаторів у тексті
        var fallbackMatch = Regex.Match(verOutput, @"\b(C921(?:-[A-Z0-9]+)?|C900|C89[0-9]|C88[0-9]|C11[0-9]{2}|C2960[A-Z0-9\-]*|WS-C[0-9A-Z\-]+)\b", RegexOptions.IgnoreCase);
        if (fallbackMatch.Success)
        {
            audit.ModelName = fallbackMatch.Groups[1].Value.Trim();
        }
    }

    private static async Task<string> SendAndCaptureAsync(
        IConnectionService connection,
        string command,
        TimeSpan timeout,
        CancellationToken ct,
        string? enableSecret = null)
    {
        var buffer = new StringBuilder();
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int lastHandledIndex = 0;
        bool commandSent = false;

        // Невелика пауза перед відправкою для осідання попередніх байтів у буфері COM-порту
        await Task.Delay(80, ct);

        void OnData(object? sender, string text)
        {
            if (!commandSent) return;

            buffer.Append(text);
            var fullBuffer = buffer.ToString();
            var unhandledWindow = fullBuffer[lastHandledIndex..];

            // Автоматичний обхід пагінації --More-- (пробиваємо пробілом)
            if (unhandledWindow.Contains("--More--", StringComparison.OrdinalIgnoreCase) ||
                unhandledWindow.Contains("-- More --", StringComparison.OrdinalIgnoreCase))
            {
                lastHandledIndex = buffer.Length;
                _ = connection.SendAsync(" ");
            }
            else if (unhandledWindow.Contains("[yes/no]:", StringComparison.OrdinalIgnoreCase))
            {
                lastHandledIndex = buffer.Length;
                _ = connection.SendLineAsync("no");
            }
            else if (unhandledWindow.Contains("[confirm]", StringComparison.OrdinalIgnoreCase) ||
                     PromptPatterns.InteractiveQuestionRegex.IsMatch(unhandledWindow.TrimEnd()))
            {
                lastHandledIndex = buffer.Length;
                _ = connection.SendLineAsync("");
            }
            else if (PromptPatterns.PasswordPromptRegex.IsMatch(unhandledWindow.TrimEnd()) && !string.IsNullOrEmpty(enableSecret))
            {
                lastHandledIndex = buffer.Length;
                _ = connection.SendLineAsync(enableSecret);
            }

            if (PromptPatterns.HasPrompt(fullBuffer))
            {
                var trimmed = fullBuffer.TrimEnd();
                if (!string.IsNullOrEmpty(command))
                {
                    // Якщо буфер ще містить тільки ехо самої команди або рядок без перенесення
                    if (trimmed.Equals(command.Trim(), StringComparison.OrdinalIgnoreCase) ||
                        (!fullBuffer.Contains('\n') && !fullBuffer.Contains('\r')))
                    {
                        return;
                    }
                }

                tcs.TrySetResult(true);
            }
        }

        connection.DataReceived += OnData;
        try
        {
            commandSent = true;
            if (!string.IsNullOrEmpty(command))
            {
                await connection.SendLineAsync(command);
            }
            else
            {
                await connection.SendAsync("\r");
            }

            using var timeoutCts = new CancellationTokenSource(timeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
            using (linked.Token.Register(() => tcs.TrySetCanceled()))
            {
                try { await tcs.Task; }
                catch (OperationCanceledException) { }
            }

            // Додаткова пауза 80 мс на випадок залишкових байтів у буфері порту
            await Task.Delay(80, CancellationToken.None);

            // Очищаємо залишки пагінації з виводу
            return buffer.ToString().Replace("--More--", "").Replace("-- More --", "");
        }
        finally
        {
            connection.DataReceived -= OnData;
        }
    }
}
