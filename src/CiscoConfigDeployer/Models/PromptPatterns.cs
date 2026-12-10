using System.Text.RegularExpressions;

namespace CiscoConfigDeployer.Models;

/// <summary>
/// Регулярні вирази та шаблони для детекції відповідей обладнання Cisco (IOS / IOS-XE).
/// Розроблено відповідно до поведінки Cisco CLI (CCNA/CCNP рівень).
/// </summary>
public static partial class PromptPatterns
{
    /// <summary>
    /// Регулярний вираз для детекції будь-якого стандартного Cisco промпту в кінці рядка:
    /// - Режим користувача: Switch> або Router>
    /// - Привілейований режим: Switch# або Router#
    /// - Глобальна конфігурація: Switch(config)#
    /// - Режим інтерфейсу: Switch(config-if)#, Switch(config-subif)#
    /// - Режим ліній: Switch(config-line)#
    /// - Режим VLAN: Switch(config-vlan)#
    /// - Режим маршрутизації: Switch(config-router)#
    /// </summary>
    public static readonly Regex CiscoPromptRegex = new(
        @"(?:[\r\n]|^)[a-zA-Z0-9_.\-]+(?:\([a-zA-Z0-9_\-]+\))?[>#]\s*\z",
        RegexOptions.Compiled);

    /// <summary>
    /// Детекція користувацького режиму User EXEC (Switch>).
    /// Сигналізує про необхідність відправки команди 'enable'.
    /// </summary>
    public static readonly Regex UserExecPromptRegex = new(
        @"(?:[\r\n]|^)[a-zA-Z0-9_.\-]+>\s*\z",
        RegexOptions.Compiled);

    /// <summary>
    /// Детекція запиту пароля (для enable або консольного входу): Password: або Enter password:
    /// </summary>
    public static readonly Regex PasswordPromptRegex = new(
        @"(?:Password:|Enter password:)\s*\z",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Детекція пагінації виводу Cisco: --More--
    /// </summary>
    public static readonly Regex MorePromptRegex = new(
        @"--\s*More\s*--",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Детекція аварійного режиму ROMMON / Bootloader (rommon 1 > або switch:).
    /// </summary>
    public static readonly Regex RommonPromptRegex = new(
        @"(?:[\r\n]|^|\b)(?:rommon(?:\s+\d+)?\s*>|switch:\s*)\z",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Детекція інтерактивних питань Cisco з дефолтним значенням (Destination filename [startup-config]?, [confirm] або [yes/no]:).
    /// </summary>
    public static readonly Regex InteractiveQuestionRegex = new(
        @"\[[^\]]*\][\?:]?\s*\z",
        RegexOptions.Compiled);

    /// <summary>
    /// Детекція запиту первинного майстра конфігурації (Would you like to enter the initial configuration dialog? [yes/no]:).
    /// </summary>
    public static readonly Regex InitialConfigDialogRegex = new(
        @"initial configuration dialog\?\s*\[yes/no\]:",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Детекція запиту припинення autoinstall при завантаженні (Terminate autoinstall? [yes]:).
    /// </summary>
    public static readonly Regex AutoinstallPromptRegex = new(
        @"Terminate autoinstall\?\s*\[yes\]:",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Детекція запрошення натиснути Enter для початку роботи після завантаження.
    /// </summary>
    public static readonly Regex PressReturnRegex = new(
        @"Press RETURN to get started",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Критичні помилки синтаксису Cisco IOS / IOS-XE, які вимагають зупинки заливки.
    /// </summary>
    public static readonly string[] SyntaxErrorMarkers =
    [
        "% Invalid input detected at '^' marker.",
        "% Incomplete command.",
        "% Ambiguous command:",
        "% Bad IP address",
        "% Bad mask",
        "% Inconsistent address and mask",
        "% Duplicate IP address",
        "% Configuration failed",
        "% Authorization failed",
        "% Login invalid",
        "% Connection refused",
        "% Overlapping",
        "% Invalid interface type and number",
        "% VTP:",
        "% IP routing not enabled"
    ];

    /// <summary>
    /// Перевіряє, чи містить буфер відповіді пристрою повідомлення про помилку синтаксису Cisco.
    /// </summary>
    public static bool TryDetectError(string responseBuffer, out string matchedError)
    {
        foreach (var marker in SyntaxErrorMarkers)
        {
            if (responseBuffer.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                matchedError = marker;
                return true;
            }
        }

        matchedError = string.Empty;
        return false;
    }

    /// <summary>
    /// Перевіряє, чи завершується буфер валідним промптом Cisco CLI.
    /// </summary>
    public static bool HasPrompt(string buffer)
    {
        if (string.IsNullOrWhiteSpace(buffer))
            return false;

        return CiscoPromptRegex.IsMatch(buffer.TrimEnd());
    }

    /// <summary>
    /// Перевіряє, чи перебуває пристрій у режимі User EXEC (очікується 'enable').
    /// </summary>
    public static bool IsUserExec(string buffer)
    {
        if (string.IsNullOrWhiteSpace(buffer))
            return false;

        return UserExecPromptRegex.IsMatch(buffer.TrimEnd());
    }

    /// <summary>
    /// Перевіряє, чи перебуває пристрій у режимі відновлення ROMMON або бутлоадера switch:
    /// </summary>
    public static bool IsRommon(string buffer)
    {
        if (string.IsNullOrWhiteSpace(buffer))
            return false;

        return RommonPromptRegex.IsMatch(buffer.TrimEnd());
    }
}
