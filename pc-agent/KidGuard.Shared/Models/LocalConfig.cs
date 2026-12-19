using KidGuard.Shared.Constants;

namespace KidGuard.Shared.Models;

/// <summary>
/// Machine-local configuration persisted at C:\ProgramData\KidGuard\local_config.json.
/// </summary>
public sealed class LocalConfig
{
    public string DeviceId { get; set; } = string.Empty;

    public string DeviceName { get; set; } = Environment.MachineName;

    public string FirebaseCredentialPath { get; set; } = KidGuardConstants.DefaultFirebaseCredentialPath;

    public string TelegramBotToken { get; set; } = string.Empty;

    public long TelegramChatId { get; set; } = 0;

    public bool IsDeviceLinked { get; set; } = false;

    public string LinkedParentEmail { get; set; } = string.Empty;

    public bool AutoStartWithWindows { get; set; } = true;

    public DateTime? LastUpdateCheckUtc { get; set; }

    public string ConnectionMode { get; set; } = KidGuardConstants.ConnectionModeSelfHosted;

    public string? CloudFamilyUid { get; set; }
}
