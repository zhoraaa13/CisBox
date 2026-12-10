using System;

namespace CiscoConfigDeployer.Models;

public class BulkExecutionResult
{
    public required string Host { get; init; }
    public required string DeviceName { get; init; }
    public bool IsSuccess { get; init; }
    public long DurationMs { get; init; }
    public string OutputSummary { get; init; } = string.Empty;
    public string ErrorMessage { get; init; } = string.Empty;

    public string StatusBadge => IsSuccess ? "Успішно" : "Помилка";
    public string StatusColor => IsSuccess ? "#10B981" : "#EF4444";
}
