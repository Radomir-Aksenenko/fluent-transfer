using System;

namespace FtpClient.WinUI.Models;

public enum RemoteItemType
{
    File,
    Directory,
    Link,
    Unknown
}

public sealed class RemoteItem
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public RemoteItemType Type { get; init; }
    public long Size { get; init; }
    public DateTime? Modified { get; init; }

    public bool IsDirectory => Type == RemoteItemType.Directory;
    public string Icon => Type switch
    {
        RemoteItemType.Directory => "📁",
        RemoteItemType.Link => "🔗",
        RemoteItemType.File => "📄",
        _ => "❔"
    };

    public string DisplaySize => IsDirectory ? "—" : FormatBytes(Size);
    public string DisplayModified => Modified?.ToString("yyyy-MM-dd HH:mm") ?? "—";

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var size = (double)Math.Max(0, bytes);
        var unit = 0;

        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return unit == 0 ? $"{size:0} {units[unit]}" : $"{size:0.##} {units[unit]}";
    }
}
