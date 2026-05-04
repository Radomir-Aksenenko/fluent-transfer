using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using FluentFTP;
using FtpClient.WinUI.Models;

namespace FtpClient.WinUI.Services;

public sealed class FtpRemoteFileClient : IRemoteFileClient
{
    private FluentFTP.FtpClient? _client;

    public bool IsConnected => _client?.IsConnected == true;
    public string CurrentPath { get; private set; } = "/";

    public async Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken = default)
    {
        settings.Normalize();

        var client = new FluentFTP.FtpClient(settings.Host, new NetworkCredential(settings.Username, settings.Password), settings.Port);
        client.Config.EncryptionMode = settings.Protocol == ConnectionProtocol.Ftps ? FtpEncryptionMode.Auto : FtpEncryptionMode.None;
        client.Config.DataConnectionType = settings.UsePassiveMode ? FtpDataConnectionType.AutoPassive : FtpDataConnectionType.AutoActive;
        client.Config.ValidateAnyCertificate = true;

        await Task.Run(() => client.Connect(), cancellationToken);
        _client = client;
        await ChangeDirectoryAsync(settings.StartPath, cancellationToken);
    }

    public async Task<IReadOnlyList<RemoteItem>> ListAsync(string path, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        var items = await Task.Run(() => client.GetListing(path), cancellationToken);

        return items
            .Where(item => item.Name is not "." and not "..")
            .OrderByDescending(item => item.Type == FtpObjectType.Directory)
            .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(item => new RemoteItem
            {
                Name = item.Name,
                FullPath = item.FullName,
                Size = item.Size,
                Modified = item.Modified == DateTime.MinValue ? null : item.Modified,
                Type = item.Type switch
                {
                    FtpObjectType.Directory => RemoteItemType.Directory,
                    FtpObjectType.Link => RemoteItemType.Link,
                    FtpObjectType.File => RemoteItemType.File,
                    _ => RemoteItemType.Unknown
                }
            })
            .ToList();
    }

    public async Task ChangeDirectoryAsync(string path, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        await Task.Run(() => client.SetWorkingDirectory(path), cancellationToken);
        CurrentPath = await Task.Run(() => client.GetWorkingDirectory(), cancellationToken);
    }

    public async Task UploadFileAsync(string localPath, string remotePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        await Task.Run(() => client.UploadFile(localPath, remotePath, FtpRemoteExists.Overwrite, true, FtpVerify.None, p => progress?.Report(p.Progress)), cancellationToken);
    }

    public async Task DownloadFileAsync(string remotePath, string localPath, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        await Task.Run(() => client.DownloadFile(localPath, remotePath, FtpLocalExists.Overwrite, FtpVerify.None, p => progress?.Report(p.Progress)), cancellationToken);
    }

    public async Task CreateDirectoryAsync(string path, CancellationToken cancellationToken = default)
    {
        var client = GetClient();
        await Task.Run(() => client.CreateDirectory(path, true), cancellationToken);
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

    private FluentFTP.FtpClient GetClient()
    {
        return _client ?? throw new InvalidOperationException("FTP-клиент не подключен.");
    }
}
