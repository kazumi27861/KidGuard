using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KidGuard.Shared.Models;

namespace KidGuard.Tray.Windows;

/// <summary>
/// Win11 Fluent dialog allowing the child to request one-tap parent approval
/// for a blocked executable (Downloads/USB) or a recently blocked web domain.
/// </summary>
public partial class DownloadApprovalWindow : Window
{
    private readonly Func<string?, Task<(bool Submitted, string? ErrorMessage)>> _onSubmitAsync;
    private readonly string _submitButtonDefaultText;
    private bool _isSubmitting;
    private bool _isSubmitted;

    public DownloadApprovalWindow(
        string requestType,
        string target,
        string? sourceOrCategoryLabel,
        string? fileSha256,
        Func<string?, Task<(bool Submitted, string? ErrorMessage)>> onSubmitAsync)
    {
        _onSubmitAsync = onSubmitAsync ?? throw new ArgumentNullException(nameof(onSubmitAsync));
        RequestType = string.IsNullOrWhiteSpace(requestType) ? ApprovalRequest.TypeFileExec : requestType.Trim();
        Target = target?.Trim() ?? string.Empty;
        FileSha256 = string.IsNullOrWhiteSpace(fileSha256) ? null : fileSha256.Trim();

        InitializeComponent();

        bool isWeb = string.Equals(RequestType, ApprovalRequest.TypeWebDomain, StringComparison.OrdinalIgnoreCase);
        if (isWeb)
        {
            Title = "KidGuard - Xin mở trang web";
            BannerTitleText.Text = "🌐 Xin bố/mẹ mở trang web vừa bị chặn";
            BannerSubtitleText.Text = "Gửi yêu cầu tới điện thoại bố/mẹ để duyệt mở trang web này bằng 1 chạm.";
            TargetLabelText.Text = "Trang web vừa bị chặn:";
            _submitButtonDefaultText = "🙋 Xin bố/mẹ mở trang web này";
            CloseActionButton.Content = "Hủy";
        }
        else
        {
            Title = "KidGuard - Xin phép chạy tệp";
            BannerTitleText.Text = "🛡️ Tệp thực thi vừa bị chặn";
            BannerSubtitleText.Text = "KidGuard tạm chặn để bảo vệ máy tính. Con có thể gửi yêu cầu để bố/mẹ duyệt 1 chạm.";
            TargetLabelText.Text = "Tệp bị chặn:";
            _submitButtonDefaultText = "🙋 Xin bố/mẹ cho chạy tệp này";
            CloseActionButton.Content = "Đóng";
        }

        TargetNameText.Text = string.IsNullOrWhiteSpace(Target) ? "(Không rõ)" : Target;
        SubmitRequestButton.Content = _submitButtonDefaultText;

        if (!string.IsNullOrWhiteSpace(sourceOrCategoryLabel))
        {
            string prefix = isWeb ? "Danh mục: " : "Nguồn: ";
            SourceBadgeText.Text = sourceOrCategoryLabel.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? sourceOrCategoryLabel.Trim()
                : $"{prefix}{sourceOrCategoryLabel.Trim()}";
            SourceBadgeBorder.Visibility = Visibility.Visible;
        }
        else
        {
            SourceBadgeBorder.Visibility = Visibility.Collapsed;
        }

        Loaded += (_, _) => ReasonTextBox.Focus();
    }

    public string RequestType { get; }

    public string Target { get; }

    public string? FileSha256 { get; }

    public void MarkResolvedExternally(string message, bool approved)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => MarkResolvedExternally(message, approved));
            return;
        }

        _isSubmitted = true;
        SubmitRequestButton.IsEnabled = false;
        ReasonTextBox.IsEnabled = false;
        CloseActionButton.Content = "Đóng";
        ShowFeedback(message, isSuccess: approved);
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
        if (_isSubmitting)
        {
            return;
        }

        Close();
    }

    private async void SubmitRequestButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isSubmitting || _isSubmitted)
        {
            return;
        }

        _isSubmitting = true;
        SubmitRequestButton.IsEnabled = false;
        ReasonTextBox.IsEnabled = false;
        CloseActionButton.IsEnabled = false;
        SubmitRequestButton.Content = "Đang gửi yêu cầu...";

        try
        {
            string? reason = string.IsNullOrWhiteSpace(ReasonTextBox.Text)
                ? null
                : ReasonTextBox.Text.Trim();

            (bool submitted, string? errorMessage) = await _onSubmitAsync(reason);
            if (submitted)
            {
                _isSubmitted = true;
                SubmitRequestButton.Content = "✓ Đã gửi tới bố/mẹ";
                CloseActionButton.Content = "Đóng";
                ShowFeedback(
                    "✅ Đã gửi yêu cầu tới điện thoại bố/mẹ! Hãy chờ bố/mẹ duyệt nhé.",
                    isSuccess: true);
            }
            else
            {
                SubmitRequestButton.IsEnabled = true;
                ReasonTextBox.IsEnabled = true;
                SubmitRequestButton.Content = _submitButtonDefaultText;
                ShowFeedback(
                    string.IsNullOrWhiteSpace(errorMessage)
                        ? "Không thể gửi yêu cầu lúc này. Vui lòng thử lại sau."
                        : errorMessage.Trim(),
                    isSuccess: false);
            }
        }
        catch
        {
            SubmitRequestButton.IsEnabled = true;
            ReasonTextBox.IsEnabled = true;
            SubmitRequestButton.Content = _submitButtonDefaultText;
            ShowFeedback(
                "Không thể kết nối dịch vụ KidGuard để gửi yêu cầu. Vui lòng thử lại sau.",
                isSuccess: false);
        }
        finally
        {
            _isSubmitting = false;
            CloseActionButton.IsEnabled = true;
        }
    }

    private void ShowFeedback(string message, bool isSuccess)
    {
        StatusFeedbackBorder.Background = CreateBrush(isSuccess ? "#ECFDF5" : "#FEF2F2");
        StatusFeedbackBorder.BorderBrush = CreateBrush(isSuccess ? "#A7F3D0" : "#FCA5A5");
        StatusFeedbackText.Foreground = CreateBrush(isSuccess ? "#065F46" : "#991B1B");
        StatusFeedbackText.Text = message;
        StatusFeedbackBorder.Visibility = Visibility.Visible;
    }

    private static SolidColorBrush CreateBrush(string hex)
    {
        return (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    }
}
