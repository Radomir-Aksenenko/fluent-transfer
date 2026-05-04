using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FtpClient.WinUI.Models;

namespace FtpClient.WinUI.Services;

public interface IRemoteFileClient : IDisposable
{
    bool IsConnected { get; }
    string CurrentPath { get; }

    Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RemoteItem>> ListAsync(string path, CancellationToken cancellationToken = default);
    Task ChangeDirectoryAsync(string path, CancellationToken cancellationToken = default);
    Task UploadFileAsync(string localPath, string remotePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
    Task DownloadFileAsync(string remotePath, string localPath, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
    Task CreateDirectoryAsync(string path, CancellationToken cancellationToken = default);
    Task DeleteFileAsync(string path, CancellationToken cancellationToken = default);
    Task DeleteDirectoryAsync(string path, CancellationToken cancellationToken = default);
    Task DisconnectAsync();
}

public static class RemotePath
{
    public static string Combine(string directory, string name)
    {
        if (string.IsNullOrWhiteSpace(directory) || directory == "/")
        {
            return "/" + name.Trim('/');
        }

        return directory.TrimEnd('/') + "/" + name.Trim('/');
    }

    public static string Parent(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path == "/")
        {
            return "/";
        }

        var normalized = path.TrimEnd('/');
        var lastSlash = normalized.LastIndexOf('/');
        return lastSlash <= 0 ? "/" : normalized[..lastSlash];
    }
}
