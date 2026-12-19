namespace KidGuard.Shared.Constants;

/// <summary>
/// Centralized Firebase client and FCM push-relay defaults for KidGuard v3.0.0 Cloud Shared Mode.
/// Maintainers populate these constants once via <c>apply-cloud-config.ps1</c> so Public installers
/// connect immediately without any <c>firebase-admin.json</c> or <c>google-services.json</c> file.
/// </summary>
public static class CloudDefaults
{
    public const string ProjectId = "kidguard-cloud-31680";
    public const string ApiKey = "AIzaSyDUU7CmNW2dYeF43jRasjyRfKMhcUoq_9Q";
    public const string AppId = "1:618904477836:android:0e81b40dbfb89981a25ba9";
    public const string MessagingSenderId = "618904477836";
    public const string StorageBucket = "kidguard-cloud-31680.firebasestorage.app";
    public const string PushRelayUrl = "https://kidguard-fcm-relay.kidguard-fcm-relay.workers.dev";

    /// <summary>
    /// True when all required public Firebase client parameters (<see cref="ProjectId"/>,
    /// <see cref="ApiKey"/>, <see cref="AppId"/>, and <see cref="MessagingSenderId"/>) are configured.
    /// </summary>
    public static bool IsConfigured =>
        IsConfiguredValues(ProjectId, ApiKey, AppId, MessagingSenderId);

    /// <summary>
    /// True when <see cref="PushRelayUrl"/> is configured with a valid HTTP(S) endpoint.
    /// </summary>
    public static bool HasPushRelay => IsValidHttpUrl(PushRelayUrl);

    /// <summary>
    /// Validates the compiled <see cref="CloudDefaults"/> constants, throwing <see cref="InvalidOperationException"/>
    /// if any required field is missing or <see cref="PushRelayUrl"/> is malformed.
    /// </summary>
    public static void Validate() =>
        ValidateValues(ProjectId, ApiKey, AppId, MessagingSenderId, PushRelayUrl);

    /// <summary>
    /// Pure helper used by <see cref="IsConfigured"/> and unit tests to evaluate whether required client fields are set.
    /// </summary>
    public static bool IsConfiguredValues(
        string? projectId,
        string? apiKey,
        string? appId,
        string? messagingSenderId)
    {
        return !IsPlaceholderOrEmpty(projectId)
            && !IsPlaceholderOrEmpty(apiKey)
            && !IsPlaceholderOrEmpty(appId)
            && !IsPlaceholderOrEmpty(messagingSenderId);
    }

    /// <summary>
    /// Pure helper that checks whether a PC REST Cloud session can run with at least <paramref name="projectId"/>
    /// and <paramref name="apiKey"/>.
    /// </summary>
    public static bool CanUsePcCloudAuth(string? projectId, string? apiKey)
    {
        return !IsPlaceholderOrEmpty(projectId) && !IsPlaceholderOrEmpty(apiKey);
    }

    /// <summary>
    /// Validates candidate cloud configuration values, throwing <see cref="InvalidOperationException"/> with details on failure.
    /// </summary>
    public static void ValidateValues(
        string? projectId,
        string? apiKey,
        string? appId,
        string? messagingSenderId,
        string? pushRelayUrl = null)
    {
        var missing = new List<string>(4);
        if (IsPlaceholderOrEmpty(projectId))
        {
            missing.Add(nameof(ProjectId));
        }

        if (IsPlaceholderOrEmpty(apiKey))
        {
            missing.Add(nameof(ApiKey));
        }

        if (IsPlaceholderOrEmpty(appId))
        {
            missing.Add(nameof(AppId));
        }

        if (IsPlaceholderOrEmpty(messagingSenderId))
        {
            missing.Add(nameof(MessagingSenderId));
        }

        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"CloudDefaults chưa được cấu hình đầy đủ (thiếu: {string.Join(", ", missing)}). " +
                "Hãy chạy apply-cloud-config.ps1 với tệp cloud-config.json hợp lệ hoặc chuyển sang chế độ Tự chủ Firebase riêng.");
        }

        if (!string.IsNullOrWhiteSpace(pushRelayUrl) && !IsValidHttpUrl(pushRelayUrl))
        {
            throw new InvalidOperationException(
                "CloudDefaults.PushRelayUrl phải là URL http:// hoặc https:// hợp lệ.");
        }
    }

    /// <summary>
    /// Returns true when <paramref name="url"/> is a valid absolute HTTP or HTTPS URL.
    /// </summary>
    public static bool IsValidHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
    }

    private static bool IsPlaceholderOrEmpty(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        string trimmed = value.Trim();
        return trimmed.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("REPLACE_", StringComparison.OrdinalIgnoreCase)
            || (trimmed.StartsWith('<') && trimmed.EndsWith('>'));
    }
}
