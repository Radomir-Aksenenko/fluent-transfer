using System.IO;
using System.Linq;

namespace FtpClient.WinUI.Models;

public sealed class LocalItem
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public bool IsDirectory { get; init; }
    public long Size { get; init; }
    public string Icon => IsDirectory ? "📁" : "📄";
    public string DisplaySize => IsDirectory ? "—" : FormatBytes(Size);

    public static LocalItem FromFileSystemInfo(FileSystemInfo info)
    {
        return new LocalItem
        {
            Name = info.Name,
            FullPath = info.FullName,
            IsDirectory = info is DirectoryInfo,
            Size = info is FileInfo file ? file.Length : 0
        };
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var size = (double)bytes;
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return unit == 0 ? $"{size:0} {units[unit]}" : $"{size:0.##} {units[unit]}";
    }
}
