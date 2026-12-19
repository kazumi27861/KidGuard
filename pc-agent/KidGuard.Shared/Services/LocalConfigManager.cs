using System.Text.Json;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;

namespace KidGuard.Shared.Services;

/// <summary>
/// Loads, initializes, and saves the machine-local configuration file.
/// </summary>
public static class LocalConfigManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Loads local configuration from disk, creating or backfilling defaults (including a hardware-derived DeviceId) if missing.
    /// </summary>
    public static LocalConfig LoadOrCreate(string? path = null)
    {
        string targetPath = string.IsNullOrWhiteSpace(path) ? KidGuardConstants.LocalConfigPath : path;
        EnsureParentDirectory(targetPath);

        LocalConfig? config = null;
        bool shouldSave = false;

        if (File.Exists(targetPath))
        {
            try
            {
                string json = File.ReadAllText(targetPath);
                config = JsonSerializer.Deserialize<LocalConfig>(json, JsonOptions);
            }
            catch (JsonException)
            {
                config = null;
            }
        }

        if (config is null)
        {
            config = new LocalConfig
            {
                DeviceId = HardwareIdProvider.GenerateHardwareDeviceId(),
                DeviceName = Environment.MachineName,
                FirebaseCredentialPath = KidGuardConstants.DefaultFirebaseCredentialPath,
                TelegramBotToken = string.Empty,
                TelegramChatId = 0,
                IsDeviceLinked = false,
                LinkedParentEmail = string.Empty,
                AutoStartWithWindows = true,
                ConnectionMode = KidGuardConstants.ConnectionModeSelfHosted,
                CloudFamilyUid = null
            };
            shouldSave = true;
        }
        else
        {
            if (config.IsDeviceLinked && string.IsNullOrWhiteSpace(config.DeviceId))
            {
                config.DeviceId = HardwareIdProvider.GenerateHardwareDeviceId();
                shouldSave = true;
            }

            if (string.IsNullOrWhiteSpace(config.DeviceName))
            {
                config.DeviceName = Environment.MachineName;
                shouldSave = true;
            }

            if (string.IsNullOrWhiteSpace(config.FirebaseCredentialPath))
            {
                config.FirebaseCredentialPath = KidGuardConstants.DefaultFirebaseCredentialPath;
                shouldSave = true;
            }

            if (string.IsNullOrWhiteSpace(config.ConnectionMode))
            {
                config.ConnectionMode = KidGuardConstants.ConnectionModeSelfHosted;
                shouldSave = true;
            }

            config.DeviceId ??= string.Empty;
            config.LinkedParentEmail ??= string.Empty;
            config.TelegramBotToken ??= string.Empty;
        }

        if (shouldSave)
        {
            Save(config, targetPath);
        }

        return config;
    }

    /// <summary>
    /// Persists the local configuration as indented UTF-8 JSON.
    /// </summary>
    public static void Save(LocalConfig config, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        string targetPath = string.IsNullOrWhiteSpace(path) ? KidGuardConstants.LocalConfigPath : path;
        EnsureParentDirectory(targetPath);

        string json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(targetPath, json);
    }

    /// <summary>
    /// Clears the linked device identity and parent session so the login/link wizard must run again.
    /// </summary>
    public static void ClearDeviceLink(LocalConfig config, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.IsDeviceLinked = false;
        config.LinkedParentEmail = string.Empty;
        config.DeviceId = string.Empty;
        config.DeviceName = Environment.MachineName;
        Save(config, path);
    }

    private static void EnsureParentDirectory(string filePath)
    {
        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
