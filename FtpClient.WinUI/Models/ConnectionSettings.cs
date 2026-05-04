using System;

namespace FtpClient.WinUI.Models;

public enum ConnectionProtocol
{
    Ftp,
    Ftps,
    Sftp
}

public sealed class ConnectionSettings
{
    public ConnectionProtocol Protocol { get; set; } = ConnectionProtocol.Sftp;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 22;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string StartPath { get; set; } = "/";
    public bool UsePassiveMode { get; set; } = true;

    public string DisplayName => $"{Protocol.ToString().ToUpperInvariant()}://{Username}@{Host}:{Port}";

    public void Normalize()
    {
        Host = Host.Trim();
        Username = Username.Trim();
        StartPath = string.IsNullOrWhiteSpace(StartPath) ? "/" : StartPath.Trim();

        if (!StartPath.StartsWith('/'))
        {
            StartPath = "/" + StartPath;
        }

        if (Port <= 0)
        {
            Port = Protocol switch
            {
                ConnectionProtocol.Ftp => 21,
                ConnectionProtocol.Ftps => 21,
                ConnectionProtocol.Sftp => 22,
                _ => 22
            };
        }
    }
}
