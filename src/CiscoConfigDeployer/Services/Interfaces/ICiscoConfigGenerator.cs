using System.Collections.Generic;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

/// <summary>
/// Інтерфейс генератора конфігурації для Cisco IOS / IOS-XE.
/// Забезпечує створення синтаксично чистих, валідованих блоків команд.
/// </summary>
public interface ICiscoConfigGenerator
{
    /// <summary>
    /// Генерує повний текстовий файл конфігурації із коментарями та секціями.
    /// </summary>
    string GenerateConfiguration(CiscoConfigModel model);

    /// <summary>
    /// Генерує нормалізований список команд (рядків) для послідовної відправки в термінал.
    /// Відфільтровує порожні рядки та інформаційні коментарі.
    /// </summary>
    IReadOnlyList<string> GenerateCommandLines(CiscoConfigModel model);
}
