using System.Windows;
using System.Windows.Input;

namespace KidGuard.Tray.Windows;

/// <summary>
/// Modal dialog prompting for the parent access code (6-digit one-time TOTP code from the parent app,
/// or static PIN if allowed) before permitting protected tray actions.
/// Never logs entered codes.
/// </summary>
public partial class PinPromptWindow : Window
{
    private readonly Func<string, Task<(bool IsValid, string? ErrorMessage)>> _verifyCodeAsync;
    private bool _isVerifying;

    public PinPromptWindow(
        Func<string, bool> verifyPin,
        string? promptMessage = null,
        bool requireOneTimeCodeOnly = false)
        : this(
            code => Task.FromResult((
                verifyPin(code),
                (string?)"Mã truy cập phụ huynh không đúng. Vui lòng thử lại.")),
            promptMessage,
            requireOneTimeCodeOnly)
    {
        ArgumentNullException.ThrowIfNull(verifyPin);
    }

    public PinPromptWindow(
        Func<string, Task<(bool IsValid, string? ErrorMessage)>> verifyCodeAsync,
        string? promptMessage = null,
        bool requireOneTimeCodeOnly = false)
    {
        _verifyCodeAsync = verifyCodeAsync ?? throw new ArgumentNullException(nameof(verifyCodeAsync));
        InitializeComponent();

        if (!string.IsNullOrWhiteSpace(promptMessage))
        {
            PromptTextBlock.Text = promptMessage;
        }

        SubtitleTextBlock.Text = requireOneTimeCodeOnly
            ? "Mã truy cập phụ huynh: Chỉ chấp nhận mã 6 số 1 lần hiển thị trên điện thoại phụ huynh."
            : "Mã truy cập phụ huynh (mã 6 số 1 lần trên điện thoại, hoặc mã PIN tĩnh nếu được phép).";

        Loaded += (_, _) => PinPasswordBox.Focus();
    }

    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private async void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        await TryValidateAndCloseAsync();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isVerifying)
        {
            return;
        }

        DialogResult = false;
        Close();
    }

    private async void PinPasswordBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await TryValidateAndCloseAsync();
        }
        else if (ErrorTextBlock.Visibility == Visibility.Visible)
        {
            ErrorTextBlock.Visibility = Visibility.Collapsed;
        }
    }

    private async Task TryValidateAndCloseAsync()
    {
        if (_isVerifying)
        {
            return;
        }

        string enteredCode = PinPasswordBox.Password;
        if (string.IsNullOrWhiteSpace(enteredCode))
        {
            ShowError("Vui lòng nhập mã truy cập phụ huynh.");
            return;
        }

        _isVerifying = true;
        SetBusyState(true);

        try
        {
            (bool isValid, string? errorMessage) = await _verifyCodeAsync(enteredCode);
            if (isValid)
            {
                PinPasswordBox.Clear();
                DialogResult = true;
                Close();
                return;
            }

            ShowError(string.IsNullOrWhiteSpace(errorMessage)
                ? "Mã truy cập không đúng hoặc đã hết hạn. Vui lòng thử lại."
                : errorMessage.Trim());
        }
        catch
        {
            ShowError("Không thể kiểm tra mã truy cập phụ huynh lúc này. Vui lòng thử lại.");
        }
        finally
        {
            _isVerifying = false;
            if (IsLoaded)
            {
                SetBusyState(false);
                if (DialogResult != true)
                {
                    PinPasswordBox.Clear();
                    PinPasswordBox.Focus();
                }
            }
        }
    }

    private void SetBusyState(bool busy)
    {
        PinPasswordBox.IsEnabled = !busy;
        ConfirmButton.IsEnabled = !busy;
        CancelButton.IsEnabled = !busy;
        ConfirmButton.Content = busy ? "Đang kiểm tra..." : "Xác nhận";
    }

    private void ShowError(string message)
    {
        ErrorTextBlock.Text = message;
        ErrorTextBlock.Visibility = Visibility.Visible;
    }
}
