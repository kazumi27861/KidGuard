using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace KidGuard.Tray.Windows;

/// <summary>
/// Display mode for <see cref="AlertWindow"/>.
/// </summary>
public enum AlertDisplayMode
{
    TimeLimit,
    DailyQuotaExhausted,
    PerAppLimitExceeded,
    ParentMessage,
    ShutdownCountdown,
    CurfewLock,
    ParentLock,
    FocusLock
}

/// <summary>
/// Large topmost center-screen alert window supporting time-limit reminders, parent messages, and shutdown countdowns.
/// </summary>
public partial class AlertWindow : Window
{
    private const int CooldownSeconds = 120;

    private readonly Func<Task> _onRequestExtraTime;
    private readonly Func<DateTime?> _getCooldownUntilUtc;
    private readonly Action<DateTime> _setCooldownUntilUtc;
    private readonly DispatcherTimer _cooldownTimer;

    private bool _allowClose;
    private AlertDisplayMode _currentMode = AlertDisplayMode.TimeLimit;
    private bool _requireCloseForMessage;

    public AlertWindow(
        Func<Task> onRequestExtraTime,
        Func<DateTime?> getCooldownUntilUtc,
        Action<DateTime> setCooldownUntilUtc)
    {
        _onRequestExtraTime = onRequestExtraTime ?? throw new ArgumentNullException(nameof(onRequestExtraTime));
        _getCooldownUntilUtc = getCooldownUntilUtc ?? throw new ArgumentNullException(nameof(getCooldownUntilUtc));
        _setCooldownUntilUtc = setCooldownUntilUtc ?? throw new ArgumentNullException(nameof(setCooldownUntilUtc));

        InitializeComponent();

        _cooldownTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _cooldownTimer.Tick += (_, _) => RefreshCooldownUi();

        Loaded += (_, _) => RefreshCooldownUi();
    }

    public AlertDisplayMode CurrentMode => _currentMode;

    public void ConfigureMode(
        AlertDisplayMode mode,
        string? parentMessage = null,
        DateTime? sentLocalTime = null,
        bool requireClose = false,
        int shutdownRemainingSeconds = 60,
        bool isOverTimeLimit = false,
        string? headerTitle = null)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => ConfigureMode(mode, parentMessage, sentLocalTime, requireClose, shutdownRemainingSeconds, isOverTimeLimit, headerTitle));
            return;
        }

        _currentMode = mode;
        _requireCloseForMessage = requireClose
            || isOverTimeLimit
            || mode is AlertDisplayMode.CurfewLock or AlertDisplayMode.ParentLock or AlertDisplayMode.FocusLock;
        ApplyBackdropForMode(mode, _requireCloseForMessage);
        DenyMessageText.Visibility = Visibility.Collapsed;

        string? messageBoxText = parentMessage;

        switch (mode)
        {
            case AlertDisplayMode.TimeLimit:
                OuterCardBorder.BorderBrush = CreateBrush("#EF4444");
                HeaderBanner.Background = CreateBrush("#FEE2E2");
                HeaderTitleText.Foreground = CreateBrush("#991B1B");
                HeaderTitleText.Text = "⏰ Đã hết thời gian giải trí!";

                ElapsedTimeText.Visibility = Visibility.Visible;
                ShutdownCountdownPanel.Visibility = Visibility.Collapsed;
                CurrentActivityBorder.Visibility = Visibility.Visible;

                RequestExtraTimeButton.Visibility = Visibility.Visible;
                AcknowledgeMessageButton.Visibility = Visibility.Collapsed;

                FooterHintText.Text = "Cửa sổ sẽ tự động đóng khi con tắt game/tab giải trí hoặc khi bố/mẹ duyệt thêm giờ.";
                RefreshCooldownUi();
                break;

            case AlertDisplayMode.DailyQuotaExhausted:
                OuterCardBorder.BorderBrush = CreateBrush("#EA580C");
                HeaderBanner.Background = CreateBrush("#FFEDD5");
                HeaderTitleText.Foreground = CreateBrush("#9A3412");
                HeaderTitleText.Text = string.IsNullOrWhiteSpace(headerTitle)
                    ? "⏳ Đã hết hạn mức giải trí hôm nay!"
                    : headerTitle.Trim();

                ElapsedTimeText.Text = string.IsNullOrWhiteSpace(parentMessage)
                    ? "Con đã sử dụng hết tổng thời gian giải trí cho phép trong ngày hôm nay."
                    : parentMessage.Trim();
                ElapsedTimeText.Visibility = Visibility.Visible;
                ShutdownCountdownPanel.Visibility = Visibility.Collapsed;
                CurrentActivityBorder.Visibility = Visibility.Visible;

                RequestExtraTimeButton.Visibility = Visibility.Visible;
                AcknowledgeMessageButton.Visibility = Visibility.Collapsed;

                FooterHintText.Text = "Hạn mức hôm nay đã hết. Cửa sổ sẽ tự động đóng khi con tắt game/tab giải trí hoặc khi bố/mẹ duyệt thêm giờ.";
                messageBoxText = null;
                RefreshCooldownUi();
                break;

            case AlertDisplayMode.PerAppLimitExceeded:
                OuterCardBorder.BorderBrush = CreateBrush("#EA580C");
                HeaderBanner.Background = CreateBrush("#FFEDD5");
                HeaderTitleText.Foreground = CreateBrush("#9A3412");
                HeaderTitleText.Text = string.IsNullOrWhiteSpace(headerTitle)
                    ? "⏳ Đã hết giờ dùng ứng dụng!"
                    : headerTitle.Trim();

                ElapsedTimeText.Text = string.IsNullOrWhiteSpace(parentMessage)
                    ? "Ứng dụng này đã hết thời gian cho phép hôm nay và đã được đóng lại."
                    : parentMessage.Trim();
                ElapsedTimeText.Visibility = Visibility.Visible;
                ShutdownCountdownPanel.Visibility = Visibility.Collapsed;
                CurrentActivityBorder.Visibility = Visibility.Collapsed;

                RequestExtraTimeButton.Visibility = Visibility.Collapsed;
                AcknowledgeMessageButton.Content = "Con đã hiểu";
                AcknowledgeMessageButton.Visibility = Visibility.Visible;
                _requireCloseForMessage = false;

                FooterHintText.Text = "Chỉ ứng dụng hết giờ được đóng lại — con vẫn có thể tiếp tục học tập trên máy tính.";
                messageBoxText = null;
                _cooldownTimer.Stop();
                break;

            case AlertDisplayMode.ParentMessage:
                bool lockClose = requireClose || isOverTimeLimit;
                OuterCardBorder.BorderBrush = CreateBrush(lockClose ? "#F59E0B" : "#4F46E5");
                HeaderBanner.Background = CreateBrush(lockClose ? "#FEF3C7" : "#EEF2FF");
                HeaderTitleText.Foreground = CreateBrush(lockClose ? "#92400E" : "#312E81");
                HeaderTitleText.Text = lockClose ? "⚠️ Yêu cầu từ bố/mẹ" : "📩 Lời nhắn từ bố/mẹ";

                ElapsedTimeText.Visibility = isOverTimeLimit ? Visibility.Visible : Visibility.Collapsed;
                ShutdownCountdownPanel.Visibility = Visibility.Collapsed;
                CurrentActivityBorder.Visibility = string.IsNullOrWhiteSpace(CurrentActivityText.Text) || CurrentActivityText.Text == "-"
                    ? Visibility.Collapsed
                    : Visibility.Visible;

                RequestExtraTimeButton.Visibility = isOverTimeLimit ? Visibility.Visible : Visibility.Collapsed;
                AcknowledgeMessageButton.Content = "Con đã đọc";
                AcknowledgeMessageButton.Visibility = lockClose ? Visibility.Collapsed : Visibility.Visible;

                FooterHintText.Text = lockClose
                    ? "Cửa sổ chỉ đóng khi con tắt ứng dụng/tab đang mở hoặc bố/mẹ cho phép."
                    : "Bấm \"Con đã đọc\" để đóng thông báo này.";
                if (isOverTimeLimit)
                {
                    RefreshCooldownUi();
                }
                else
                {
                    _cooldownTimer.Stop();
                }
                break;

            case AlertDisplayMode.ShutdownCountdown:
                OuterCardBorder.BorderBrush = CreateBrush("#EF4444");
                HeaderBanner.Background = CreateBrush("#FEE2E2");
                HeaderTitleText.Foreground = CreateBrush("#991B1B");
                HeaderTitleText.Text = string.IsNullOrWhiteSpace(headerTitle)
                    ? "🛑 Lệnh tắt máy từ bố/mẹ"
                    : headerTitle.Trim();

                ElapsedTimeText.Visibility = Visibility.Collapsed;
                ShutdownCountdownPanel.Visibility = Visibility.Visible;
                int safeSec = Math.Max(0, shutdownRemainingSeconds);
                ShutdownCountdownProgressBar.Maximum = Math.Max(1, safeSec);
                ShutdownCountdownProgressBar.Value = safeSec;
                ShutdownCountdownText.Text = $"{safeSec} giây";
                CurrentActivityBorder.Visibility = Visibility.Collapsed;

                RequestExtraTimeButton.Visibility = Visibility.Collapsed;
                AcknowledgeMessageButton.Visibility = Visibility.Collapsed;

                FooterHintText.Text = "Hệ thống đang đếm ngược tắt máy và đã khóa đóng cửa sổ này.";
                _cooldownTimer.Stop();
                break;

            case AlertDisplayMode.CurfewLock:
                OuterCardBorder.BorderBrush = CreateBrush("#4F46E5");
                HeaderBanner.Background = CreateBrush("#EEF2FF");
                HeaderTitleText.Foreground = CreateBrush("#312E81");
                HeaderTitleText.Text = string.IsNullOrWhiteSpace(headerTitle)
                    ? "🌙 Đã đến giờ giới nghiêm!"
                    : headerTitle.Trim();

                ElapsedTimeText.Text = string.IsNullOrWhiteSpace(parentMessage)
                    ? "Đã đến giờ giới nghiêm, con đi ngủ nhé!"
                    : parentMessage.Trim();
                ElapsedTimeText.Visibility = Visibility.Visible;
                ShutdownCountdownPanel.Visibility = Visibility.Collapsed;
                CurrentActivityBorder.Visibility = Visibility.Collapsed;

                RequestExtraTimeButton.Visibility = Visibility.Visible;
                AcknowledgeMessageButton.Visibility = Visibility.Collapsed;

                FooterHintText.Text = "Cửa sổ đã khóa trong giờ giới nghiêm. Con có thể bấm \"Xin bố/mẹ thêm giờ\" để gửi yêu cầu.";
                messageBoxText = null;
                RefreshCooldownUi();
                break;

            case AlertDisplayMode.ParentLock:
                OuterCardBorder.BorderBrush = CreateBrush("#EF4444");
                HeaderBanner.Background = CreateBrush("#FEE2E2");
                HeaderTitleText.Foreground = CreateBrush("#991B1B");
                HeaderTitleText.Text = string.IsNullOrWhiteSpace(headerTitle)
                    ? "🔒 Thiết bị đang tạm khóa"
                    : headerTitle.Trim();

                ElapsedTimeText.Text = string.IsNullOrWhiteSpace(parentMessage)
                    ? "Thiết bị đang tạm khóa theo yêu cầu của bố/mẹ."
                    : parentMessage.Trim();
                ElapsedTimeText.Visibility = Visibility.Visible;
                ShutdownCountdownPanel.Visibility = Visibility.Collapsed;
                CurrentActivityBorder.Visibility = Visibility.Collapsed;

                RequestExtraTimeButton.Visibility = Visibility.Collapsed;
                AcknowledgeMessageButton.Visibility = Visibility.Collapsed;

                FooterHintText.Text = "Thiết bị đang bị khóa bởi bố/mẹ và không thể tự đóng cửa sổ này.";
                messageBoxText = null;
                _cooldownTimer.Stop();
                break;

            case AlertDisplayMode.FocusLock:
                OuterCardBorder.BorderBrush = CreateBrush("#4F46E5");
                HeaderBanner.Background = CreateBrush("#EEF2FF");
                HeaderTitleText.Foreground = CreateBrush("#312E81");
                HeaderTitleText.Text = string.IsNullOrWhiteSpace(headerTitle)
                    ? "📚 Đang trong giờ học bài!"
                    : headerTitle.Trim();

                ElapsedTimeText.Text = string.IsNullOrWhiteSpace(parentMessage)
                    ? "Đang trong giờ học bài, con hoàn thành bài tập trước nhé!"
                    : parentMessage.Trim();
                ElapsedTimeText.Visibility = Visibility.Visible;
                ShutdownCountdownPanel.Visibility = Visibility.Collapsed;
                CurrentActivityBorder.Visibility = Visibility.Visible;

                RequestExtraTimeButton.Visibility = Visibility.Collapsed;
                AcknowledgeMessageButton.Visibility = Visibility.Collapsed;

                FooterHintText.Text = "Cửa sổ sẽ tự động đóng ngay khi con tắt game và tập trung học bài.";
                messageBoxText = null;
                _cooldownTimer.Stop();
                break;
        }

        UpdateParentMessage(messageBoxText, sentLocalTime);
    }

    public void UpdateActivity(int activeSeconds, string currentApp, string currentWindowTitle)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => UpdateActivity(activeSeconds, currentApp, currentWindowTitle));
            return;
        }

        if (_currentMode is AlertDisplayMode.TimeLimit or AlertDisplayMode.ParentMessage)
        {
            int minutes = Math.Max(0, activeSeconds / 60);
            ElapsedTimeText.Text = $"Con đã xem/chơi liên tục: {minutes} phút";
        }

        string appLabel = string.IsNullOrWhiteSpace(currentApp) ? "Không xác định" : currentApp;
        CurrentActivityText.Text = string.IsNullOrWhiteSpace(currentWindowTitle)
            ? appLabel
            : $"{appLabel} — {currentWindowTitle}";

        if (_currentMode == AlertDisplayMode.ParentMessage)
        {
            CurrentActivityBorder.Visibility = string.IsNullOrWhiteSpace(currentApp) && string.IsNullOrWhiteSpace(currentWindowTitle)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
    }

    public void UpdateParentMessage(string? message, DateTime? sentLocalTime = null)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => UpdateParentMessage(message, sentLocalTime));
            return;
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            ParentMessageBorder.Visibility = Visibility.Collapsed;
            ParentMessageText.Text = string.Empty;
            ParentMessageTimeText.Text = string.Empty;
            return;
        }

        ParentMessageText.Text = message.Trim();
        ParentMessageTimeText.Text = sentLocalTime.HasValue
            ? $"Gửi lúc {sentLocalTime.Value:HH:mm:ss dd/MM}"
            : $"Gửi lúc {DateTime.Now:HH:mm:ss dd/MM}";
        ParentMessageBorder.Visibility = Visibility.Visible;
    }

    public void UpdateRewardBank(int rewardBankMinutes)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => UpdateRewardBank(rewardBankMinutes));
            return;
        }

        if (rewardBankMinutes > 0)
        {
            RewardBankBadgeText.Text = $"⭐ Ngân hàng phút thưởng của con: {rewardBankMinutes} phút";
            RewardBankBadge.Visibility = Visibility.Visible;
        }
        else
        {
            RewardBankBadgeText.Text = string.Empty;
            RewardBankBadge.Visibility = Visibility.Collapsed;
        }
    }

    public void UpdateShutdownCountdown(int remainingSeconds)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => UpdateShutdownCountdown(remainingSeconds));
            return;
        }

        int safeRemaining = Math.Max(0, remainingSeconds);
        ShutdownCountdownText.Text = $"{safeRemaining} giây";
        ShutdownCountdownProgressBar.Value = safeRemaining;
    }

    public void ShowDenyMessage(string message, DateTime? sentLocalTime = null)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => ShowDenyMessage(message, sentLocalTime));
            return;
        }

        UpdateParentMessage(message, sentLocalTime);
        DenyMessageText.Visibility = Visibility.Collapsed;
    }

    public void ClearDenyMessage()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(ClearDenyMessage);
            return;
        }

        DenyMessageText.Visibility = Visibility.Collapsed;
        if (_currentMode is AlertDisplayMode.TimeLimit or AlertDisplayMode.DailyQuotaExhausted or AlertDisplayMode.CurfewLock)
        {
            ParentMessageBorder.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    /// Closes the alert window programmatically; all user-initiated close attempts are blocked.
    /// </summary>
    public void CloseFromCode()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(CloseFromCode);
            return;
        }

        _cooldownTimer.Stop();
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            return;
        }

        _cooldownTimer.Stop();
        base.OnClosing(e);
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.System && e.SystemKey == Key.F4 && _currentMode != AlertDisplayMode.PerAppLimitExceeded)
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && _currentMode == AlertDisplayMode.PerAppLimitExceeded)
        {
            e.Handled = true;
            CloseFromCode();
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    private async void RequestExtraTimeButton_Click(object sender, RoutedEventArgs e)
    {
        DateTime? existingCooldown = _getCooldownUntilUtc();
        if (existingCooldown.HasValue && existingCooldown.Value > DateTime.UtcNow)
        {
            RefreshCooldownUi();
            return;
        }

        _setCooldownUntilUtc(DateTime.UtcNow.AddSeconds(CooldownSeconds));
        ClearDenyMessage();
        RefreshCooldownUi();

        try
        {
            await _onRequestExtraTime();
        }
        catch
        {
            // Keep cooldown active to prevent rapid retry spam even if offline
        }
    }

    private void AcknowledgeMessageButton_Click(object sender, RoutedEventArgs e)
    {
        if ((_currentMode == AlertDisplayMode.ParentMessage && !_requireCloseForMessage)
            || _currentMode == AlertDisplayMode.PerAppLimitExceeded)
        {
            CloseFromCode();
        }
    }

    private void RefreshCooldownUi()
    {
        if (_currentMode is AlertDisplayMode.ShutdownCountdown or AlertDisplayMode.ParentLock
            || (_currentMode == AlertDisplayMode.ParentMessage && RequestExtraTimeButton.Visibility != Visibility.Visible))
        {
            _cooldownTimer.Stop();
            return;
        }

        DateTime? cooldownUntil = _getCooldownUntilUtc();
        if (cooldownUntil.HasValue)
        {
            int remaining = (int)Math.Ceiling((cooldownUntil.Value - DateTime.UtcNow).TotalSeconds);
            if (remaining > 0)
            {
                RequestExtraTimeButton.IsEnabled = false;
                RequestExtraTimeButton.Content = $"Đã gửi yêu cầu (chờ {remaining}s)";
                if (!_cooldownTimer.IsEnabled)
                {
                    _cooldownTimer.Start();
                }

                return;
            }
        }

        _cooldownTimer.Stop();
        RequestExtraTimeButton.IsEnabled = true;
        RequestExtraTimeButton.Content = "Xin bố/mẹ thêm giờ";
    }

    private void ApplyBackdropForMode(AlertDisplayMode mode, bool isForced)
    {
        bool useFullScreenBackdrop = mode != AlertDisplayMode.ParentMessage || isForced;
        if (useFullScreenBackdrop)
        {
            SizeToContent = SizeToContent.Manual;
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;
            MaxHeight = double.PositiveInfinity;
            BackdropGrid.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xD9, 0x0F, 0x17, 0x2A));
            OuterCardBorder.Width = 740;
        }
        else
        {
            BackdropGrid.Background = System.Windows.Media.Brushes.Transparent;
            OuterCardBorder.ClearValue(WidthProperty);
            Width = 700;
            MaxHeight = 780;
            SizeToContent = SizeToContent.Height;
        }
    }

    private static SolidColorBrush CreateBrush(string hex)
    {
        return (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    }
}
