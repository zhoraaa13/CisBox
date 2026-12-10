using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CiscoConfigDeployer.ViewModels;

namespace CiscoConfigDeployer.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;

        // Інтерактивний термінал у стилі PuTTY (пряме перехоплення тунельних подій клавіатури)
        TerminalOutputBox.AddHandler(InputElement.KeyDownEvent, OnTerminalOutputKeyDown, RoutingStrategies.Tunnel);
        TerminalOutputBox.AddHandler(InputElement.TextInputEvent, OnTerminalOutputTextInput, RoutingStrategies.Tunnel);

        // Глобальні гарячі клавіші масштабування (Ctrl + Plus/Minus/0)
        KeyDown += OnWindowKeyDown;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.TerminalVm.RequestScrollToEnd += ScrollTerminalToEnd;
            vm.ConnectionVm.PropertyChanged += (s, ev) =>
            {
                if (ev.PropertyName == nameof(ConnectionViewModel.IsConnected) && vm.ConnectionVm.IsConnected)
                {
                    FocusTerminal();
                }
            };
        }
    }

    public void FocusTerminal()
    {
        Dispatcher.UIThread.Post(() =>
        {
            TerminalOutputBox.Focus();
            TerminalOutputBox.CaretIndex = TerminalOutputBox.Text?.Length ?? 0;
        }, DispatcherPriority.Input);
    }

    private void OnTerminalContainerPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        FocusTerminal();
    }

    private void OnTerminalToolbarButtonClicked(object? sender, RoutedEventArgs e)
    {
        FocusTerminal();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (e.Key is Key.OemPlus or Key.Add)
            {
                e.Handled = true;
                vm.ZoomIn();
            }
            else if (e.Key is Key.OemMinus or Key.Subtract)
            {
                e.Handled = true;
                vm.ZoomOut();
            }
            else if (e.Key is Key.D0 or Key.NumPad0)
            {
                e.Handled = true;
                vm.ZoomReset();
            }
        }
    }

    private void OnTerminalOutputKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        // 1. Обробка гарячих клавіш з Control (Cisco CLI shortcuts)
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (e.Key == Key.C)
            {
                // Якщо є виділений текст мишкою — дозволяємо стандартне копіювання в буфер
                if (string.IsNullOrEmpty(TerminalOutputBox.SelectedText))
                {
                    e.Handled = true;
                    _ = vm.TerminalVm.SendCtrlCAsync();
                }
                return;
            }
            if (e.Key == Key.Z)
            {
                e.Handled = true;
                _ = vm.TerminalVm.SendCtrlZAsync();
                return;
            }
            if (e.Key == Key.V)
            {
                e.Handled = true;
                _ = PasteToTerminalAsync(vm);
                return;
            }
            if (e.Key == Key.A)
            {
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x01"); // Cisco CLI: перехід на початок рядка
                return;
            }
            if (e.Key == Key.E)
            {
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x05"); // Cisco CLI: перехід у кінець рядка
                return;
            }
            if (e.Key == Key.U)
            {
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x15"); // Cisco CLI: стерти рядок до курсора
                return;
            }
            if (e.Key == Key.K)
            {
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x0b"); // Cisco CLI: стерти рядок після курсора
                return;
            }
            if (e.Key == Key.W)
            {
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x17"); // Cisco CLI: видалити попереднє слово
                return;
            }
            if (e.Key is Key.D6 or Key.NumPad6)
            {
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1e"); // Cisco IOS Break: Ctrl+Shift+6
                return;
            }
            return;
        }

        // 2. Обробка керуючих та навігаційних клавіш (як у PuTTY)
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                _ = vm.TerminalVm.SendEnterAsync();
                return;
            case Key.Back:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x08");
                return;
            case Key.Delete:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1b[3~");
                return;
            case Key.Tab:
                e.Handled = true;
                _ = vm.TerminalVm.SendTabAsync();
                return;
            case Key.Up:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1b[A");
                return;
            case Key.Down:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1b[B");
                return;
            case Key.Right:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1b[C");
                return;
            case Key.Left:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1b[D");
                return;
            case Key.Home:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1b[H");
                return;
            case Key.End:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1b[F");
                return;
            case Key.PageUp:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1b[5~");
                return;
            case Key.PageDown:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1b[6~");
                return;
            case Key.Escape:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync("\x1b");
                return;
            case Key.Space:
                e.Handled = true;
                _ = vm.TerminalVm.SendRawSequenceAsync(" ");
                return;
        }

        // 3. Пряме розпізнавання та відправка друкованих символів (A-Z, 0-9, спецсимволи, ?)
        if (TryConvertKeyToText(e, out string text))
        {
            e.Handled = true;
            _ = vm.TerminalVm.SendRawSequenceAsync(text);
        }
    }

    public static bool TryConvertKeyToText(KeyEventArgs e, out string text)
    {
        text = string.Empty;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            return false;

        // 1. Пріоритет: e.KeySymbol від платформи (Linux X11/Wayland або розширена підсистема вводу)
        if (!string.IsNullOrEmpty(e.KeySymbol))
        {
            if (e.KeySymbol.Length == 1 && e.KeySymbol[0] < 32 && e.KeySymbol[0] != '\t' && e.KeySymbol[0] != '\r')
                return false;

            text = CiscoConfigDeployer.Services.CiscoConfigGenerator.TransliterateToAscii(e.KeySymbol);
            return !string.IsNullOrEmpty(text);
        }

        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        // 2. Латинські літери A-Z
        if (e.Key >= Key.A && e.Key <= Key.Z)
        {
            char c = (char)('a' + (e.Key - Key.A));
            text = shift ? char.ToUpperInvariant(c).ToString() : c.ToString();
            return true;
        }

        // 3. Цифри 0-9 основного ряду
        if (e.Key >= Key.D0 && e.Key <= Key.D9)
        {
            if (!shift)
            {
                text = ((char)('0' + (e.Key - Key.D0))).ToString();
            }
            else
            {
                text = (e.Key - Key.D0) switch
                {
                    1 => "!",
                    2 => "@",
                    3 => "#",
                    4 => "$",
                    5 => "%",
                    6 => "^",
                    7 => "&",
                    8 => "*",
                    9 => "(",
                    0 => ")",
                    _ => string.Empty
                };
            }
            return !string.IsNullOrEmpty(text);
        }

        // 4. Цифрова клавіатура NumPad
        if (e.Key >= Key.NumPad0 && e.Key <= Key.NumPad9)
        {
            text = ((char)('0' + (e.Key - Key.NumPad0))).ToString();
            return true;
        }

        // 5. Знаки пунктуації та спеціальні символи (OEM клавіші)
        text = e.Key switch
        {
            Key.Space => " ",
            Key.OemMinus => shift ? "_" : "-",
            Key.OemPlus => shift ? "+" : "=",
            Key.OemOpenBrackets => shift ? "{" : "[",
            Key.OemCloseBrackets => shift ? "}" : "]",
            Key.OemPipe => shift ? "|" : "\\",
            Key.OemSemicolon => shift ? ":" : ";",
            Key.OemQuotes => shift ? "\"" : "'",
            Key.OemComma => shift ? "<" : ",",
            Key.OemPeriod => shift ? ">" : ".",
            Key.OemQuestion => shift ? "?" : "/",
            Key.OemTilde => shift ? "~" : "`",
            Key.Multiply => "*",
            Key.Add => "+",
            Key.Subtract => "-",
            Key.Decimal => ".",
            Key.Divide => "/",
            _ => string.Empty
        };

        return !string.IsNullOrEmpty(text);
    }

    private void OnTerminalOutputTextInput(object? sender, TextInputEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
            return;

        if (!string.IsNullOrEmpty(e.Text))
        {
            e.Handled = true;
            _ = vm.TerminalVm.SendRawSequenceAsync(e.Text);
        }
    }

    private async void OnTerminalPasteClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            await PasteToTerminalAsync(vm);
        }
    }

    private async void OnTerminalCopyClicked(object? sender, RoutedEventArgs e)
    {
        var text = TerminalOutputBox.SelectedText;
        if (!string.IsNullOrEmpty(text))
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard != null)
            {
                await clipboard.SetTextAsync(text);
            }
        }
    }

    private async Task PasteToTerminalAsync(MainWindowViewModel vm)
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard != null)
            {
                var text = await clipboard.GetTextAsync();
                if (!string.IsNullOrEmpty(text))
                {
                    await vm.TerminalVm.SendRawSequenceAsync(text);
                }
            }
        }
        catch { }
    }

    private void ScrollTerminalToEnd()
    {
        Dispatcher.UIThread.Post(() =>
        {
            TerminalScrollViewer?.ScrollToEnd();
        }, DispatcherPriority.Background);
    }
}
