using System;

namespace CiscoConfigDeployer.Models;

public class RemoteFileInfo
{
    public required string FileName { get; init; }
    public long SizeBytes { get; init; }
    public DateTime LastModified { get; init; }
    public bool IsDirectory { get; init; }
    public string Icon => IsDirectory ? "📁" : "📄";

    public string FormattedSize
    {
        get
        {
            if (IsDirectory) return "<DIR>";
            if (SizeBytes > 1024 * 1024)
                return $"{(double)SizeBytes / (1024 * 1024):F1} MB";
            if (SizeBytes > 1024)
                return $"{(double)SizeBytes / 1024:F1} KB";
            return $"{SizeBytes} B";
        }
    }
}
