using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FtpClient.WinUI.Models;
using Renci.SshNet;
using Renci.SshNet.Sftp;

namespace FtpClient.WinUI.Services;

public sealed class SftpRemoteFileClient : IRemoteFileClient
{
    private SftpClient? _client;

    public bool IsConnected => _client?.IsConnected == true;
    public string CurrentPath { get; private set; } = "/";

    public async Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken = default)
    {
        settings.Normalize();
        var client = new SftpClient(settings.Host, settings.Port, settings.Username, settings.Password);
        await Task.Run(() => client.Connect(), cancellationToken);
        _client = client;
        await ChangeDirectoryAsync(settings.StartPath, cancellationToken);
    }

    public async Task<IReadOnlyList<RemoteItem>> ListAsync(string path, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        var items = await Task.Run(() => client.ListDirectory(path), cancellationToken);

        return items
            .Where(item => item.Name is not "." and not "..")
            .OrderByDescending(item => item.IsDirectory)
            .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(ToRemoteItem)
            .ToList();
    }

    public async Task ChangeDirectoryAsync(string path, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        await Task.Run(() => client.ChangeDirectory(path), cancellationToken);
        CurrentPath = client.WorkingDirectory;
    }

    public async Task UploadFileAsync(string localPath, string remotePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        await using var stream = File.OpenRead(localPath);
        var total = Math.Max(1, stream.Length);
        await Task.Run(() => client.UploadFile(stream, remotePath, true, uploaded => progress?.Report(uploaded * 100.0 / total)), cancellationToken);
    }

    public async Task DownloadFileAsync(string remotePath, string localPath, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        var attributes = await Task.Run(() => client.GetAttributes(remotePath), cancellationToken);
        var total = Math.Max(1, attributes.Size);

        await using var stream = File.Create(localPath);
        await Task.Run(() => client.DownloadFile(remotePath, stream, downloaded => progress?.Report(downloaded * 100.0 / total)), cancellationToken);
    }

    public async Task CreateDirectoryAsync(string path, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        await Task.Run(() => client.CreateDirectory(path), cancellationToken);
    }

    public async Task DeleteFileAsync(string path, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        await Task.Run(() => client.DeleteFile(path), cancellationToken);
    }

    public async Task DeleteDirectoryAsync(string path, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        await Task.Run(() => client.DeleteDirectory(path), cancellationToken);
    }

    public Task DisconnectAsync()
    {
        if (_client is { IsConnected: true })
        {
            _client.Disconnect();
        }

        _client?.Dispose();
        _client = null;
        CurrentPath = "/";
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _client?.Dispose();
    }

    private SftpClient GetClient()
    {
        return _client ?? throw new InvalidOperationException("SFTP-клиент не подключен.");
    }

    private static RemoteItem ToRemoteItem(ISftpFile item)
    {
        return new RemoteItem
        {
            Name = item.Name,
            FullPath = item.FullName,
            Size = item.Length,
            Modified = item.LastWriteTime,
            Type = item.IsDirectory ? RemoteItemType.Directory : item.IsSymbolicLink ? RemoteItemType.Link : item.IsRegularFile ? RemoteItemType.File : RemoteItemType.Unknown
        };
    }
}
