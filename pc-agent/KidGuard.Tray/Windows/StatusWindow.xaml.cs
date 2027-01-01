using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;
using KidGuard.Tray.Services;
using WinForms = System.Windows.Forms;

namespace KidGuard.Tray.Windows;

/// <summary>
/// Compact Windows 11 Fluent Quick Status Panel anchored near the system tray icon.
/// Keeps details collapsed and runs its 1-second UI countdown timer only while visible.
/// </summary>
public partial class StatusWindow : Window
{
    private readonly Action? _onOpenQrPairing;
    private readonly Action? _onOpenLogin;
    private readonly AgreementRequestViewModel _agreementVm = new();
    private readonly DispatcherTimer _countdownTimer;

    private LocalConfig? _lastLocalConfig;
    private GlobalConfig? _lastGlobalConfig;
    private DeviceStatus? _lastDeviceStatus;
    private ActivitySnapshot? _lastSnapshot;
    private DailyStatsSnapshot? _lastDailyStats;
    private CloudAuthState? _lastAuthState;
    private string _lastConnectionStatus = string.Empty;
    private DateTime? _lastSyncUtc;
    private bool _hasLoadedSnapshot;
    private bool _isDetailsExpanded;
    private bool _diagnosticsLoaded;
    private bool _isModalDialogOpen;
    private bool _allowClose;

    public StatusWindow(Action? onOpenQrPairing = null, Action? onOpenLogin = null)
    {
        _onOpenQrPairing = onOpenQrPairing;
        _onOpenLogin = onOpenLogin;
        InitializeComponent();
        TrayThemeHelper.ApplyToWindow(this);
        FooterVersionText.Text = $"KidGuard v{KidGuardConstants.AppVersion}";

        _countdownTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _countdownTimer.Tick += (_, _) => RefreshCountdownOnly();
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
        _lastGlobalConfig = globalConfig;
        _lastConnectionStatus = connectionStatus ?? string.Empty;
        _lastSyncUtc = lastSyncUtc;
        _lastSnapshot = snapshot;
        _lastDeviceStatus = deviceStatus;
        _lastDailyStats = dailyStats;
        _lastAuthState = authState;
        _hasLoadedSnapshot = true;

        TrayThemeHelper.ApplyToWindow(this);
        RenderSummary();
        if (_isDetailsExpanded)
        {
            RenderDetails();
        }
    }

    public void PositionNearTray()
    {
        try
        {
            var cursor = WinForms.Cursor.Position;
            WinForms.Screen screen = WinForms.Screen.FromPoint(cursor);
            System.Drawing.Rectangle work = screen.WorkingArea;

            double dpiX = 1.0;
            double dpiY = 1.0;
            PresentationSource? source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget is not null)
            {
                dpiX = source.CompositionTarget.TransformToDevice.M11;
                dpiY = source.CompositionTarget.TransformToDevice.M22;
            }

            double workLeft = work.Left / dpiX;
            double workTop = work.Top / dpiY;
            double workRight = work.Right / dpiX;
            double workBottom = work.Bottom / dpiY;

            UpdateLayout();
            double width = ActualWidth > 0 ? ActualWidth : Width;
            double height = ActualHeight > 0 ? ActualHeight : 460;
            const double margin = 10;

            double left = workRight - width - margin;
            double top = workBottom - height - margin;

            // Respect taskbar on left or top edges
            if (cursor.X < screen.Bounds.Left + screen.Bounds.Width / 2 && work.Left > screen.Bounds.Left)
            {
                left = workLeft + margin;
            }
            if (cursor.Y < screen.Bounds.Top + screen.Bounds.Height / 2 && work.Top > screen.Bounds.Top)
            {
                top = workTop + margin;
            }

            Left = Math.Clamp(left, workLeft + margin, Math.Max(workLeft + margin, workRight - width - margin));
            Top = Math.Clamp(top, workTop + margin, Math.Max(workTop + margin, workBottom - height - margin));
        }
        catch
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }

    public void CloseFromCode()
    {
        _allowClose = true;
        _countdownTimer.Stop();
        Close();
    }

    private void RenderSummary()
    {
        LocalConfig? localConfig = _lastLocalConfig;
        GlobalConfig? globalConfig = _lastGlobalConfig;
        DeviceStatus? deviceStatus = _lastDeviceStatus;
        ActivitySnapshot? snapshot = _lastSnapshot;
        DailyStatsSnapshot? dailyStats = _lastDailyStats;

        DeviceNameText.Text = string.IsNullOrWhiteSpace(localConfig?.DeviceName)
            ? Environment.MachineName
            : localConfig.DeviceName;

        DateTime trustedUtcNow = NetworkTimeService.Instance.GetTrustedUtcNow();
        DateTime trustedLocalNow = NetworkTimeService.Instance.GetTrustedLocalNow();
        bool isParentMode = deviceStatus?.IsParentModeActive(trustedUtcNow) == true;
        bool isLocked = deviceStatus?.IsLockedByParent == true;
        bool isPauseInternet = deviceStatus?.IsPauseInternetActive(trustedUtcNow) == true;
        bool isExamActive = deviceStatus?.IsExamAllowlistModeActive(trustedUtcNow) == true;
        bool isManualFocus = deviceStatus?.FocusModeUntil.HasValue == true
            && trustedUtcNow < deviceStatus.FocusModeUntil.Value.ToDateTime();
        bool isAutoFocus = deviceStatus?.IsAutoFocusScheduleActive(trustedLocalNow) == true;
        bool isStudy = isManualFocus || isAutoFocus || isExamActive;
        bool isOffline = _lastConnectionStatus.Contains("Ngoại tuyến", StringComparison.OrdinalIgnoreCase)
            || _lastConnectionStatus.Contains("Chờ kết nối", StringComparison.OrdinalIgnoreCase)
            || _lastConnectionStatus.Contains("Mất kết nối", StringComparison.OrdinalIgnoreCase);
        bool isLinked = localConfig?.IsDeviceLinked == true;

        int usedSeconds = snapshot?.ActiveSeconds ?? 0;
        int limitSeconds = snapshot?.LimitSeconds ?? 0;
        int bonusSeconds = snapshot?.BonusSeconds ?? 0;
        int effectiveLimitSeconds = limitSeconds > 0 ? limitSeconds + Math.Max(0, bonusSeconds) : 0;

        bool isUnlimited = _hasLoadedSnapshot && effectiveLimitSeconds <= 0 && (globalConfig?.MaxContinuousMinutes ?? 0) <= 0;
        int? remainingSeconds = effectiveLimitSeconds > 0 ? Math.Max(0, effectiveLimitSeconds - usedSeconds) : null;
        bool isExhausted = remainingSeconds.HasValue && remainingSeconds.Value <= 0 && effectiveLimitSeconds > 0;
        double progressPercent = TrayIconFactory.GetProgressPercent(usedSeconds, effectiveLimitSeconds > 0 ? effectiveLimitSeconds : null);
        bool isLowTime = remainingSeconds.HasValue && remainingSeconds.Value > 0 && (remainingSeconds.Value <= 300 || progressPercent >= 85);
        bool isBreak = snapshot is not null && snapshot.BreakSeconds > 0 && snapshot.ActiveSeconds > 0;

        TrayVisualState state = TrayIconFactory.ResolveVisualState(
            isLinked,
            !isOffline,
            isParentMode,
            isLocked,
            isStudy,
            isExhausted,
            isLowTime,
            snapshot is not null && snapshot.ActiveSeconds > 0 && !isBreak,
            isBreak);

        System.Drawing.Color dotColor = TrayIconFactory.GetStateColor(state);
        HeaderStatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(dotColor.R, dotColor.G, dotColor.B));
        HeaderStatusLabel.Text = TrayIconFactory.GetStateShortLabel(state);

        // Hero countdown
        RemainingTimeText.Text = TrayIconFactory.FormatRemainingDisplay(remainingSeconds, isUnlimited, _hasLoadedSnapshot);
        RemainingSubLabel.Text = !_hasLoadedSnapshot
            ? string.Empty
            : (isUnlimited ? "Không giới hạn phiên" : (isExhausted ? "Hết thời gian" : "Còn lại"));

        EntertainmentProgressBar.Value = progressPercent;
        string band = TrayIconFactory.GetProgressBand(progressPercent);
        string barHex = band switch
        {
            "red" => "#DC2626",
            "orange" => "#EA580C",
            "amber" => "#F59E0B",
            _ => "#2563EB"
        };
        EntertainmentProgressBar.Foreground = TrayThemeHelper.CreateFrozen(barHex);
        UsedLimitText.Text = _hasLoadedSnapshot
            ? TrayIconFactory.FormatUsedLimitDisplay(usedSeconds, limitSeconds > 0 ? limitSeconds : null, bonusSeconds)
            : "Đang đồng bộ dữ liệu...";

        // 3 compact metrics
        MetricTodayText.Text = dailyStats is not null
            ? TrayIconFactory.FormatCompactDuration(dailyStats.DailyTotalActiveSeconds)
            : "--";
        MetricBreakText.Text = snapshot is not null
            ? TrayIconFactory.FormatCompactDuration(snapshot.BreakSeconds)
            : "00:00";

        int rewardMinutes = deviceStatus?.RewardBankMinutes ?? 0;
        MetricRewardText.Text = $"{Math.Max(0, rewardMinutes)} phút";

        int resetTargetMinutes = Math.Max(1, deviceStatus?.CustomResetBreakMinutes ?? globalConfig?.ResetBreakMinutes ?? 20);
        int breakElapsedMinutes = (snapshot?.BreakSeconds ?? 0) / 60;
        if (snapshot is not null && snapshot.ActiveSeconds > 0 && snapshot.BreakSeconds > 0 && breakElapsedMinutes < resetTargetMinutes)
        {
            ResetBreakHintText.Text = $"Nghỉ thêm {resetTargetMinutes - breakElapsedMinutes} phút để đặt lại phiên";
            ResetBreakHintText.Visibility = Visibility.Visible;
        }
        else
        {
            ResetBreakHintText.Visibility = Visibility.Collapsed;
        }

        // Compact active-only status rows
        StatusRowsPanel.Children.Clear();
        if (isParentMode && deviceStatus?.ParentModeUntil.HasValue == true)
        {
            AddStatusRow("Chế độ bố mẹ", $"Đến {deviceStatus.ParentModeUntil.Value.ToDateTime().ToLocalTime():HH:mm}", "#D97706");
        }
        if (isLocked)
        {
            AddStatusRow("Đang khóa máy", "Bởi phụ huynh", "#DC2626");
        }
        if (isPauseInternet)
        {
            AddStatusRow("Tạm ngắt Internet", "Đang áp dụng", "#DC2626");
        }
        if (isExamActive)
        {
            AddStatusRow("Chế độ mùa thi", "Đang bật", "#2563EB");
        }
        if (isManualFocus || isAutoFocus)
        {
            AddStatusRow("Chế độ học tập", "Đang bật", "#2563EB");
        }
        if (deviceStatus?.CurfewEnabled == true
            && !string.IsNullOrWhiteSpace(deviceStatus.CurfewStart)
            && !string.IsNullOrWhiteSpace(deviceStatus.CurfewEnd))
        {
            bool isWeekend = trustedLocalNow.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            string? rawStart = isWeekend
                ? (!string.IsNullOrWhiteSpace(deviceStatus.WeekendCurfewStart) ? deviceStatus.WeekendCurfewStart : "22:30")
                : deviceStatus.CurfewStart;
            string? rawEnd = isWeekend
                ? (!string.IsNullOrWhiteSpace(deviceStatus.WeekendCurfewEnd) ? deviceStatus.WeekendCurfewEnd : "07:00")
                : deviceStatus.CurfewEnd;
            EffectiveCurfewResult curfew = AppQuotaEvaluator.ComputeEffectiveCurfew(
                rawStart, rawEnd, deviceStatus.TodayOverride, trustedLocalNow);
            if (curfew.IsDisabledToday)
            {
                AddStatusRow("Miễn giờ ngủ hôm nay", "Đang áp dụng", "#0D9488");
            }
            else
            {
                AddStatusRow("Giờ đi ngủ", curfew.EffectiveStartHHmm ?? deviceStatus.CurfewStart, null);
            }
        }
        if (isOffline)
        {
            AddStatusRow("Mất kết nối máy chủ", "Bảo vệ cục bộ vẫn chạy", "#64748B");
        }
        AddStatusRow("Bảo vệ nội dung", "Đang bật", "#059669");

        // Configure proposal VM
        if (localConfig is not null && globalConfig is not null)
        {
            bool isCloudShared = _lastAuthState?.IsCloudSharedMode
                ?? string.Equals(localConfig.ConnectionMode?.Trim(), KidGuardConstants.ConnectionModeCloudShared, StringComparison.OrdinalIgnoreCase);
            string relayUrl = string.Empty;
            string familyUid = localConfig.CloudFamilyUid?.Trim() ?? string.Empty;
            if (isCloudShared)
            {
                try
                {
                    CloudSession? session = new CloudSessionStore().Load();
                    if (session is not null)
                    {
                        relayUrl = session.PushRelayUrl?.Trim() ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(familyUid))
                        {
                            familyUid = session.LocalId?.Trim() ?? string.Empty;
                        }
                    }
                }
                catch
                {
                    // Offline fallback handled cleanly by ViewModel
                }
            }

            _agreementVm.Configure(
                globalConfig.ExperimentalAgreementMode,
                relayUrl,
                string.Empty,
                familyUid,
                localConfig.DeviceId);
        }

        RefreshAgreementButtons();
    }

    private void AddStatusRow(string label, string value, string? valueHexColor)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new TextBlock
        {
            Text = label,
            FontSize = 12.5
        };
        left.SetResourceReference(TextBlock.ForegroundProperty, "TrayTextSecondary");

        var right = new TextBlock
        {
            Text = value,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold
        };
        if (!string.IsNullOrWhiteSpace(valueHexColor))
        {
            right.Foreground = TrayThemeHelper.CreateFrozen(valueHexColor);
        }
        else
        {
            right.SetResourceReference(TextBlock.ForegroundProperty, "TrayTextPrimary");
        }

        Grid.SetColumn(right, 1);
        row.Children.Add(left);
        row.Children.Add(right);
        StatusRowsPanel.Children.Add(row);
    }

    private void RefreshCountdownOnly()
    {
        if (!IsVisible)
        {
            _countdownTimer.Stop();
            return;
        }

        if (_agreementVm.CooldownRemainingSeconds > 0)
        {
            AgreementStatusText.Text = _agreementVm.CooldownDisplayText;
            AgreementStatusText.Visibility = Visibility.Visible;
            RefreshAgreementButtons();
        }
    }

    private void RenderDetails()
    {
        LocalConfig? localConfig = _lastLocalConfig;
        GlobalConfig? globalConfig = _lastGlobalConfig;
        DeviceStatus? deviceStatus = _lastDeviceStatus;

        DetailDeviceIdText.Text = string.IsNullOrWhiteSpace(localConfig?.DeviceId)
            ? "Mã thiết bị: (Chưa liên kết)"
            : $"Mã thiết bị: {localConfig.DeviceId}";

        bool isCloudShared = _lastAuthState?.IsCloudSharedMode
            ?? string.Equals(localConfig?.ConnectionMode?.Trim(), KidGuardConstants.ConnectionModeCloudShared, StringComparison.OrdinalIgnoreCase);
        DetailConnectionModeText.Text = isCloudShared
            ? "Chế độ: Cloud gia đình"
            : "Chế độ: Tự chủ Firebase riêng";

        string rawEmail = _lastAuthState?.Email ?? localConfig?.LinkedParentEmail ?? string.Empty;
        DetailParentEmailText.Text = $"Phụ huynh: {TrayIconFactory.MaskEmail(rawEmail)}";

        DetailSyncStatusText.Text = string.IsNullOrWhiteSpace(_lastConnectionStatus)
            ? "Trạng thái: Đang kết nối..."
            : $"Trạng thái: {_lastConnectionStatus}";
        DetailLastSyncText.Text = _lastSyncUtc.HasValue
            ? $"Đồng bộ cuối: {_lastSyncUtc.Value.ToLocalTime():dd/MM/yyyy HH:mm:ss}"
            : "Đồng bộ cuối: Chưa có";

        int maxCont = Math.Max(1, deviceStatus?.CustomMaxContinuousMinutes ?? globalConfig?.MaxContinuousMinutes ?? 20);
        int resetMin = Math.Max(1, deviceStatus?.CustomResetBreakMinutes ?? globalConfig?.ResetBreakMinutes ?? 20);
        DetailMaxContinuousText.Text = $"Giới hạn phiên: {maxCont} phút";
        DetailResetBreakText.Text = $"Thời gian nghỉ đặt lại: {resetMin} phút";
        DetailFocusText.Text = $"Chế độ học tập: {(deviceStatus?.FocusModeUntil.HasValue == true ? "Đang bật" : "Tự động theo lịch")}";

        DetailDailyTotalText.Text = _lastDailyStats is not null
            ? $"Tổng hôm nay ({_lastDailyStats.DailyDate}): {TrayIconFactory.FormatCompactDuration(_lastDailyStats.DailyTotalActiveSeconds)}"
            : "Tổng hôm nay: Chưa có";
        DetailSessionActiveText.Text = _lastSnapshot is not null
            ? $"Phiên hiện tại: {TrayIconFactory.FormatCompactDuration(_lastSnapshot.ActiveSeconds)}"
            : "Phiên hiện tại: 00:00";
        DetailActivityText.Text = _lastSnapshot is not null && !string.IsNullOrWhiteSpace(_lastSnapshot.CurrentApp)
            ? $"Ứng dụng hiện tại: {_lastSnapshot.CurrentApp}"
            : "Ứng dụng hiện tại: (Không có)";
    }

    private void DiagnosticsExpander_Expanded(object sender, RoutedEventArgs e)
    {
        if (_diagnosticsLoaded)
        {
            return;
        }

        _diagnosticsLoaded = true;
        int games = _lastGlobalConfig?.MonitoredGames?.Count ?? 0;
        int keywords = _lastGlobalConfig?.MonitoredWebKeywords?.Count ?? 0;
        int sources = _lastGlobalConfig?.BlocklistSources?.Count ?? 0;
        DetailDiagnosticsText.Text =
            $"Phiên bản: v{KidGuardConstants.AppVersion}\n" +
            $"Danh sách theo dõi: {games} game / {keywords} từ khóa\n" +
            $"Nguồn chặn: {sources} nguồn";
    }

    private void DetailsToggleButton_Click(object sender, RoutedEventArgs e)
    {
        _isDetailsExpanded = !_isDetailsExpanded;
        DetailsPanel.Visibility = _isDetailsExpanded ? Visibility.Visible : Visibility.Collapsed;
        DetailsToggleButton.Content = _isDetailsExpanded ? "Thu gọn ▴" : "Chi tiết ▾";
        if (_isDetailsExpanded)
        {
            RenderDetails();
        }
    }

    private void RequestMoreTimeButton_Click(object sender, RoutedEventArgs e)
    {
        AgreementTypeComboBox.SelectedIndex = 0;
        AgreementFormPanel.Visibility = Visibility.Visible;
        _agreementVm.IsFormOpen = true;
        AgreementNoteTextBox.Focus();
        RefreshAgreementButtons();
    }

    private void OpenProposalButton_Click(object sender, RoutedEventArgs e)
    {
        _agreementVm.IsFormOpen = !_agreementVm.IsFormOpen;
        AgreementFormPanel.Visibility = _agreementVm.IsFormOpen ? Visibility.Visible : Visibility.Collapsed;
        if (_agreementVm.IsFormOpen)
        {
            AgreementNoteTextBox.Focus();
        }
        RefreshAgreementButtons();
    }

    private void CancelProposalButton_Click(object sender, RoutedEventArgs e)
    {
        _agreementVm.IsFormOpen = false;
        AgreementFormPanel.Visibility = Visibility.Collapsed;
    }

    private void AgreementTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AgreementTypeComboBox.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            _agreementVm.SelectedRequestType = tag;
            if (AgreementTargetTextBox is not null)
            {
                AgreementTargetTextBox.Visibility = string.Equals(tag, "open_one_app", StringComparison.Ordinal)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
            RefreshAgreementButtons();
        }
    }

    private void AgreementNoteTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _agreementVm.Note = AgreementNoteTextBox.Text ?? string.Empty;
        if (AgreementNoteCountText is not null)
        {
            AgreementNoteCountText.Text = $"{_agreementVm.NoteLength}/{AgreementRequestViewModel.MaxNoteLength}";
        }
        RefreshAgreementButtons();
    }

    private async void AgreementSendButton_Click(object sender, RoutedEventArgs e)
    {
        _agreementVm.Target = AgreementTargetTextBox.Text ?? string.Empty;
        _agreementVm.Note = AgreementNoteTextBox.Text ?? string.Empty;
        AgreementSendButton.IsEnabled = false;

        AgreementSubmitResult result = await _agreementVm.SendAsync();
        AgreementStatusText.Text = result.Message;
        AgreementStatusText.Visibility = string.IsNullOrWhiteSpace(result.Message)
            ? Visibility.Collapsed
            : Visibility.Visible;

        if (result.Succeeded)
        {
            _agreementVm.IsFormOpen = false;
            AgreementFormPanel.Visibility = Visibility.Collapsed;
            AgreementNoteTextBox.Text = string.Empty;
        }

        RefreshAgreementButtons();
    }

    private void RefreshAgreementButtons()
    {
        if (AgreementSendButton is not null)
        {
            AgreementSendButton.IsEnabled = _agreementVm.IsSendButtonEnabled;
        }
    }

    private void LoginLinkButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _onOpenLogin?.Invoke();
    }

    private void QrPairingButton_Click(object sender, RoutedEventArgs e)
    {
        if (_onOpenQrPairing is not null)
        {
            Hide();
            _onOpenQrPairing();
            return;
        }

        _isModalDialogOpen = true;
        try
        {
            LocalConfig config = _lastLocalConfig ?? LocalConfigManager.LoadOrCreate();
            var qrWindow = new QrPairingWindow(config) { Owner = this };
            qrWindow.ShowDialog();
        }
        finally
        {
            _isModalDialogOpen = false;
        }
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
        Hide();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (AgreementFormPanel.Visibility == Visibility.Visible)
            {
                _agreementVm.IsFormOpen = false;
                AgreementFormPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                Hide();
            }
            e.Handled = true;
        }
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (_isModalDialogOpen || AgreementFormPanel.Visibility == Visibility.Visible)
        {
            return;
        }

        Hide();
    }

    private void Window_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            _countdownTimer.Start();
        }
        else
        {
            _countdownTimer.Stop();
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _countdownTimer.Stop();
        base.OnClosing(e);
    }
}
