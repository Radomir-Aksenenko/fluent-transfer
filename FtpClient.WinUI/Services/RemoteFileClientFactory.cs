using System;
using FtpClient.WinUI.Models;

namespace FtpClient.WinUI.Services;

public static class RemoteFileClientFactory
{
    public static IRemoteFileClient Create(ConnectionProtocol protocol)
    {
        return protocol switch
        {
            ConnectionProtocol.Ftp or ConnectionProtocol.Ftps => new FtpRemoteFileClient(),
            ConnectionProtocol.Sftp => new SftpRemoteFileClient(),
            _ => throw new ArgumentOutOfRangeException(nameof(protocol), protocol, "Неизвестный протокол подключения.")
        };
    }
}
