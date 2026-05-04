using System;
using System.Collections.Generic;

namespace FtpClient.WinUI.Models;

public sealed class SavedProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Новое подключение";
    public ConnectionProtocol Protocol { get; set; } = ConnectionProtocol.Sftp;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 22;
    public string Username { get; set; } = string.Empty;
    public string ProtectedPassword { get; set; } = string.Empty;
    public string StartPath { get; set; } = "/";
    public bool UsePassiveMode { get; set; } = true;

    public override string ToString() => Name;
}

public sealed class AppSettings
{
    public List<SavedProfile> Profiles { get; set; } = [];
}
