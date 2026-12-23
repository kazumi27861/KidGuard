using System.Windows;
using System.Windows.Input;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;
using KidGuard.Tray.Services;

namespace KidGuard.Tray.Windows;

/// <summary>
/// Displays device identity, connection mode, parent auth state, global configuration, and live entertainment counters.
/// </summary>
public partial class StatusWindow : Window
{
    private readonly Action? _onOpenQrPairing;
    private readonly Action? _onOpenLogin;
    private readonly AgreementRequestViewModel _agreementVm = new();
    private LocalConfig? _lastLocalConfig;

    public StatusWindow(Action? onOpenQrPairing = null, Action? onOpenLogin = null)
    {
        _onOpenQrPairing = onOpenQrPairing;
        _onOpenLogin = onOpenLogin;
        InitializeComponent();
        HeaderTitleText.Text = $"Trạng thái KidGuard Agent v{KidGuardConstants.AppVersion}";
        Title = $"KidGuard v{KidGuardConstants.AppVersion} - Trạng thái";
    }

    public void UpdateInfo(
        LocalConfig localConfig,
        GlobalConfig globalConfig,
        string connectionStatus,
        DateTime? lastSyncUtc,
        ActivitySnapshot? snapshot = null,
        DeviceStatus? deviceStatus = null,
        DailyStatsSnapshot? dailyStats = null,
        CloudAuthState? authState = null)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => UpdateInfo(
                localConfig,
                globalConfig,
                connectionStatus,
                lastSyncUtc,
                snapshot,
                deviceStatus,
                dailyStats,
                authState));
            return;
        }

        _lastLocalConfig = localConfig;
        DeviceNameText.Text = localConfig.DeviceName;
        DeviceIdText.Text = string.IsNullOrWhiteSpace(localConfig.DeviceId)
            ? "(Chưa liên kết)"
            : (localConfig.IsDeviceLinked ? localConfig.DeviceId : $"{localConfig.DeviceId} (Chưa liên kết)");

        bool isCloudShared = authState?.IsCloudSharedMode
            ?? string.Equals(localConfig.ConnectionMode?.Trim(), KidGuardConstants.ConnectionModeCloudShared, StringComparison.OrdinalIgnoreCase);

        ConnectionModeText.Text = isCloudShared
            ? "Cloud gia đình (0 file JSON)"
            : "Tự chủ Firebase riêng";

        ParentAuthText.Text = FormatParentAuthSummary(localConfig, authState, isCloudShared);

        ConnectionStatusText.Text = FormatFriendlyConnectionStatus(connectionStatus);
        LastSyncText.Text = lastSyncUtc.HasValue
            ? lastSyncUtc.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss")
            : "Chưa đồng bộ (đang dùng cache/mặc định)";

        int effectiveMaxMinutes = Math.Max(1, deviceStatus?.CustomMaxContinuousMinutes ?? globalConfig.MaxContinuousMinutes);
        string maxOverrideTag = deviceStatus?.CustomMaxContinuousMinutes is not null ? " (riêng thiết bị)" : string.Empty;
        MaxContinuousText.Text = $"{effectiveMaxMinutes} phút{maxOverrideTag}";

        int effectiveResetMinutes = Math.Max(1, deviceStatus?.CustomResetBreakMinutes ?? globalConfig.ResetBreakMinutes);
        string resetOverrideTag = deviceStatus?.CustomResetBreakMinutes is not null ? " (riêng thiết bị)" : string.Empty;
        ResetBreakText.Text = $"{effectiveResetMinutes} phút{resetOverrideTag}";

        MonitoredCountsText.Text = $"{globalConfig.MonitoredGames.Count} game / {globalConfig.MonitoredWebKeywords.Count} từ khóa web";
        FeedsAndTokensText.Text = $"{globalConfig.BlocklistSources.Count} nguồn / {globalConfig.ParentFcmTokens.Count} thiết bị phụ huynh";

        if (snapshot is not null)
        {
            string appName = string.IsNullOrWhiteSpace(snapshot.CurrentApp) ? "(Không có)" : snapshot.CurrentApp;
            string detectedTag = string.IsNullOrWhiteSpace(snapshot.DetectedLabel)
                ? string.Empty
                : $" [{snapshot.DetectedLabel}]";
            CurrentActivityText.Text = string.IsNullOrWhiteSpace(snapshot.CurrentWindowTitle)
                ? $"{appName}{detectedTag}"
                : $"{appName}{detectedTag} — {snapshot.CurrentWindowTitle}";

            string bonusSuffix = snapshot.BonusSeconds > 0 ? $" (+{snapshot.BonusSeconds / 60}p thưởng)" : string.Empty;
            ActiveTimeText.Text = $"{snapshot.ActiveSeconds / 60} phút ({snapshot.ActiveSeconds}s) / {snapshot.LimitSeconds / 60} phút{bonusSuffix}";
            BreakTimeText.Text = $"{snapshot.BreakSeconds / 60} phút ({snapshot.BreakSeconds}s)";
        }
        else
        {
            CurrentActivityText.Text = "-";
            ActiveTimeText.Text = "0 phút (0s)";
            BreakTimeText.Text = "0 phút (0s)";
        }

        if (dailyStats is not null)
        {
            int dailyMinutes = dailyStats.DailyTotalActiveSeconds / 60;
            DailyActiveTimeText.Text = $"{dailyMinutes} phút ({dailyStats.DailyTotalActiveSeconds}s) — {dailyStats.DailyDate}";
        }
        else
        {
            DailyActiveTimeText.Text = "0 phút (0s)";
        }

        HeaderTitleText.Text = $"Trạng thái KidGuard Agent v{KidGuardConstants.AppVersion}";
        Title = $"KidGuard v{KidGuardConstants.AppVersion} - Trạng thái";

        DateTime trustedUtcNow = NetworkTimeService.Instance.GetTrustedUtcNow();
        DateTime trustedLocalNow = NetworkTimeService.Instance.GetTrustedLocalNow();
        bool isParentMode = deviceStatus?.IsParentModeActive(trustedUtcNow) == true;

        bool isPauseInternetActive = deviceStatus?.IsPauseInternetActive(trustedUtcNow) == true;
        bool isExamAllowlistActive = deviceStatus?.IsExamAllowlistModeActive(trustedUtcNow) == true;

        if (isPauseInternetActive)
        {
            string untilSuffix = deviceStatus!.PauseInternetUntilUtc.HasValue
                ? $" đến {deviceStatus.PauseInternetUntilUtc.Value.ToDateTime().ToLocalTime():HH:mm}"
                : string.Empty;
            string parentSuffix = isParentMode ? " (Tạm bỏ qua — Chế độ Phụ huynh)" : string.Empty;
            PauseInternetBadgeText.Text = $"🌐 Đang tạm ngắt Internet (Offline){untilSuffix}{parentSuffix}";
            PauseInternetBadge.Visibility = Visibility.Visible;
        }
        else
        {
            PauseInternetBadge.Visibility = Visibility.Collapsed;
        }

        if (isExamAllowlistActive)
        {
            string untilSuffix = deviceStatus!.ExamModeUntilUtc.HasValue
                ? $" đến {deviceStatus.ExamModeUntilUtc.Value.ToDateTime().ToLocalTime():HH:mm}"
                : string.Empty;
            string parentSuffix = isParentMode ? " (Tạm bỏ qua — Chế độ Phụ huynh)" : string.Empty;
            ExamAllowlistBadgeText.Text = $"📝 Chế độ Mùa thi — Chỉ cho phép{untilSuffix}{parentSuffix}";
            ExamAllowlistBadge.Visibility = Visibility.Visible;
        }
        else
        {
            ExamAllowlistBadge.Visibility = Visibility.Collapsed;
        }

        SpecialModesBadgePanel.Visibility = (isPauseInternetActive || isExamAllowlistActive)
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (isParentMode && deviceStatus!.ParentModeUntil.HasValue)
        {
            DateTime parentEndLocal = deviceStatus.ParentModeUntil.Value.ToDateTime().ToLocalTime();
            PolicyLockText.Text = $"Chế độ Phụ huynh đến {parentEndLocal:HH:mm}";
        }
        else if (deviceStatus?.IsLockedByParent == true)
        {
            PolicyLockText.Text = "Đang khóa bởi phụ huynh";
        }
        else if (deviceStatus?.CurfewEnabled == true && !string.IsNullOrWhiteSpace(deviceStatus.CurfewStart) && !string.IsNullOrWhiteSpace(deviceStatus.CurfewEnd))
        {
            bool isWeekend = trustedLocalNow.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            string? rawStart = isWeekend
                ? (!string.IsNullOrWhiteSpace(deviceStatus.WeekendCurfewStart) ? deviceStatus.WeekendCurfewStart : "22:30")
                : deviceStatus.CurfewStart;
            string? rawEnd = isWeekend
                ? (!string.IsNullOrWhiteSpace(deviceStatus.WeekendCurfewEnd) ? deviceStatus.WeekendCurfewEnd : "07:00")
                : deviceStatus.CurfewEnd;

            EffectiveCurfewResult effectiveCurfew = AppQuotaEvaluator.ComputeEffectiveCurfew(
                rawStart,
                rawEnd,
                deviceStatus.TodayOverride,
                trustedLocalNow);

            if (effectiveCurfew.IsDisabledToday)
            {
                PolicyLockText.Text = "Tạm tắt giờ ngủ riêng hôm nay";
            }
            else
            {
                string actionLabel = string.Equals(deviceStatus.CurfewAction, "SHUTDOWN", StringComparison.OrdinalIgnoreCase)
                    ? "Tắt máy"
                    : "Khóa màn hình";
                string displayStart = effectiveCurfew.EffectiveStartHHmm ?? deviceStatus.CurfewStart;
                string displayEnd = effectiveCurfew.EffectiveEndHHmm ?? deviceStatus.CurfewEnd;
                PolicyLockText.Text = $"Bật ({displayStart} - {displayEnd}, {actionLabel})";
            }
        }
        else
        {
            PolicyLockText.Text = "Bình thường (Không khóa)";
        }

        FocusModeStatusText.Text = FormatFocusModeSummary(deviceStatus, trustedUtcNow, trustedLocalNow, isParentMode);

        UpdateAgreementSection(localConfig, globalConfig, deviceStatus, dailyStats, effectiveMaxMinutes, isCloudShared);
    }

    private void UpdateAgreementSection(
        LocalConfig localConfig,
        GlobalConfig globalConfig,
        DeviceStatus? deviceStatus,
        DailyStatsSnapshot? dailyStats,
        int effectiveMaxMinutes,
        bool isCloudShared)
    {
        if (!globalConfig.ExperimentalAgreementMode)
        {
            _agreementVm.Configure(false);
            AgreementSectionBorder.Visibility = Visibility.Collapsed;
            AgreementFormPanel.Visibility = Visibility.Collapsed;
            return;
        }

        string relayUrl = string.Empty;
        string idToken = string.Empty;
        string familyUid = localConfig.CloudFamilyUid?.Trim() ?? string.Empty;
        if (isCloudShared)
        {
            try
            {
                var sessionStore = new CloudSessionStore();
                CloudSession? session = sessionStore.Load();
                if (session is not null)
                {
                    relayUrl = session.PushRelayUrl?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(familyUid))
                    {
                        familyUid = session.LocalId?.Trim() ?? string.Empty;
                    }
                    // TODO(P2): Obtain a short-lived Firebase ID token via KidGuard.Service Named Pipe Proxy
                    // (cloud_session.dat stores only RefreshToken and is ACL-locked exclusively to SYSTEM).
                }
            }
            catch
            {
                // Keep empty; SendAsync shows a friendly offline message
            }
        }

        _agreementVm.Configure(
            experimentalAgreementModeEnabled: true,
            relayBaseUrl: relayUrl,
            idToken: idToken,
            familyUid: familyUid,
            deviceId: localConfig.DeviceId);

        AgreementSectionBorder.Visibility = Visibility.Visible;

        int usedMinutes = (int)Math.Floor((dailyStats?.DailyTotalActiveSeconds ?? 0) / 60.0);
        int remainingMinutes = Math.Max(0, effectiveMaxMinutes - usedMinutes);
        int remHours = remainingMinutes / 60;
        int remMins = remainingMinutes % 60;
        AgreementQuotaSummaryText.Text = $"Hạn mức hôm nay: {remHours} giờ {remMins} phút còn lại ({usedMinutes}/{effectiveMaxMinutes} phút)";

        string curfewText = (deviceStatus?.CurfewEnabled == true
            && !string.IsNullOrWhiteSpace(deviceStatus.CurfewStart)
            && !string.IsNullOrWhiteSpace(deviceStatus.CurfewEnd))
            ? $"Giờ giới nghiêm: Từ {deviceStatus.CurfewStart} đến {deviceStatus.CurfewEnd}"
            : "Giờ giới nghiêm: Đang tắt";
        AgreementCurfewSummaryText.Text = curfewText;

        _agreementVm.LimitedApps = (deviceStatus?.PerAppLimits?.Keys ?? Enumerable.Empty<string>())
            .Concat(globalConfig.MonitoredGames ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();

        RefreshAgreementSendButton();
    }

    private void AgreementToggleFormButton_Click(object sender, RoutedEventArgs e)
    {
        _agreementVm.IsFormOpen = !_agreementVm.IsFormOpen;
        AgreementFormPanel.Visibility = _agreementVm.IsFormOpen ? Visibility.Visible : Visibility.Collapsed;
        RefreshAgreementSendButton();
    }

    private void AgreementTypeComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (AgreementTypeComboBox.SelectedItem is System.Windows.Controls.ComboBoxItem item
            && item.Tag is string tag)
        {
            _agreementVm.SelectedRequestType = tag;
            bool isOpenOneApp = string.Equals(tag, "open_one_app", StringComparison.Ordinal);
            if (AgreementTargetTextBox is not null)
            {
                AgreementTargetTextBox.Visibility = isOpenOneApp ? Visibility.Visible : Visibility.Collapsed;
            }
            RefreshAgreementSendButton();
        }
    }

    private void AgreementNoteTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _agreementVm.Note = AgreementNoteTextBox.Text ?? string.Empty;
        if (AgreementNoteCountText is not null)
        {
            AgreementNoteCountText.Text = $"{_agreementVm.NoteLength}/{AgreementRequestViewModel.MaxNoteLength}";
        }
        RefreshAgreementSendButton();
    }

    private async void AgreementSendButton_Click(object sender, RoutedEventArgs e)
    {
        _agreementVm.Target = AgreementTargetTextBox.Text ?? string.Empty;
        _agreementVm.Note = AgreementNoteTextBox.Text ?? string.Empty;
        AgreementSendButton.IsEnabled = false;

        AgreementSubmitResult result = await _agreementVm.SendAsync();
        AgreementStatusText.Text = result.Message;
        if (result.Succeeded)
        {
            AgreementFormPanel.Visibility = Visibility.Collapsed;
            AgreementNoteTextBox.Text = string.Empty;
        }
        RefreshAgreementSendButton();
    }

    private void RefreshAgreementSendButton()
    {
        if (AgreementSendButton is not null)
        {
            AgreementSendButton.IsEnabled = _agreementVm.IsSendButtonEnabled;
        }
        if (AgreementStatusText is not null && _agreementVm.CooldownRemainingSeconds > 0)
        {
            AgreementStatusText.Text = _agreementVm.CooldownDisplayText;
        }
    }

    private static string FormatParentAuthSummary(
        LocalConfig localConfig,
        CloudAuthState? authState,
        bool isCloudShared)
    {
        if (isCloudShared)
        {
            if (authState?.IsAuthenticated == true)
            {
                string email = !string.IsNullOrWhiteSpace(authState.Email)
                    ? authState.Email
                    : localConfig.LinkedParentEmail;
                if (string.IsNullOrWhiteSpace(email))
                {
                    return localConfig.IsDeviceLinked
                        ? "Đã đăng nhập (Cloud)"
                        : "Đã đăng nhập (Chưa liên kết máy)";
                }

                return localConfig.IsDeviceLinked
                    ? email
                    : $"{email} (Chưa liên kết máy)";
            }

            if (localConfig.IsDeviceLinked && !string.IsNullOrWhiteSpace(localConfig.CloudFamilyUid))
            {
                string cachedEmail = localConfig.LinkedParentEmail?.Trim() ?? string.Empty;
                return string.IsNullOrWhiteSpace(cachedEmail)
                    ? "Đã liên kết Cloud (Đang kết nối lại...)"
                    : $"{cachedEmail} (Đang kết nối lại...)";
            }

            return "Chưa đăng nhập";
        }

        if (!string.IsNullOrWhiteSpace(localConfig.LinkedParentEmail))
        {
            return localConfig.IsDeviceLinked
                ? localConfig.LinkedParentEmail
                : $"{localConfig.LinkedParentEmail} (Chưa liên kết máy)";
        }

        return localConfig.IsDeviceLinked
            ? "Đã liên kết (Firebase riêng)"
            : "Chưa đăng nhập";
    }

    private static string FormatFocusModeSummary(
        DeviceStatus? deviceStatus,
        DateTime trustedUtcNow,
        DateTime trustedLocalNow,
        bool isParentMode)
    {
        if (deviceStatus is null)
        {
            return "Đang tắt";
        }

        bool manualActive = deviceStatus.FocusModeUntil.HasValue
            && trustedUtcNow < deviceStatus.FocusModeUntil.Value.ToDateTime();
        bool autoActive = deviceStatus.IsAutoFocusScheduleActive(trustedLocalNow);
        bool allowEduYoutube = deviceStatus.AllowEducationalYoutubeInFocus;
        string youtubeNote = allowEduYoutube
            ? " (Cho phép YouTube học tập)"
            : string.Empty;

        if (isParentMode)
        {
            return $"Tạm dừng (Chế độ Phụ huynh){youtubeNote}";
        }

        if (manualActive || autoActive)
        {
            var parts = new List<string>(2);
            if (manualActive)
            {
                DateTime localEnd = deviceStatus.FocusModeUntil!.Value.ToDateTime().ToLocalTime();
                parts.Add($"Thủ công đến {localEnd:HH:mm}");
            }

            if (autoActive)
            {
                FocusScheduleItem? activeSchedule = deviceStatus.FocusSchedules
                    .FirstOrDefault(s => s is not null && s.IsActiveAt(trustedLocalNow));
                string scheduleText = activeSchedule is not null && !string.IsNullOrWhiteSpace(activeSchedule.Name)
                    ? $"Lịch \"{activeSchedule.Name.Trim()}\""
                    : "Lịch tự động";
                if (activeSchedule is not null && !string.IsNullOrWhiteSpace(activeSchedule.EndTime))
                {
                    scheduleText += $" đến {activeSchedule.EndTime.Trim()}";
                }

                parts.Add(scheduleText);
            }

            return $"Đang bật ({string.Join(" + ", parts)}){youtubeNote}";
        }

        int enabledSchedules = deviceStatus.FocusSchedules?.Count(s => s is not null && s.Enabled) ?? 0;
        if (enabledSchedules > 0)
        {
            return $"Đang tắt ({enabledSchedules} lịch tự động đã bật){youtubeNote}";
        }

        return $"Đang tắt{youtubeNote}";
    }

    private static string FormatFriendlyConnectionStatus(string? rawStatus)
    {
        if (string.IsNullOrWhiteSpace(rawStatus))
        {
            return "Đang kết nối Firebase...";
        }

        if (ContainsRawFirebaseErrorToken(rawStatus))
        {
            return FirebaseErrorFormatter.FormatFriendlyError(rawStatus);
        }

        return rawStatus;
    }

    private static bool ContainsRawFirebaseErrorToken(string status)
    {
        return status.Contains("StatusCode=", StringComparison.OrdinalIgnoreCase)
            || status.Contains("RpcException", StringComparison.OrdinalIgnoreCase)
            || status.Contains("Grpc.Core", StringComparison.OrdinalIgnoreCase)
            || status.Contains("Cloud Firestore API", StringComparison.OrdinalIgnoreCase)
            || status.Contains("SERVICE_DISABLED", StringComparison.OrdinalIgnoreCase)
            || status.Contains("PERMISSION_DENIED", StringComparison.OrdinalIgnoreCase)
            || status.Contains("UNAUTHENTICATED", StringComparison.OrdinalIgnoreCase)
            || status.Contains("DEADLINE_EXCEEDED", StringComparison.OrdinalIgnoreCase)
            || status.Contains("SocketException", StringComparison.OrdinalIgnoreCase)
            || status.Contains("HttpRequestException", StringComparison.OrdinalIgnoreCase);
    }

    private void LoginLinkButton_Click(object sender, RoutedEventArgs e)
    {
        _onOpenLogin?.Invoke();
    }

    private void QrPairingButton_Click(object sender, RoutedEventArgs e)
    {
        if (_onOpenQrPairing is not null)
        {
            _onOpenQrPairing();
            return;
        }

        LocalConfig config = _lastLocalConfig ?? LocalConfigManager.LoadOrCreate();
        var qrWindow = new QrPairingWindow(config)
        {
            Owner = this
        };
        qrWindow.ShowDialog();
    }

    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
