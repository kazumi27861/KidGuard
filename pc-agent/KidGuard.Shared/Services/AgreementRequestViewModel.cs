using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace KidGuard.Shared.Services;

/// <summary>
/// Pure, WPF-independent ViewModel and HTTP client for the child Agreement Mode section
/// ("🤝 Thỏa thuận &amp; Quy định của con") in <c>StatusWindow</c>.
///
/// Kept free of WPF <c>Window</c> dependencies so xUnit tests run cleanly without STA threads.
///
/// Compatibility note:
/// - Reuses the existing <c>POST /agreement-request</c> endpoint on <c>cloud-relay/</c>
///   using the relay base URL and Firebase ID token from <c>cloud_session.dat</c> (DPAPI) —
///   no URL or token is hardcoded here.
/// - Accepted 24h adjustments from Mobile/Web (P1c) can activate the existing
///   <c>TodayOverride</c> (<c>devices/{deviceId}.todayOverride</c>) or <c>commands</c>
///   mechanism in v3.1.x so the PC applies approved extensions immediately.
/// - TODO(P2): Add a dedicated child-side response toast/notification banner when a parent
///   accepts or declines a specific agreement proposal with a <c>rejectMessage</c>.
/// </summary>
public sealed class AgreementRequestViewModel
{
    public const int MaxNoteLength = 500;
    public const int DoubleClickLockSeconds = 60;
    public const int MaxDailyRequests = 5;

    public static readonly IReadOnlyList<string> ValidRequestTypes =
    [
        "extend_screen_time",
        "extend_sleep_time",
        "open_one_app"
    ];

    private readonly HttpClient _httpClient;
    private readonly Func<DateTimeOffset> _utcNow;
    private bool _isSending;
    private DateTimeOffset? _sendLockUntilUtc;
    private DateTimeOffset? _rateLimitUntilUtc;
    private string _sentDateLocal = string.Empty;
    private int _sentTodayCount;

    public AgreementRequestViewModel(
        HttpClient? httpClient = null,
        Func<DateTimeOffset>? utcNow = null)
    {
        _httpClient = httpClient ?? Ipv4HttpClientFactory.Create();
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    public bool IsAgreementSectionVisible { get; private set; }
    public bool IsFormOpen { get; set; }
    public string RelayBaseUrl { get; private set; } = string.Empty;
    public string IdToken { get; private set; } = string.Empty;
    public string FamilyUid { get; private set; } = string.Empty;
    public string DeviceId { get; private set; } = string.Empty;

    public string QuotaSummaryText { get; set; } = string.Empty;
    public string CurfewSummaryText { get; set; } = string.Empty;
    public IReadOnlyList<string> LimitedApps { get; set; } = [];

    public string SelectedRequestType { get; set; } = "extend_screen_time";
    public string Target { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;

    public string StatusMessage { get; private set; } = string.Empty;
    public string LastIdempotencyKey { get; private set; } = string.Empty;
    public bool IsSending => _isSending;

    public int NoteLength => (Note ?? string.Empty).Trim().Length;
    public bool IsNoteTooLong => NoteLength > MaxNoteLength;

    private void RolloverDailyCounterIfNeeded()
    {
        string today = _utcNow().ToLocalTime().ToString("yyyy-MM-dd");
        if (!string.Equals(_sentDateLocal, today, StringComparison.Ordinal))
        {
            _sentDateLocal = today;
            _sentTodayCount = 0;
        }
    }

    public int RemainingDailyRequests
    {
        get
        {
            RolloverDailyCounterIfNeeded();
            return Math.Max(0, MaxDailyRequests - _sentTodayCount);
        }
    }

    public string DailyQuotaDisplayText
    {
        get
        {
            int left = RemainingDailyRequests;
            return left > 0
                ? $"Còn {left}/{MaxDailyRequests} lượt hôm nay"
                : $"Đã dùng hết {MaxDailyRequests}/{MaxDailyRequests} lượt hôm nay";
        }
    }

    public int CooldownRemainingSeconds
    {
        get
        {
            if (_rateLimitUntilUtc is null)
            {
                return 0;
            }
            double remaining = (_rateLimitUntilUtc.Value - _utcNow()).TotalSeconds;
            return remaining > 0 ? (int)Math.Ceiling(remaining) : 0;
        }
    }

    public string CooldownDisplayText
    {
        get
        {
            int secs = CooldownRemainingSeconds;
            if (secs <= 0)
            {
                return string.Empty;
            }
            int mm = secs / 60;
            int ss = secs % 60;
            return $"Còn {mm:D2} phút {ss:D2} giây nữa con mới có thể gửi lại.";
        }
    }

    public bool IsSendButtonEnabled
    {
        get
        {
            if (!IsAgreementSectionVisible || _isSending || IsNoteTooLong || RemainingDailyRequests <= 0)
            {
                return false;
            }

            if (string.Equals(SelectedRequestType, "open_one_app", StringComparison.Ordinal)
                && string.IsNullOrWhiteSpace(Target))
            {
                return false;
            }

            DateTimeOffset now = _utcNow();
            if (_rateLimitUntilUtc.HasValue && now < _rateLimitUntilUtc.Value)
            {
                return false;
            }

            if (_sendLockUntilUtc.HasValue && now < _sendLockUntilUtc.Value)
            {
                return false;
            }

            return true;
        }
    }

    public void Configure(
        bool experimentalAgreementModeEnabled,
        string? relayBaseUrl = null,
        string? idToken = null,
        string? familyUid = null,
        string? deviceId = null)
    {
        IsAgreementSectionVisible = experimentalAgreementModeEnabled;
        if (!experimentalAgreementModeEnabled)
        {
            IsFormOpen = false;
            return;
        }

        RelayBaseUrl = (relayBaseUrl ?? string.Empty).Trim().TrimEnd('/');
        IdToken = (idToken ?? string.Empty).Trim();
        FamilyUid = (familyUid ?? string.Empty).Trim();
        DeviceId = (deviceId ?? string.Empty).Trim();
    }

    public async Task<AgreementSubmitResult> SendAsync(CancellationToken cancellationToken = default)
    {
        if (!IsAgreementSectionVisible)
        {
            return new AgreementSubmitResult(false, 0, "Agreement mode is disabled.");
        }

        if (IsNoteTooLong)
        {
            StatusMessage = $"Ghi chú tối đa {MaxNoteLength} ký tự.";
            return new AgreementSubmitResult(false, 400, StatusMessage);
        }

        if (!IsSendButtonEnabled)
        {
            string msg = CooldownRemainingSeconds > 0
                ? CooldownDisplayText
                : "Vui lòng chờ một lát trước khi gửi lại.";
            return new AgreementSubmitResult(false, CooldownRemainingSeconds > 0 ? 429 : 0, msg);
        }

        if (string.IsNullOrWhiteSpace(RelayBaseUrl)
            || string.IsNullOrWhiteSpace(IdToken)
            || string.IsNullOrWhiteSpace(FamilyUid)
            || string.IsNullOrWhiteSpace(DeviceId))
        {
            StatusMessage = "Không gửi được, máy tính chưa kết nối Cloud.";
            return new AgreementSubmitResult(false, 0, StatusMessage);
        }

        DateTimeOffset now = _utcNow();
        _isSending = true;
        _sendLockUntilUtc = now.AddSeconds(DoubleClickLockSeconds);

        try
        {
            string idempotencyKey = Guid.NewGuid().ToString();
            LastIdempotencyKey = idempotencyKey;

            var payload = new
            {
                familyUid = FamilyUid,
                deviceId = DeviceId,
                requestType = SelectedRequestType,
                target = string.Equals(SelectedRequestType, "open_one_app", StringComparison.Ordinal)
                    ? Target.Trim()
                    : string.Empty,
                note = (Note ?? string.Empty).Trim()
            };

            string endpoint = $"{RelayBaseUrl}/agreement-request";
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", IdToken);
            request.Headers.TryAddWithoutValidation("X-Idempotency-Key", idempotencyKey);

            using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.OK)
            {
                RolloverDailyCounterIfNeeded();
                _sentTodayCount++;
                StatusMessage = "Đã gửi, bố/mẹ sẽ nhận được thông báo.";
                IsFormOpen = false;
                return new AgreementSubmitResult(true, 200, StatusMessage);
            }

            if ((int)response.StatusCode == 429)
            {
                int retryAfterSec = ParseRetryAfterSeconds(body, response);
                _rateLimitUntilUtc = _utcNow().AddSeconds(retryAfterSec);
                StatusMessage = CooldownDisplayText;
                return new AgreementSubmitResult(false, 429, StatusMessage, retryAfterSec);
            }

            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                _sendLockUntilUtc = null;
                StatusMessage = "Thông tin đề xuất chưa hợp lệ, con kiểm tra lại nhé.";
                return new AgreementSubmitResult(false, 400, StatusMessage);
            }

            _sendLockUntilUtc = null;
            StatusMessage = "Không gửi được, kiểm tra kết nối mạng.";
            return new AgreementSubmitResult(false, (int)response.StatusCode, StatusMessage);
        }
        catch (HttpRequestException)
        {
            _sendLockUntilUtc = null;
            StatusMessage = "Không gửi được, kiểm tra kết nối mạng.";
            return new AgreementSubmitResult(false, 0, StatusMessage);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _sendLockUntilUtc = null;
            StatusMessage = "Không gửi được, kiểm tra kết nối mạng.";
            return new AgreementSubmitResult(false, 0, StatusMessage);
        }
        finally
        {
            _isSending = false;
        }
    }

    private static int ParseRetryAfterSeconds(string jsonBody, HttpResponseMessage response)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(jsonBody);
            if (doc.RootElement.TryGetProperty("retryAfter", out JsonElement el) && el.TryGetInt32(out int val) && val > 0)
            {
                return val;
            }
        }
        catch
        {
            // Fallback to Retry-After header below
        }

        if (response.Headers.RetryAfter?.Delta is TimeSpan delta && delta.TotalSeconds > 0)
        {
            return (int)Math.Ceiling(delta.TotalSeconds);
        }

        return 900;
    }
}

public sealed record AgreementSubmitResult(
    bool Succeeded,
    int StatusCode,
    string Message,
    int RetryAfterSeconds = 0);
