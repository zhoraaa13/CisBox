using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using CiscoConfigDeployer.Services.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CiscoConfigDeployer.ViewModels;

public partial class TerminalViewModel : ViewModelBase
{
    private readonly StringBuilder _terminalBuffer = new();
    private readonly List<string> _commandHistory = [];
    private int _historyIndex = -1;
    private const int MaxBufferLength = 100_000;

    [ObservableProperty]
    private string _terminalText = "=== Cisco Terminal & Provisioning Console Ready ===\nВведіть команду або розпочніть автоматичну заливку конфігурації.\n\n";

    [ObservableProperty]
    private string _manualInputCommand = string.Empty;

    [ObservableProperty]
    private string _promptLabel = "Cisco# ";

    public Func<IConnectionService?>? GetActiveConnection { get; set; }

    /// <summary>
    /// Подія для запиту UI на скрол вниз.
    /// </summary>
    public event Action? RequestScrollToEnd;

    private readonly object _bufferLock = new();
    private bool _flushPending;

    private static readonly System.Text.RegularExpressions.Regex AnsiRegex = new(
        @"\x1B(?:[@-Z\\-_]|\[[0-?]*[ -/]*[@-~])",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    public void AppendText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;

        // Видаляємо нульові байти (\0), які ламають рендеринг тексту в Skia / HarfBuzz
        if (text.Contains('\0'))
            text = text.Replace("\0", string.Empty);

        // Очищення від керуючих послідовностей ANSI (кольори, переміщення курсора, очищення рядка \x1b[K)
        if (text.Contains('\x1B'))
            text = AnsiRegex.Replace(text, string.Empty);

        // Нормалізація переходів рядків (деякі версії IOS надсилають \r\r\n або одиночний \r)
        if (text.Contains("\r\r\n"))
            text = text.Replace("\r\r\n", "\r\n");

        // Класична послідовність стирання символу в Cisco IOS: \b \b (0x08 0x20 0x08)
        // Нормалізуємо її в єдиний контрольний бекспейс \b
        if (text.Contains("\b \b"))
            text = text.Replace("\b \b", "\b");

        if (string.IsNullOrEmpty(text)) return;

        lock (_bufferLock)
        {
            // Обробка посимвольно: якщо вхід містить бекспейс \b або DEL \x7F,
            // стираємо попередній символ з кінця буфера (як це робить термінал)
            if (text.Contains('\b') || text.Contains('\x7F'))
            {
                foreach (char c in text)
                {
                    if (c is '\b' or '\x7F')
                    {
                        if (_terminalBuffer.Length > 0)
                        {
                            char last = _terminalBuffer[_terminalBuffer.Length - 1];
                            // Не стираємо перехід на новий рядок
                            if (last != '\n' && last != '\r')
                            {
                                _terminalBuffer.Length--;
                            }
                        }
                    }
                    else
                    {
                        _terminalBuffer.Append(c);
                    }
                }
            }
            else
            {
                _terminalBuffer.Append(text);
            }

            // Обмежуємо максимальний розмір буфера пам'яті
            if (_terminalBuffer.Length > MaxBufferLength)
            {
                _terminalBuffer.Remove(0, _terminalBuffer.Length - (MaxBufferLength / 2));
            }

            // Батчимо оновлення для запобігання підвисанню UI потоку
            if (Avalonia.Application.Current != null)
            {
                if (!_flushPending)
                {
                    _flushPending = true;
                    Avalonia.Threading.Dispatcher.UIThread.Post(FlushBufferToUi, Avalonia.Threading.DispatcherPriority.Background);
                }
            }
            else
            {
                // Для unit-тестів без активного UI циклу
                TerminalText = _terminalBuffer.ToString();
                RequestScrollToEnd?.Invoke();
            }
        }
    }

    private void FlushBufferToUi()
    {
        string fullText;
        lock (_bufferLock)
        {
            fullText = _terminalBuffer.ToString();
            _flushPending = false;
        }

        TerminalText = fullText;
        var trimmed = fullText.TrimEnd();
        var match = CiscoConfigDeployer.Models.PromptPatterns.CiscoPromptRegex.Match(trimmed);
        if (match.Success)
        {
            var p = match.Value.Trim();
            if (!string.IsNullOrEmpty(p) && p.Length <= 30 && (p.EndsWith('#') || p.EndsWith('>')))
            {
                PromptLabel = p + " ";
            }
        }
        RequestScrollToEnd?.Invoke();
    }

    public void AppendLine(string line)
    {
        AppendText(line + "\n");
    }

    [RelayCommand]
    public void ClearTerminal()
    {
        lock (_bufferLock)
        {
            _terminalBuffer.Clear();
            _flushPending = false;
        }
        TerminalText = string.Empty;
    }

    [RelayCommand]
    public async Task SendManualCommandAsync()
    {
        var cmd = ManualInputCommand ?? string.Empty;
        var conn = GetActiveConnection?.Invoke();

        if (conn == null || !conn.IsConnected)
        {
            AppendLine($"\n[Помилка] Пристрій не підключено. Неможливо відправити {(string.IsNullOrWhiteSpace(cmd) ? "<Enter>" : $"команду '{cmd}'")}.");
            return;
        }

        // Якщо введено команду, зберігаємо в історію
        if (!string.IsNullOrWhiteSpace(cmd))
        {
            _commandHistory.Add(cmd.Trim());
            _historyIndex = _commandHistory.Count;
        }

        try
        {
            // Якщо рядок порожній, SendLineAsync надсилає "\r\n" - це дозволяє пробуджувати консоль натисканням Enter як у PuTTY!
            await conn.SendLineAsync(cmd.Trim());
            ManualInputCommand = string.Empty;
        }
        catch (Exception ex)
        {
            AppendLine($"\n[Помилка відправки] {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task SendEnterAsync()
    {
        await SendRawSequenceAsync("\r");
    }

    [RelayCommand]
    public async Task SendTabAsync()
    {
        await SendRawSequenceAsync("\t");
    }

    [RelayCommand]
    public async Task SendHelpAsync()
    {
        await SendRawSequenceAsync("?");
    }

    [RelayCommand]
    public async Task SendCtrlCAsync()
    {
        await SendRawSequenceAsync("\x03");
    }

    [RelayCommand]
    public async Task SendCtrlZAsync()
    {
        await SendRawSequenceAsync("\x1a");
    }

    [RelayCommand]
    public async Task SendBreakAsync()
    {
        var conn = GetActiveConnection?.Invoke();
        if (conn is ISerialConnectionService serial && serial.IsConnected)
        {
            AppendLine("\n[СИСТЕМА] Відправка апаратного сигналу BREAK (ROMMON / Password Recovery)...");
            await serial.SendBreakAsync(300);
            AppendLine("[СИСТЕМА] Сигнал BREAK успішно відправлено в лінію.");
        }
        else
        {
            AppendLine("\n[УВАГА] Сигнал BREAK доступний тільки для підключення через послідовний порт (COM/TTY).");
        }
    }

    public async Task SendRawSequenceAsync(string sequence)
    {
        var conn = GetActiveConnection?.Invoke();
        if (conn == null || !conn.IsConnected)
            return;

        try
        {
            await conn.SendAsync(sequence);
        }
        catch (Exception ex)
        {
            AppendLine($"\n[Помилка відправки] {ex.Message}");
        }
    }

    public void HistoryUp()
    {
        if (_commandHistory.Count == 0) return;
        if (_historyIndex > 0)
        {
            _historyIndex--;
            ManualInputCommand = _commandHistory[_historyIndex];
        }
    }

    public void HistoryDown()
    {
        if (_commandHistory.Count == 0) return;
        if (_historyIndex < _commandHistory.Count - 1)
        {
            _historyIndex++;
            ManualInputCommand = _commandHistory[_historyIndex];
        }
        else
        {
            _historyIndex = _commandHistory.Count;
            ManualInputCommand = string.Empty;
        }
    }
}
