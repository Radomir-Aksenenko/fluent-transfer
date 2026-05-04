using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FtpClient.WinUI.Models;

namespace FtpClient.WinUI.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath;

    public SettingsService()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var directory = Path.Combine(appData, "FtpClient.WinUI");
        Directory.CreateDirectory(directory);
        _settingsPath = Path.Combine(directory, "settings.json");
    }

    public AppSettings Load()
    {
        if (!File.Exists(_settingsPath))
        {
            return new AppSettings();
        }

        var json = File.ReadAllText(_settingsPath);
        return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(_settingsPath, json);
    }

    public SavedProfile SaveProfile(AppSettings settings, string? existingName, ConnectionSettings connectionSettings, string password)
    {
        connectionSettings.Normalize();
        var profile = string.IsNullOrWhiteSpace(existingName)
            ? null
            : settings.Profiles.FirstOrDefault(item => string.Equals(item.Name, existingName, StringComparison.CurrentCultureIgnoreCase));

        profile ??= new SavedProfile { Id = Guid.NewGuid() };
        profile.Name = string.IsNullOrWhiteSpace(existingName) ? connectionSettings.DisplayName : existingName.Trim();
        profile.Protocol = connectionSettings.Protocol;
        profile.Host = connectionSettings.Host;
        profile.Port = connectionSettings.Port;
        profile.Username = connectionSettings.Username;
        profile.ProtectedPassword = Protect(password);
        profile.StartPath = connectionSettings.StartPath;
        profile.UsePassiveMode = connectionSettings.UsePassiveMode;

        if (!settings.Profiles.Any(item => item.Id == profile.Id))
        {
            settings.Profiles.Add(profile);
        }

        Save(settings);
        return profile;
    }

    public static ConnectionSettings ToConnectionSettings(SavedProfile profile)
    {
        return new ConnectionSettings
        {
            Protocol = profile.Protocol,
            Host = profile.Host,
            Port = profile.Port,
            Username = profile.Username,
            Password = Unprotect(profile.ProtectedPassword),
            StartPath = profile.StartPath,
            UsePassiveMode = profile.UsePassiveMode
        };
    }

    public static string Protect(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var bytes = Encoding.UTF8.GetBytes(value);
        var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(protectedBytes);
    }

    public static string Unprotect(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        try
        {
            var bytes = Convert.FromBase64String(value);
            var unprotectedBytes = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(unprotectedBytes);
        }
        catch
        {
            return string.Empty;
        }
    }
}
