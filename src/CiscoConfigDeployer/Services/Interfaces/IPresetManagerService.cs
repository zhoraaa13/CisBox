using System.Collections.Generic;
using System.Threading.Tasks;
using CiscoConfigDeployer.Models;

namespace CiscoConfigDeployer.Services.Interfaces;

/// <summary>
/// Сервіс керування пресетами та шаблонами конфігурацій (збереження, завантаження, заводські пресети).
/// </summary>
public interface IPresetManagerService
{
    /// <summary>
    /// Отримує всі доступні пресети (як заводські, так і збережені користувачем).
    /// </summary>
    Task<List<ConfigPreset>> GetAllPresetsAsync();

    /// <summary>
    /// Зберігає поточну конфігурацію як новий користувацький пресет.
    /// </summary>
    Task<ConfigPreset> SavePresetAsync(string name, string description, CiscoConfigModel model);

    /// <summary>
    /// Видаляє користувацький пресет за його ID. Заводські пресети видалити неможливо.
    /// </summary>
    Task<bool> DeletePresetAsync(string presetId);

    /// <summary>
    /// Повертає список заводських перевірених шаблонів Cisco.
    /// </summary>
    List<ConfigPreset> GetBuiltInPresets();

    /// <summary>
    /// Шлях до папки з користувацькими пресетами.
    /// </summary>
    string PresetsDirectory { get; }
}
