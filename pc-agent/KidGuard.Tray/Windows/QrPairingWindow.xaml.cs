using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;
using QRCoder;

namespace KidGuard.Tray.Windows;

/// <summary>
/// Generates a compact QR code from the public Android <c>google-services.json</c> file so parents
/// can pair the KidGuard Android app without manually copying files. Strictly rejects PC service account keys.
/// </summary>
public partial class QrPairingWindow : Window
{
    private const string ExpectedAndroidPackageName = "com.kidguard.parent";

    private readonly LocalConfig _localConfig;

    public QrPairingWindow(LocalConfig localConfig)
    {
        _localConfig = localConfig ?? throw new ArgumentNullException(nameof(localConfig));
        InitializeComponent();

        Loaded += (_, _) => TryAutoLoadGoogleServices(showNotFoundMessage: false);
    }

    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void BrowseFileButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chọn tệp cấu hình Android google-services.json",
            Filter = "Cấu hình Firebase Android (google-services.json)|google-services*.json|Tệp JSON (*.json)|*.json|Tất cả tệp (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        string downloadsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads");
        if (Directory.Exists(downloadsDir))
        {
            dialog.InitialDirectory = downloadsDir;
        }

        if (dialog.ShowDialog(this) == true)
        {
            LoadAndGenerateQrFromFile(dialog.FileName);
        }
    }

    private void AutoFindButton_Click(object sender, RoutedEventArgs e)
    {
        TryAutoLoadGoogleServices(showNotFoundMessage: true);
    }

    private void TryAutoLoadGoogleServices(bool showNotFoundMessage)
    {
        string? detectedPath = FindAutoGoogleServicesPath();
        if (!string.IsNullOrWhiteSpace(detectedPath))
        {
            LoadAndGenerateQrFromFile(detectedPath);
            return;
        }

        if (showNotFoundMessage)
        {
            ClearQrDisplay();
            SelectedFileText.Text = "Không tự tìm thấy google-services.json trong ProgramData, Downloads hoặc Desktop.";
            ShowWarning(
                "Không tìm thấy tệp google-services.json",
                "KidGuard đã tìm trong C:\\ProgramData\\KidGuard\\, thư mục Downloads và Desktop nhưng chưa thấy tệp google-services.json. " +
                "Hãy bấm 'Chọn tệp google-services.json...' để chọn thủ công.");
        }
    }

    private static string? FindAutoGoogleServicesPath()
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

        string[] candidates =
        [
            Path.Combine(KidGuardConstants.DataDirectory, "google-services.json"),
            Path.Combine(userProfile, "Downloads", "google-services.json"),
            Path.Combine(desktopDir, "google-services.json"),
            Path.Combine(AppContext.BaseDirectory, "google-services.json")
        ];

        foreach (string path in candidates)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private void LoadAndGenerateQrFromFile(string filePath)
    {
        HideWarning();

        string rawJson;
        try
        {
            rawJson = File.ReadAllText(filePath, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            ClearQrDisplay();
            SelectedFileText.Text = $"Không thể đọc tệp: {filePath}";
            ShowWarning("Không thể đọc tệp đã chọn", $"Đã xảy ra lỗi khi đọc tệp JSON: {ex.Message}");
            return;
        }

        if (!TryBuildQrPayloadFromJson(
                rawJson,
                _localConfig.ConnectionMode,
                _localConfig.CloudFamilyUid,
                out ParsedQrInfo? parsedInfo,
                out string? payloadJson,
                out bool isSecurityViolation,
                out string? errorMessage)
            || parsedInfo is null
            || string.IsNullOrWhiteSpace(payloadJson))
        {
            ClearQrDisplay();
            SelectedFileText.Text = $"Tệp bị từ chối: {Path.GetFileName(filePath)}";
            ShowWarning(
                isSecurityViolation
                    ? "⛔ CẢNH BÁO BẢO MẬT — KHÔNG CHIA SẺ TỆP NÀY!"
                    : "Tệp google-services.json không hợp lệ",
                errorMessage ?? "Không thể trích xuất thông số Android công khai từ tệp đã chọn.");
            return;
        }

        try
        {
            BitmapImage qrBitmap = RenderQrBitmap(payloadJson);
            QrCodeImage.Source = qrBitmap;
            PlaceholderPanel.Visibility = Visibility.Collapsed;
            QrContentPanel.Visibility = Visibility.Visible;

            SelectedFileText.Text = $"Đã nạp: {filePath}";
            string modeLabel = string.Equals(parsedInfo.Mode, KidGuardConstants.ConnectionModeCloudShared, StringComparison.OrdinalIgnoreCase)
                ? "Cloud dùng chung (cloud_shared)"
                : "Tự chủ miễn phí (self_hosted)";
            QrMetaText.Text = $"Dự án: {parsedInfo.ProjectId} • Chế độ: {modeLabel}";
        }
        catch (Exception ex)
        {
            ClearQrDisplay();
            ShowWarning("Không thể tạo hình ảnh mã QR", $"Đã xảy ra lỗi khi hiển thị mã QR: {ex.Message}");
        }
    }

    /// <summary>
    /// Strictly validates <paramref name="rawJson"/>, rejects any PC service account credential,
    /// extracts only the 4 public Android client fields, and serializes the compact KidGuard v1 QR payload.
    /// </summary>
    public static bool TryBuildQrPayloadFromJson(
        string rawJson,
        string? connectionMode,
        string? cloudFamilyUid,
        out ParsedQrInfo? parsedInfo,
        out string? payloadJson,
        out bool isSecurityViolation,
        out string? errorMessage)
    {
        parsedInfo = null;
        payloadJson = null;
        isSecurityViolation = false;
        errorMessage = null;

        string cleaned = (rawJson ?? string.Empty).TrimStart('\uFEFF').Trim();
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            errorMessage = "Tệp JSON đang trống. Vui lòng chọn đúng tệp google-services.json.";
            return false;
        }

        // Fast textual check before JSON parsing to immediately block leaked private keys
        if (cleaned.Contains("\"private_key\"", StringComparison.OrdinalIgnoreCase)
            || cleaned.Contains("BEGIN PRIVATE KEY", StringComparison.OrdinalIgnoreCase))
        {
            isSecurityViolation = true;
            errorMessage = BuildServiceAccountSecurityWarning();
            return false;
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(cleaned);
        }
        catch (JsonException)
        {
            errorMessage = "Tệp không đúng định dạng JSON hợp lệ. Hãy tải lại tệp google-services.json gốc từ Firebase Console.";
            return false;
        }

        using (doc)
        {
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errorMessage = "Cấu trúc JSON không hợp lệ (cần đối tượng JSON của google-services.json).";
                return false;
            }

            if (IsServiceAccountJson(root))
            {
                isSecurityViolation = true;
                errorMessage = BuildServiceAccountSecurityWarning();
                return false;
            }

            if (!TryGetPropertyCaseInsensitive(root, "project_info", out JsonElement projectInfo)
                || projectInfo.ValueKind != JsonValueKind.Object)
            {
                errorMessage = "Thiếu mục \"project_info\" trong tệp. Hãy chắc chắn bạn đang chọn đúng tệp google-services.json (Android).";
                return false;
            }

            string projectId = ReadStringProperty(projectInfo, "project_id");
            string messagingSenderId = ReadStringProperty(projectInfo, "project_number");

            if (!TryGetPropertyCaseInsensitive(root, "client", out JsonElement clients)
                || clients.ValueKind != JsonValueKind.Array
                || clients.GetArrayLength() == 0)
            {
                errorMessage = "Thiếu danh sách ứng dụng Android (\"client\") trong tệp google-services.json.";
                return false;
            }

            JsonElement? selectedClient = SelectAndroidClient(clients);
            if (!selectedClient.HasValue)
            {
                errorMessage = "Không tìm thấy cấu hình ứng dụng Android hợp lệ trong mục \"client\".";
                return false;
            }

            string appId = string.Empty;
            if (TryGetPropertyCaseInsensitive(selectedClient.Value, "client_info", out JsonElement clientInfo)
                && clientInfo.ValueKind == JsonValueKind.Object)
            {
                appId = ReadStringProperty(clientInfo, "mobilesdk_app_id");
            }

            string apiKey = ReadFirstApiKey(selectedClient.Value);

            var missing = new List<string>(4);
            if (string.IsNullOrWhiteSpace(projectId))
            {
                missing.Add("project_info.project_id");
            }

            if (string.IsNullOrWhiteSpace(messagingSenderId))
            {
                missing.Add("project_info.project_number");
            }

            if (string.IsNullOrWhiteSpace(appId))
            {
                missing.Add("client_info.mobilesdk_app_id");
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                missing.Add("api_key[0].current_key");
            }

            if (missing.Count > 0)
            {
                errorMessage = $"Tệp google-services.json thiếu thông số bắt buộc: {string.Join(", ", missing)}.";
                return false;
            }

            string normalizedMode = string.Equals(
                connectionMode?.Trim(),
                KidGuardConstants.ConnectionModeCloudShared,
                StringComparison.OrdinalIgnoreCase)
                ? KidGuardConstants.ConnectionModeCloudShared
                : KidGuardConstants.ConnectionModeSelfHosted;

            string? trimmedFamilyUid = string.Equals(normalizedMode, KidGuardConstants.ConnectionModeCloudShared, StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(cloudFamilyUid)
                ? cloudFamilyUid.Trim()
                : null;

            using var buffer = new MemoryStream();
            using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false }))
            {
                writer.WriteStartObject();
                writer.WriteNumber("kg_qr", 1);
                writer.WriteString("projectId", projectId);
                writer.WriteString("apiKey", apiKey);
                writer.WriteString("appId", appId);
                writer.WriteString("messagingSenderId", messagingSenderId);
                writer.WriteString("mode", normalizedMode);
                if (!string.IsNullOrWhiteSpace(trimmedFamilyUid))
                {
                    writer.WriteString("cloudFamilyUid", trimmedFamilyUid);
                }

                writer.WriteEndObject();
            }

            payloadJson = Encoding.UTF8.GetString(buffer.ToArray());
            parsedInfo = new ParsedQrInfo(projectId, apiKey, appId, messagingSenderId, normalizedMode);
            return true;
        }
    }

    private static bool IsServiceAccountJson(JsonElement root)
    {
        foreach (JsonProperty prop in root.EnumerateObject())
        {
            if (prop.Name.Equals("private_key", StringComparison.OrdinalIgnoreCase)
                || prop.Name.Equals("private_key_id", StringComparison.OrdinalIgnoreCase)
                || prop.Name.Equals("client_email", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (prop.Name.Equals("type", StringComparison.OrdinalIgnoreCase)
                && prop.Value.ValueKind == JsonValueKind.String
                && string.Equals(prop.Value.GetString()?.Trim(), "service_account", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string BuildServiceAccountSecurityWarning()
    {
        return "Tệp firebase-admin.json (Service Account) chứa khóa bí mật CHỈ dùng riêng cho máy tính PC và TUYỆT ĐỐI KHÔNG ĐƯỢC chia sẻ dưới dạng mã QR!\n\n" +
               "Vui lòng chọn tệp google-services.json (cấu hình Android công khai) tải từ Firebase Console -> Project Settings -> Your apps (Android).";
    }

    private static JsonElement? SelectAndroidClient(JsonElement clientsArray)
    {
        JsonElement? firstValid = null;

        foreach (JsonElement item in clientsArray.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            firstValid ??= item;

            if (TryGetPropertyCaseInsensitive(item, "client_info", out JsonElement clientInfo)
                && clientInfo.ValueKind == JsonValueKind.Object
                && TryGetPropertyCaseInsensitive(clientInfo, "android_client_info", out JsonElement androidInfo)
                && androidInfo.ValueKind == JsonValueKind.Object)
            {
                string pkg = ReadStringProperty(androidInfo, "package_name");
                if (string.Equals(pkg, ExpectedAndroidPackageName, StringComparison.OrdinalIgnoreCase))
                {
                    return item;
                }
            }
        }

        return firstValid;
    }

    private static string ReadFirstApiKey(JsonElement clientElement)
    {
        if (!TryGetPropertyCaseInsensitive(clientElement, "api_key", out JsonElement apiKeys)
            || apiKeys.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        foreach (JsonElement keyEntry in apiKeys.EnumerateArray())
        {
            if (keyEntry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string candidate = ReadStringProperty(keyEntry, "current_key");
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                return candidate;
            }
        }

        return string.Empty;
    }

    private static string ReadStringProperty(JsonElement obj, string propertyName)
    {
        if (TryGetPropertyCaseInsensitive(obj, propertyName, out JsonElement value)
            && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString()?.Trim() ?? string.Empty;
        }

        return string.Empty;
    }

    private static bool TryGetPropertyCaseInsensitive(JsonElement obj, string propertyName, out JsonElement value)
    {
        if (obj.TryGetProperty(propertyName, out value))
        {
            return true;
        }

        foreach (JsonProperty prop in obj.EnumerateObject())
        {
            if (prop.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static BitmapImage RenderQrBitmap(string payloadJson)
    {
        using var qrGenerator = new QRCodeGenerator();
        using QRCodeData qrCodeData = qrGenerator.CreateQrCode(payloadJson, QRCodeGenerator.ECCLevel.M);
        using var pngQrCode = new PngByteQRCode(qrCodeData);
        byte[] pngBytes = pngQrCode.GetGraphic(10);

        using var ms = new MemoryStream(pngBytes);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = ms;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private void ClearQrDisplay()
    {
        QrCodeImage.Source = null;
        QrMetaText.Text = string.Empty;
        QrContentPanel.Visibility = Visibility.Collapsed;
        PlaceholderPanel.Visibility = Visibility.Visible;
    }

    private void ShowWarning(string title, string body)
    {
        WarningTitleText.Text = title;
        WarningBodyText.Text = body;
        WarningBanner.Visibility = Visibility.Visible;
    }

    private void HideWarning()
    {
        WarningBanner.Visibility = Visibility.Collapsed;
    }

    public sealed record ParsedQrInfo(
        string ProjectId,
        string ApiKey,
        string AppId,
        string MessagingSenderId,
        string Mode);
}
