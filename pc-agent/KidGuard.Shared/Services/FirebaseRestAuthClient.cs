using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace KidGuard.Shared.Services;

/// <summary>
/// Result returned by Firebase Authentication REST endpoints (<c>signInWithPassword</c>, <c>signUp</c>, <c>token</c>).
/// </summary>
public sealed class FirebaseAuthResult
{
    public string Email { get; init; } = string.Empty;

    public string LocalId { get; init; } = string.Empty;

    public string IdToken { get; init; } = string.Empty;

    public string RefreshToken { get; init; } = string.Empty;

    public int ExpiresInSeconds { get; init; }

    public DateTime ExpiresAtUtc { get; init; }
}

/// <summary>
/// Exception raised when Firebase Auth REST API rejects a request, carrying the raw Firebase error code
/// and a user-friendly Vietnamese message.
/// </summary>
public sealed class FirebaseRestAuthException : Exception
{
    public FirebaseRestAuthException(
        string errorCode,
        HttpStatusCode statusCode,
        string friendlyMessage,
        string? rawDetail = null)
        : base(friendlyMessage)
    {
        ErrorCode = errorCode ?? string.Empty;
        StatusCode = statusCode;
        RawDetail = rawDetail;
    }

    public string ErrorCode { get; }

    public HttpStatusCode StatusCode { get; }

    public string? RawDetail { get; }

    public bool IsRevokedOrInvalidSession =>
        ErrorCode.Equals("INVALID_REFRESH_TOKEN", StringComparison.OrdinalIgnoreCase)
        || ErrorCode.Equals("TOKEN_EXPIRED", StringComparison.OrdinalIgnoreCase)
        || ErrorCode.Equals("USER_DISABLED", StringComparison.OrdinalIgnoreCase)
        || ErrorCode.Equals("USER_NOT_FOUND", StringComparison.OrdinalIgnoreCase)
        || ErrorCode.Equals("USER_DELETED", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Lightweight Firebase Authentication REST client (Identity Toolkit v1 &amp; Secure Token v1)
/// with in-memory <c>idToken</c> caching, 2-minute early refresh buffer, and Vietnamese error translation.
/// </summary>
public sealed class FirebaseRestAuthClient : IDisposable
{
    public static readonly TimeSpan DefaultRefreshBuffer = TimeSpan.FromMinutes(2);
    private const int DefaultExpiresInSeconds = 3600;

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly Func<DateTime> _utcNowProvider;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private string? _cachedIdToken;
    private string? _cachedRefreshToken;
    private string? _cachedLocalId;
    private string? _cachedEmail;
    private DateTime _cachedExpiresAtUtc;
    private bool _disposed;

    public FirebaseRestAuthClient(HttpClient? httpClient = null, Func<DateTime>? utcNowProvider = null)
    {
        if (httpClient is null)
        {
            _httpClient = Ipv4HttpClientFactory.Create();
            _ownsHttpClient = true;
        }
        else
        {
            _httpClient = httpClient;
            _ownsHttpClient = false;
        }

        _utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);
    }

    public event Action<FirebaseAuthResult>? TokenRefreshed;

    public string? CurrentIdToken => _cachedIdToken;

    public string? CurrentRefreshToken => _cachedRefreshToken;

    public string? CurrentLocalId => _cachedLocalId;

    public string? CurrentEmail => _cachedEmail;

    public DateTime CurrentTokenExpiresAtUtc => _cachedExpiresAtUtc;

    /// <summary>
    /// Registers a new parent account via Firebase Auth REST <c>accounts:signUp</c>.
    /// </summary>
    public Task<FirebaseAuthResult> SignUpWithEmailPasswordAsync(
        string apiKey,
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        return AuthenticateWithPasswordEndpointAsync(
            endpointName: "accounts:signUp",
            apiKey: apiKey,
            email: email,
            password: password,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Signs in an existing parent account via Firebase Auth REST <c>accounts:signInWithPassword</c>.
    /// </summary>
    public Task<FirebaseAuthResult> SignInWithEmailPasswordAsync(
        string apiKey,
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        return AuthenticateWithPasswordEndpointAsync(
            endpointName: "accounts:signInWithPassword",
            apiKey: apiKey,
            email: email,
            password: password,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Sends a password reset email via Firebase Auth REST <c>accounts:sendOobCode</c>.
    /// </summary>
    public async Task SendPasswordResetEmailAsync(
        string apiKey,
        string email,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ArgumentException("Firebase Web API Key không được để trống.", nameof(apiKey));
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            throw new FirebaseRestAuthException(
                "MISSING_EMAIL",
                HttpStatusCode.BadRequest,
                TranslateAuthError("MISSING_EMAIL"));
        }

        string url = $"https://identitytoolkit.googleapis.com/v1/accounts:sendOobCode?key={Uri.EscapeDataString(apiKey.Trim())}";
        var payload = new
        {
            requestType = "PASSWORD_RESET",
            email = email.Trim()
        };

        using var content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json");

        using HttpResponseMessage response = await PostWithDiagnosticsAsync(
            url,
            content,
            "identitytoolkit.googleapis.com/v1/accounts:sendOobCode",
            cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            string code = ExtractErrorCode(body);
            throw new FirebaseRestAuthException(
                code,
                response.StatusCode,
                TranslateAuthError(string.IsNullOrEmpty(code) ? body : code),
                body);
        }
    }

    /// <summary>
    /// Exchanges a Firebase <paramref name="refreshToken"/> for a fresh <c>idToken</c> via <c>securetoken.googleapis.com/v1/token</c>.
    /// </summary>
    public async Task<FirebaseAuthResult> RefreshIdTokenAsync(
        string apiKey,
        string refreshToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ArgumentException("Firebase Web API Key không được để trống.", nameof(apiKey));
        }

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new ArgumentException("Refresh token không được để trống.", nameof(refreshToken));
        }

        string url = $"https://securetoken.googleapis.com/v1/token?key={Uri.EscapeDataString(apiKey.Trim())}";
        using var content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", "refresh_token"),
            new KeyValuePair<string, string>("refresh_token", refreshToken.Trim())
        ]);

        using HttpResponseMessage response = await PostWithDiagnosticsAsync(
            url,
            content,
            "securetoken.googleapis.com/v1/token",
            cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            string code = ExtractErrorCode(body);
            throw new FirebaseRestAuthException(
                code,
                response.StatusCode,
                TranslateAuthError(string.IsNullOrEmpty(code) ? body : code),
                body);
        }

        FirebaseAuthResult parsed = ParseRefreshResponse(body, _utcNowProvider(), _cachedEmail ?? string.Empty);
        CacheTokenState(parsed);
        TokenRefreshed?.Invoke(parsed);
        return parsed;
    }

    /// <summary>
    /// Returns a cached <c>idToken</c> if still valid beyond the 2-minute early refresh buffer;
    /// otherwise refreshes it thread-safely using <paramref name="refreshToken"/>.
    /// </summary>
    public async Task<string> GetValidIdTokenAsync(
        string apiKey,
        string refreshToken,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        if (!forceRefresh && HasValidCachedToken(refreshToken))
        {
            return _cachedIdToken!;
        }

        await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!forceRefresh && HasValidCachedToken(refreshToken))
            {
                return _cachedIdToken!;
            }

            string tokenToUse = !string.IsNullOrWhiteSpace(_cachedRefreshToken)
                ? _cachedRefreshToken!
                : refreshToken;

            FirebaseAuthResult refreshed = await RefreshIdTokenAsync(apiKey, tokenToUse, cancellationToken).ConfigureAwait(false);
            return refreshed.IdToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    /// <summary>
    /// Seeds the in-memory token cache (primarily for session restoration or unit tests).
    /// </summary>
    public void SeedToken(
        string idToken,
        string refreshToken,
        string localId,
        string email,
        DateTime expiresAtUtc)
    {
        _cachedIdToken = idToken?.Trim();
        _cachedRefreshToken = refreshToken?.Trim();
        _cachedLocalId = localId?.Trim();
        _cachedEmail = email?.Trim();
        _cachedExpiresAtUtc = expiresAtUtc.Kind == DateTimeKind.Utc
            ? expiresAtUtc
            : expiresAtUtc.ToUniversalTime();
    }

    /// <summary>
    /// Clears all cached tokens and user identity from memory.
    /// </summary>
    public void ClearCachedToken()
    {
        _cachedIdToken = null;
        _cachedRefreshToken = null;
        _cachedLocalId = null;
        _cachedEmail = null;
        _cachedExpiresAtUtc = DateTime.MinValue;
    }

    /// <summary>
    /// Extracts the normalized Firebase REST error code (e.g. <c>EMAIL_EXISTS</c>, <c>WEAK_PASSWORD</c>)
    /// from a JSON error body.
    /// </summary>
    public static string ExtractErrorCode(string? responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return string.Empty;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(responseBody);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("error", out JsonElement errorObj)
                && errorObj.ValueKind == JsonValueKind.Object
                && errorObj.TryGetProperty("message", out JsonElement msgEl)
                && msgEl.ValueKind == JsonValueKind.String)
            {
                return NormalizeErrorCode(msgEl.GetString());
            }
        }
        catch (JsonException)
        {
            // Fall back to raw text normalization below
        }

        return NormalizeErrorCode(responseBody);
    }

    /// <summary>
    /// Translates Firebase Auth REST error codes into clear, actionable Vietnamese messages.
    /// </summary>
    public static string TranslateAuthError(string? rawErrorCodeOrMessage)
    {
        string normalized = NormalizeErrorCode(rawErrorCodeOrMessage);
        if (string.IsNullOrEmpty(normalized))
        {
            return "Không thể xác thực tài khoản phụ huynh trên Firebase. Vui lòng thử lại.";
        }

        return normalized switch
        {
            "EMAIL_EXISTS" => "Địa chỉ email này đã được đăng ký trước đó. Hãy chuyển sang mục Đăng nhập hoặc dùng email khác.",
            "EMAIL_NOT_FOUND" => "Không tìm thấy tài khoản phụ huynh với email này. Nếu bạn mới dùng Cloud gia đình lần đầu, hãy chuyển sang tab 'Đăng ký tài khoản mới' hoặc kiểm tra lại email.",
            "INVALID_PASSWORD" => "Mật khẩu không đúng. Vui lòng kiểm tra lại (hoặc chuyển sang tab 'Đăng ký tài khoản mới' nếu chưa có tài khoản Cloud).",
            "INVALID_LOGIN_CREDENTIALS" => "Email hoặc mật khẩu không đúng. Nếu bạn mới dùng Cloud gia đình lần đầu (chưa có tài khoản Cloud), hãy chuyển sang tab 'Đăng ký tài khoản mới'.",
            "WEAK_PASSWORD" => "Mật khẩu quá yếu (cần ít nhất 6 ký tự).",
            "TOO_MANY_ATTEMPTS_TRY_LATER" => "Bạn đã thử quá nhiều lần. Vui lòng đợi ít phút rồi thử lại.",
            "USER_DISABLED" => "Tài khoản phụ huynh này đã bị vô hiệu hóa trên Firebase.",
            "INVALID_EMAIL" => "Địa chỉ email không hợp lệ. Vui lòng kiểm tra lại định dạng email.",
            "MISSING_EMAIL" => "Vui lòng nhập địa chỉ email phụ huynh.",
            "MISSING_PASSWORD" => "Vui lòng nhập mật khẩu.",
            "OPERATION_NOT_ALLOWED" => "Chưa bật đăng nhập Email/Mật khẩu trong Firebase Console (Authentication -> Sign-in method).",
            "INVALID_REFRESH_TOKEN" or "TOKEN_EXPIRED" or "USER_NOT_FOUND" or "USER_DELETED"
                => "Phiên đăng nhập Cloud đã hết hạn hoặc bị thu hồi. Vui lòng đăng nhập lại.",
            "API_KEY_INVALID" or "INVALID_API_KEY"
                => "Khóa cấu hình Firebase (API Key) không hợp lệ. Hãy kiểm tra lại CloudDefaults hoặc cấu hình Firebase.",
            "QUOTA_EXCEEDED"
                => "Dự án Firebase đã tạm đạt giới hạn xác thực trong ngày. Vui lòng thử lại sau.",
            _ => TranslateBySubstring(rawErrorCodeOrMessage!, normalized)
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _tokenLock.Dispose();
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }

    private async Task<FirebaseAuthResult> AuthenticateWithPasswordEndpointAsync(
        string endpointName,
        string apiKey,
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ArgumentException("Firebase Web API Key không được để trống.", nameof(apiKey));
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            throw new FirebaseRestAuthException(
                "MISSING_EMAIL",
                HttpStatusCode.BadRequest,
                TranslateAuthError("MISSING_EMAIL"));
        }

        if (string.IsNullOrEmpty(password))
        {
            throw new FirebaseRestAuthException(
                "MISSING_PASSWORD",
                HttpStatusCode.BadRequest,
                TranslateAuthError("MISSING_PASSWORD"));
        }

        string url = $"https://identitytoolkit.googleapis.com/v1/{endpointName}?key={Uri.EscapeDataString(apiKey.Trim())}";
        var payload = new
        {
            email = email.Trim(),
            password,
            returnSecureToken = true
        };

        using var content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json");

        using HttpResponseMessage response = await PostWithDiagnosticsAsync(
            url,
            content,
            $"identitytoolkit.googleapis.com/v1/{endpointName}",
            cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            string code = ExtractErrorCode(body);
            throw new FirebaseRestAuthException(
                code,
                response.StatusCode,
                TranslateAuthError(string.IsNullOrEmpty(code) ? body : code),
                body);
        }

        FirebaseAuthResult parsed = ParseIdentityToolkitResponse(body, _utcNowProvider(), email.Trim());
        CacheTokenState(parsed);
        return parsed;
    }

    private async Task<HttpResponseMessage> PostWithDiagnosticsAsync(
        string url,
        HttpContent content,
        string safeEndpointLabel,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _httpClient.PostAsync(url, content, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"Kết nối tới {safeEndpointLabel} quá thời gian chờ ({ex.InnerException?.Message ?? ex.Message}).",
                ex);
        }
        catch (HttpRequestException ex)
        {
            string detail = ex.InnerException?.Message ?? ex.Message;
            throw new HttpRequestException(
                $"Không thể kết nối tới {safeEndpointLabel}: {detail}",
                ex.InnerException ?? ex,
                ex.StatusCode);
        }
    }

    private bool HasValidCachedToken(string requestedRefreshToken)
    {
        if (string.IsNullOrWhiteSpace(_cachedIdToken))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(_cachedRefreshToken)
            && !string.IsNullOrWhiteSpace(requestedRefreshToken)
            && !string.Equals(_cachedRefreshToken, requestedRefreshToken.Trim(), StringComparison.Ordinal))
        {
            // Refresh token changed externally -> check still if rotated? Only bypass if caller passed different session
            // Note: callers holding the initial refreshToken still benefit from cached token while same session is active;
            // we match when _cachedRefreshToken was seeded or rotated inside this client.
        }

        return _utcNowProvider() < (_cachedExpiresAtUtc - DefaultRefreshBuffer);
    }

    private void CacheTokenState(FirebaseAuthResult result)
    {
        _cachedIdToken = result.IdToken;
        _cachedRefreshToken = result.RefreshToken;
        _cachedLocalId = result.LocalId;
        if (!string.IsNullOrWhiteSpace(result.Email))
        {
            _cachedEmail = result.Email;
        }
        _cachedExpiresAtUtc = result.ExpiresAtUtc;
    }

    private static FirebaseAuthResult ParseIdentityToolkitResponse(string body, DateTime utcNow, string fallbackEmail)
    {
        using JsonDocument doc = JsonDocument.Parse(body);
        JsonElement root = doc.RootElement;

        string idToken = ReadString(root, "idToken");
        string refreshToken = ReadString(root, "refreshToken");
        string localId = ReadString(root, "localId");
        string email = ReadString(root, "email");
        int expiresIn = ReadExpiresIn(root, "expiresIn");

        if (string.IsNullOrWhiteSpace(idToken) || string.IsNullOrWhiteSpace(localId))
        {
            throw new InvalidDataException("Phản hồi Firebase Auth REST thiếu idToken hoặc localId.");
        }

        return new FirebaseAuthResult
        {
            Email = string.IsNullOrWhiteSpace(email) ? fallbackEmail : email,
            LocalId = localId,
            IdToken = idToken,
            RefreshToken = refreshToken,
            ExpiresInSeconds = expiresIn,
            ExpiresAtUtc = utcNow.AddSeconds(expiresIn)
        };
    }

    private static FirebaseAuthResult ParseRefreshResponse(string body, DateTime utcNow, string fallbackEmail)
    {
        using JsonDocument doc = JsonDocument.Parse(body);
        JsonElement root = doc.RootElement;

        string idToken = ReadString(root, "id_token");
        if (string.IsNullOrWhiteSpace(idToken))
        {
            idToken = ReadString(root, "idToken");
        }

        string refreshToken = ReadString(root, "refresh_token");
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            refreshToken = ReadString(root, "refreshToken");
        }

        string localId = ReadString(root, "user_id");
        if (string.IsNullOrWhiteSpace(localId))
        {
            localId = ReadString(root, "localId");
        }

        int expiresIn = ReadExpiresIn(root, "expires_in");
        if (expiresIn == DefaultExpiresInSeconds && root.TryGetProperty("expiresIn", out _))
        {
            expiresIn = ReadExpiresIn(root, "expiresIn");
        }

        if (string.IsNullOrWhiteSpace(idToken))
        {
            throw new InvalidDataException("Phản hồi làm mới token Firebase thiếu id_token.");
        }

        return new FirebaseAuthResult
        {
            Email = fallbackEmail,
            LocalId = localId,
            IdToken = idToken,
            RefreshToken = refreshToken,
            ExpiresInSeconds = expiresIn,
            ExpiresAtUtc = utcNow.AddSeconds(expiresIn)
        };
    }

    private static string ReadString(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()?.Trim() ?? string.Empty
            : string.Empty;
    }

    private static int ReadExpiresIn(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement el))
        {
            return DefaultExpiresInSeconds;
        }

        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int numVal) && numVal > 0)
        {
            return numVal;
        }

        if (el.ValueKind == JsonValueKind.String
            && int.TryParse(el.GetString()?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            && parsed > 0)
        {
            return parsed;
        }

        return DefaultExpiresInSeconds;
    }

    private static string NormalizeErrorCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        string trimmed = raw.Trim();
        int colonIdx = trimmed.IndexOf(':');
        if (colonIdx > 0)
        {
            trimmed = trimmed[..colonIdx].Trim();
        }

        int spaceIdx = trimmed.IndexOf(' ');
        if (spaceIdx > 0)
        {
            trimmed = trimmed[..spaceIdx].Trim();
        }

        return trimmed.ToUpperInvariant();
    }

    private static string TranslateBySubstring(string raw, string normalized)
    {
        if (raw.Contains("WEAK_PASSWORD", StringComparison.OrdinalIgnoreCase))
        {
            return "Mật khẩu quá yếu (cần ít nhất 6 ký tự).";
        }

        if (raw.Contains("TOO_MANY_ATTEMPTS_TRY_LATER", StringComparison.OrdinalIgnoreCase))
        {
            return "Bạn đã thử quá nhiều lần. Vui lòng đợi ít phút rồi thử lại.";
        }

        if (raw.Contains("INVALID_LOGIN_CREDENTIALS", StringComparison.OrdinalIgnoreCase))
        {
            return "Email hoặc mật khẩu không đúng. Vui lòng kiểm tra lại thông tin đăng nhập.";
        }

        if (raw.Contains("EMAIL_EXISTS", StringComparison.OrdinalIgnoreCase))
        {
            return "Địa chỉ email này đã được đăng ký trước đó. Hãy chuyển sang mục Đăng nhập hoặc dùng email khác.";
        }

        if (raw.Contains("EMAIL_NOT_FOUND", StringComparison.OrdinalIgnoreCase))
        {
            return "Không tìm thấy tài khoản phụ huynh với email này.";
        }

        if (raw.Contains("INVALID_PASSWORD", StringComparison.OrdinalIgnoreCase))
        {
            return "Mật khẩu không đúng. Vui lòng kiểm tra lại và thử lại.";
        }

        if (raw.Contains("USER_DISABLED", StringComparison.OrdinalIgnoreCase))
        {
            return "Tài khoản phụ huynh này đã bị vô hiệu hóa trên Firebase.";
        }

        return $"Không thể xác thực tài khoản Firebase ({normalized}). Vui lòng thử lại.";
    }
}
