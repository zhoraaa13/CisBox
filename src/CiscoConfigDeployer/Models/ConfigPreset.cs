using System;

namespace CiscoConfigDeployer.Models;

/// <summary>
/// Шаблон (пресет) налаштувань для швидкої ініціалізації комутатора або маршрутизатора.
/// </summary>
public class ConfigPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Новий пресет";
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = "Користувацький"; // "Заводський" або "Користувацький"
    public bool IsBuiltIn { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public CiscoConfigModel Config { get; set; } = new();

    public override string ToString() => IsBuiltIn ? $"⭐ {Name}" : $"📁 {Name}";
}
