using System.Diagnostics;
using System.IO;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;

namespace KidGuard.Tray.Windows;

/// <summary>
/// Dual-mode onboarding and re-linking window supporting zero-JSON Cloud Shared login/sign-up
/// and advanced Self-Hosted Firebase onboarding, followed by PC device registration/replacement.
/// </summary>
public partial class LoginWindow : Window
{
    private static readonly System.Windows.Media.Brush StatusOkBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(4, 120, 87));
    private static readonly System.Windows.Media.Brush StatusWarnBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(180, 83, 9));

    private readonly LocalConfig _localConfig;
    private readonly FirebaseBridge _firebaseBridge;
    private readonly HashSet<string> _existingDeviceIds = new(StringComparer.OrdinalIgnoreCase);

    private CloudAuthState? _currentAuthState;
    private bool _isSelectionStep;
    private bool _isBusy;

    public LoginWindow(LocalConfig localConfig, FirebaseBridge firebaseBridge)
    {
        _localConfig = localConfig ?? throw new ArgumentNullException(nameof(localConfig));
        _firebaseBridge = firebaseBridge ?? throw new ArgumentNullException(nameof(firebaseBridge));

        InitializeComponent();
        HeaderTitleText.Text = $"Liên kết thiết bị KidGuard v{KidGuardConstants.AppVersion}";

        string initialEmail = _localConfig.LinkedParentEmail?.Trim() ?? string.Empty;
        CloudEmailTextBox.Text = initialEmail;
        SelfHostedEmailTextBox.Text = initialEmail;
        NewDeviceNameTextBox.Text = string.IsNullOrWhiteSpace(_localConfig.DeviceName)
            ? Environment.MachineName
            : _localConfig.DeviceName;

        Loaded += LoginWindow_Loaded;
    }

    public bool ReplaceExistingSelected { get; private set; }

    private bool IsCloudModeSelected => CloudModeTab?.IsChecked == true;

    private bool IsCloudSignUpSelected => CloudSignUpRadio?.IsChecked == true;

    private async void LoginWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await RefreshAuthStateUiAsync(autoSelectMode: true);
        FocusActiveInput();
    }

    private void ConnectionModeTab_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        HideError();
        UpdateModeVisibility();
        FocusActiveInput();
    }

    private void CloudActionRadio_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        HideError();
        UpdateCloudSubModeVisibility();
        FocusActiveInput();
    }

    private void CloudPasswordBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _isBusy || _isSelectionStep || !IsCloudModeSelected)
        {
            return;
        }

        if (IsCloudSignUpSelected)
        {
            CloudConfirmPasswordBox.Focus();
        }
        else
        {
            PrimaryButton_Click(sender, new RoutedEventArgs());
        }
    }

    private void CloudConfirmPasswordBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_isBusy && !_isSelectionStep && IsCloudModeSelected && IsCloudSignUpSelected)
        {
            PrimaryButton_Click(sender, new RoutedEventArgs());
        }
    }

    private void PinPasswordBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_isBusy && !_isSelectionStep && !IsCloudModeSelected)
        {
            PrimaryButton_Click(sender, new RoutedEventArgs());
        }
    }

    private void DeviceModeRadio_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        bool useNew = NewDeviceRadio.IsChecked == true;
        NewDeviceNameTextBox.IsEnabled = useNew;
        UseHardwareIdCheckBox.IsEnabled = useNew;
        ExistingDevicesComboBox.IsEnabled = !useNew && ExistingDevicesComboBox.Items.Count > 0;
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        _isSelectionStep = false;
        AuthPanel.Visibility = Visibility.Visible;
        DeviceSelectionPanel.Visibility = Visibility.Collapsed;
        BackButton.Visibility = Visibility.Collapsed;
        UpdateModeVisibility();
        HideError();
        FocusActiveInput();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        DialogResult = false;
        Close();
    }

    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            DragMove();
        }
    }

    private void QrPairingButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        var qrWindow = new QrPairingWindow(_localConfig)
        {
            Owner = this
        };
        qrWindow.ShowDialog();
    }

    private async void CloudSignOutButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        HideError();
        SetBusy(true, "Đang đăng xuất...");
        try
        {
            _currentAuthState = await _firebaseBridge.CloudSignOutAsync();
            CloudPasswordBox.Clear();
            CloudConfirmPasswordBox.Clear();
            await RefreshAuthStateUiAsync(autoSelectMode: false);
            FocusActiveInput();
        }
        catch (Exception ex)
        {
            ShowError(FormatAuthOrFirebaseError(ex));
        }
        finally
        {
            SetBusy(false, GetIdlePrimaryButtonText());
        }
    }

    private async void BrowseAdminKeyButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        HideError();
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chọn tệp khóa Service Account (firebase-admin.json)",
            Filter = "Tệp khóa Firebase Admin (*.json)|*.json|Tất cả tệp (*.*)|*.*",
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

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        if (!ValidateServiceAccountJsonFile(dialog.FileName, out string? validationError))
        {
            ShowError(validationError ?? "Tệp firebase-admin.json không hợp lệ.");
            return;
        }

        SetBusy(true, "Đang nạp tệp khóa...");
        try
        {
            string targetPath = KidGuardConstants.DefaultFirebaseCredentialPath;
            string? targetDir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            string sourceFull = Path.GetFullPath(dialog.FileName);
            string targetFull = Path.GetFullPath(targetPath);

            if (!string.Equals(sourceFull, targetFull, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    File.Copy(sourceFull, targetFull, overwrite: true);
                }
                catch (UnauthorizedAccessException)
                {
                    bool elevatedCopied = await TryCopyAdminKeyElevatedAsync(sourceFull, targetFull);
                    if (!elevatedCopied)
                    {
                        ShowError(
                            "Không đủ quyền ghi đè tệp firebase-admin.json trong C:\\ProgramData\\KidGuard\\. " +
                            "Hãy chấp nhận quyền Quản trị (UAC) hoặc sao chép tệp vào C:\\ProgramData\\KidGuard\\firebase-admin.json.");
                        return;
                    }
                }
            }

            _localConfig.FirebaseCredentialPath = targetPath;
            _localConfig.ConnectionMode = KidGuardConstants.ConnectionModeSelfHosted;
            _localConfig.CloudFamilyUid = null;
            LocalConfigManager.Save(_localConfig);

            RefreshSelfHostedKeyStatus();
            PinPasswordBox.Focus();
        }
        catch (Exception ex)
        {
            ShowError(FormatAuthOrFirebaseError(ex));
        }
        finally
        {
            SetBusy(false, GetIdlePrimaryButtonText());
        }
    }

    private async void PrimaryButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        if (!_isSelectionStep)
        {
            if (IsCloudModeSelected)
            {
                await AuthenticateCloudAndLoadDevicesAsync();
            }
            else
            {
                await AuthenticateSelfHostedAndLoadDevicesAsync();
            }
        }
        else
        {
            await ConfirmDeviceSelectionAsync();
        }
    }

    private async void ForgotPasswordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy || _isSelectionStep || !IsCloudModeSelected || IsCloudSignUpSelected)
        {
            return;
        }

        HideError();
        string email = CloudEmailTextBox.Text.Trim();
        if (!IsValidEmail(email))
        {
            ShowError("Vui lòng nhập email phụ huynh hợp lệ vào ô Email trước khi bấm Quên mật khẩu.");
            CloudEmailTextBox.Focus();
            return;
        }

        SetBusy(true, "Đang gửi email...");
        try
        {
            await _firebaseBridge.SendPasswordResetEmailAsync(email);
            ShowInfo($"✓ Đã gửi email đặt lại mật khẩu tới {email}. Hãy kiểm tra cả Hộp thư rác (Spam).");
        }
        catch (Exception ex)
        {
            ShowError(FormatAuthOrFirebaseError(ex));
        }
        finally
        {
            SetBusy(false, GetIdlePrimaryButtonText());
        }
    }

    private async Task RefreshAuthStateUiAsync(bool autoSelectMode)
    {
        try
        {
            _currentAuthState = await _firebaseBridge.GetAuthStateAsync();
        }
        catch
        {
            _currentAuthState = _firebaseBridge.GetAuthState();
        }

        bool hasSelfHostedKey = (!string.IsNullOrWhiteSpace(_localConfig.FirebaseCredentialPath)
                && File.Exists(_localConfig.FirebaseCredentialPath))
            || File.Exists(KidGuardConstants.DefaultFirebaseCredentialPath);
        bool isExplicitCloud = _currentAuthState is { IsCloudSharedMode: true, IsAuthenticated: true }
            || string.Equals(_localConfig.ConnectionMode?.Trim(), KidGuardConstants.ConnectionModeCloudShared, StringComparison.OrdinalIgnoreCase);

        if (KidGuardConstants.IsInternalOnlyBuild)
        {
            CloudModeTab.Visibility = Visibility.Collapsed;
            SelfHostedModeTab.IsChecked = true;
        }
        else if (autoSelectMode && ((_currentAuthState is { IsCloudSharedMode: false, IsInitialized: true })
            || (hasSelfHostedKey && !isExplicitCloud)))
        {
            SelfHostedModeTab.IsChecked = true;
        }
        else if (autoSelectMode)
        {
            CloudModeTab.IsChecked = true;
        }

        if (!string.IsNullOrWhiteSpace(_currentAuthState?.Email) && string.IsNullOrWhiteSpace(CloudEmailTextBox.Text))
        {
            CloudEmailTextBox.Text = _currentAuthState.Email;
        }

        UpdateModeVisibility();
    }

    private void UpdateModeVisibility()
    {
        if (!IsLoaded)
        {
            return;
        }

        bool isCloudMode = IsCloudModeSelected;
        CloudAuthPanel.Visibility = isCloudMode ? Visibility.Visible : Visibility.Collapsed;
        SelfHostedAuthPanel.Visibility = isCloudMode ? Visibility.Collapsed : Visibility.Visible;
        QrPairingButton.Visibility = !isCloudMode && !_isSelectionStep ? Visibility.Visible : Visibility.Collapsed;

        if (isCloudMode)
        {
            bool cloudConfigured = CloudDefaults.IsConfigured || (_currentAuthState?.CloudDefaultsConfigured == true);
            CloudNotConfiguredBanner.Visibility = cloudConfigured ? Visibility.Collapsed : Visibility.Visible;

            bool isAlreadyAuthenticated = _currentAuthState is { IsCloudSharedMode: true, IsAuthenticated: true };
            CloudAlreadySignedInBanner.Visibility = isAlreadyAuthenticated ? Visibility.Visible : Visibility.Collapsed;
            CloudCredentialsPanel.Visibility = isAlreadyAuthenticated ? Visibility.Collapsed : Visibility.Visible;

            if (isAlreadyAuthenticated)
            {
                CloudSignedInEmailText.Text = string.IsNullOrWhiteSpace(_currentAuthState?.Email)
                    ? "(Tài khoản Cloud đang hoạt động)"
                    : _currentAuthState!.Email;
            }

            UpdateCloudSubModeVisibility();
        }
        else
        {
            RefreshSelfHostedKeyStatus();
        }

        if (!_isSelectionStep)
        {
            PrimaryButton.Content = GetIdlePrimaryButtonText();
        }
    }

    private void UpdateCloudSubModeVisibility()
    {
        if (!IsLoaded)
        {
            return;
        }

        bool isSignUp = IsCloudSignUpSelected;
        CloudConfirmPasswordPanel.Visibility = isSignUp ? Visibility.Visible : Visibility.Collapsed;
        ForgotPasswordButton.Visibility = isSignUp ? Visibility.Collapsed : Visibility.Visible;
        CloudHintText.Text = isSignUp
            ? "Tạo tài khoản KidGuard mới dùng chung cho cả điện thoại phụ huynh và máy tính (0 file JSON)."
            : "Dùng cùng Email & Mật khẩu đã tạo trên app KidGuard điện thoại — không cần sao chép tệp JSON.";

        if (!_isSelectionStep && IsCloudModeSelected)
        {
            PrimaryButton.Content = GetIdlePrimaryButtonText();
        }
    }

    private void RefreshSelfHostedKeyStatus()
    {
        bool serviceInitializedSelfHosted = _currentAuthState is { IsCloudSharedMode: false, IsInitialized: true };
        string keyPath = ResolveAdminKeyPath();
        bool hasKeyFile = !string.IsNullOrWhiteSpace(keyPath) && File.Exists(keyPath);

        if (serviceInitializedSelfHosted)
        {
            SelfHostedKeyStatusText.Text = "✓ Dịch vụ đã kết nối với tệp khóa firebase-admin.json.";
            SelfHostedKeyStatusText.Foreground = StatusOkBrush;
            BrowseAdminKeyButton.Content = "📂 Đổi tệp...";
        }
        else if (hasKeyFile)
        {
            SelfHostedKeyStatusText.Text = $"✓ Đã tìm thấy tệp khóa tại {keyPath}";
            SelfHostedKeyStatusText.Foreground = StatusOkBrush;
            BrowseAdminKeyButton.Content = "📂 Đổi tệp...";
        }
        else
        {
            SelfHostedKeyStatusText.Text = "Chưa có tệp firebase-admin.json. Hãy chọn tệp Service Account tải từ Firebase Console.";
            SelfHostedKeyStatusText.Foreground = StatusWarnBrush;
            BrowseAdminKeyButton.Content = "📂 Chọn tệp...";
        }
    }

    private async Task AuthenticateCloudAndLoadDevicesAsync()
    {
        HideError();

        bool alreadyAuthenticated = _currentAuthState is { IsCloudSharedMode: true, IsAuthenticated: true };
        if (!alreadyAuthenticated)
        {
            bool cloudConfigured = CloudDefaults.IsConfigured || (_currentAuthState?.CloudDefaultsConfigured == true);
            if (!cloudConfigured)
            {
                ShowError(
                    "CloudDefaults chưa được cấu hình trong bản dựng này. Hãy chạy apply-cloud-config.ps1 với tệp cloud-config.json " +
                    "hoặc chuyển sang tab 'Chế độ nâng cao: Dùng Firebase riêng' để dùng tệp firebase-admin.json.");
                return;
            }

            string email = CloudEmailTextBox.Text.Trim();
            string password = CloudPasswordBox.Password;
            bool isSignUp = IsCloudSignUpSelected;

            if (!IsValidEmail(email))
            {
                ShowError("Vui lòng nhập địa chỉ email phụ huynh hợp lệ.");
                CloudEmailTextBox.Focus();
                return;
            }

            if (string.IsNullOrEmpty(password))
            {
                ShowError("Vui lòng nhập mật khẩu.");
                CloudPasswordBox.Focus();
                return;
            }

            if (isSignUp)
            {
                if (password.Length < 6)
                {
                    ShowError("Mật khẩu phải có ít nhất 6 ký tự.");
                    CloudPasswordBox.Focus();
                    return;
                }

                string confirmPassword = CloudConfirmPasswordBox.Password;
                if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
                {
                    ShowError("Mật khẩu xác nhận không khớp. Vui lòng kiểm tra lại.");
                    CloudConfirmPasswordBox.SelectAll();
                    CloudConfirmPasswordBox.Focus();
                    return;
                }
            }

            SetBusy(true, isSignUp ? "Đang tạo tài khoản..." : "Đang đăng nhập...");
            try
            {
                _currentAuthState = isSignUp
                    ? await _firebaseBridge.CloudSignUpAsync(email, password)
                    : await _firebaseBridge.CloudSignInAsync(email, password);

                if (string.IsNullOrWhiteSpace(_localConfig.LinkedParentEmail) && !string.IsNullOrWhiteSpace(_currentAuthState.Email))
                {
                    _localConfig.LinkedParentEmail = _currentAuthState.Email;
                }

                await LoadDevicesAndEnterSelectionStepAsync();
            }
            catch (Exception ex)
            {
                ShowError(FormatAuthOrFirebaseError(ex));
            }
            finally
            {
                SetBusy(false, _isSelectionStep ? "Lưu & Kích hoạt" : GetIdlePrimaryButtonText());
            }

            return;
        }

        SetBusy(true, "Đang tải danh sách máy...");
        try
        {
            if (!_firebaseBridge.IsInitialized)
            {
                await _firebaseBridge.InitializeAsync();
            }

            await LoadDevicesAndEnterSelectionStepAsync();
        }
        catch (Exception ex)
        {
            ShowError(FormatAuthOrFirebaseError(ex));
        }
        finally
        {
            SetBusy(false, _isSelectionStep ? "Lưu & Kích hoạt" : GetIdlePrimaryButtonText());
        }
    }

    private async Task AuthenticateSelfHostedAndLoadDevicesAsync()
    {
        HideError();
        string email = SelfHostedEmailTextBox.Text.Trim();
        string pin = PinPasswordBox.Password.Trim();

        if (string.IsNullOrWhiteSpace(pin))
        {
            ShowError("Vui lòng nhập mã PIN phụ huynh.");
            PinPasswordBox.Focus();
            return;
        }

        SetBusy(true, "Đang xác thực...");
        try
        {
            CloudAuthState serviceState;
            try
            {
                serviceState = await _firebaseBridge.GetAuthStateAsync();
            }
            catch
            {
                serviceState = _firebaseBridge.GetAuthState();
            }

            _currentAuthState = serviceState;

            if (serviceState.IsCloudSharedMode || !serviceState.IsInitialized)
            {
                string keyPath = ResolveAdminKeyPath();
                if (string.IsNullOrWhiteSpace(keyPath) || !File.Exists(keyPath))
                {
                    ShowError("Không tìm thấy tệp khóa firebase-admin.json. Hãy bấm 'Chọn tệp...' để nạp tệp Service Account.");
                    return;
                }

                if (serviceState.IsAuthenticated)
                {
                    await _firebaseBridge.CloudSignOutAsync();
                }

                _localConfig.FirebaseCredentialPath = keyPath;
                _localConfig.ConnectionMode = KidGuardConstants.ConnectionModeSelfHosted;
                _localConfig.CloudFamilyUid = null;
                LocalConfigManager.Save(_localConfig);

                bool ready = await EnsureServiceSelfHostedInitializedAsync();
                if (!ready)
                {
                    ShowError(
                        "Đã lưu tệp khóa firebase-admin.json nhưng dịch vụ KidGuardService cần khởi động lại bằng quyền Quản trị để chuyển sang chế độ Firebase riêng.");
                    return;
                }
            }

            if (!_firebaseBridge.IsInitialized)
            {
                await _firebaseBridge.InitializeAsync();
            }

            if (!string.IsNullOrWhiteSpace(email))
            {
                var (exists, emailError) = await _firebaseBridge.VerifyParentEmailExistsAsync(email);
                if (!exists)
                {
                    string friendlyEmailError = string.IsNullOrWhiteSpace(emailError)
                        ? "Email không hợp lệ trên hệ thống Firebase Auth."
                        : (emailError.Contains("Không tìm thấy", StringComparison.OrdinalIgnoreCase)
                           || emailError.Contains("Vui lòng nhập", StringComparison.OrdinalIgnoreCase)
                            ? emailError
                            : FirebaseErrorFormatter.FormatFriendlyError(emailError));
                    ShowError(friendlyEmailError);
                    return;
                }
            }

            string expectedHash = _firebaseBridge.CurrentConfig.ParentPinHash;
            if (!PinHasher.VerifyPin(pin, expectedHash))
            {
                ShowError("Mã PIN phụ huynh không đúng.");
                PinPasswordBox.SelectAll();
                PinPasswordBox.Focus();
                return;
            }

            await LoadDevicesAndEnterSelectionStepAsync();
        }
        catch (Exception ex)
        {
            ShowError(FormatAuthOrFirebaseError(ex));
        }
        finally
        {
            SetBusy(false, _isSelectionStep ? "Lưu & Kích hoạt" : GetIdlePrimaryButtonText());
        }
    }

    private async Task LoadDevicesAndEnterSelectionStepAsync()
    {
        List<DeviceStatus> existingDevices = await _firebaseBridge.GetAllDevicesAsync();
        _existingDeviceIds.Clear();
        foreach (DeviceStatus device in existingDevices)
        {
            if (!string.IsNullOrWhiteSpace(device.DeviceId))
            {
                _existingDeviceIds.Add(device.DeviceId);
            }
        }

        List<DeviceChoiceItem> items = existingDevices
            .Select(d => new DeviceChoiceItem(d.DeviceId, d.DeviceName))
            .ToList();

        ExistingDevicesComboBox.ItemsSource = items;
        if (items.Count > 0)
        {
            int matchingIndex = items.FindIndex(item =>
                string.Equals(item.DeviceName, Environment.MachineName, StringComparison.OrdinalIgnoreCase));
            ExistingDevicesComboBox.SelectedIndex = matchingIndex >= 0 ? matchingIndex : 0;
            ReplaceDeviceRadio.IsEnabled = true;
            ExistingDevicesHintText.Text = $"Tìm thấy {items.Count} máy đã đăng ký trên Firestore.";
        }
        else
        {
            NewDeviceRadio.IsChecked = true;
            ReplaceDeviceRadio.IsEnabled = false;
            ExistingDevicesHintText.Text = "Chưa có máy tính nào được lưu trên Firestore.";
        }

        _isSelectionStep = true;
        AuthPanel.Visibility = Visibility.Collapsed;
        DeviceSelectionPanel.Visibility = Visibility.Visible;
        BackButton.Visibility = Visibility.Visible;
        QrPairingButton.Visibility = Visibility.Collapsed;
        PrimaryButton.Content = "Lưu & Kích hoạt";
        DeviceModeRadio_Changed(this, new RoutedEventArgs());
    }

    private async Task ConfirmDeviceSelectionAsync()
    {
        HideError();

        bool replaceExisting = ReplaceDeviceRadio.IsChecked == true;
        bool effectiveReplaceExisting = replaceExisting;
        string targetDeviceId;
        string targetDeviceName;

        if (replaceExisting)
        {
            if (ExistingDevicesComboBox.SelectedItem is not DeviceChoiceItem selected)
            {
                ShowError("Vui lòng chọn một thiết bị cũ trong danh sách.");
                return;
            }

            targetDeviceId = selected.DeviceId;
            targetDeviceName = selected.DeviceName;
        }
        else
        {
            string enteredName = NewDeviceNameTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(enteredName))
            {
                ShowError("Tên máy tính không được để trống.");
                NewDeviceNameTextBox.Focus();
                return;
            }

            if (UseHardwareIdCheckBox.IsChecked == true)
            {
                targetDeviceId = HardwareIdProvider.GenerateHardwareDeviceId();
                effectiveReplaceExisting = _existingDeviceIds.Contains(targetDeviceId);
            }
            else
            {
                targetDeviceId = Guid.NewGuid().ToString();
                effectiveReplaceExisting = false;
            }

            targetDeviceName = enteredName;
        }

        SetBusy(true, "Đang đăng ký...");
        try
        {
            bool isCloudMode = IsCloudModeSelected;
            string linkedEmail = isCloudMode
                ? (!string.IsNullOrWhiteSpace(_currentAuthState?.Email)
                    ? _currentAuthState!.Email
                    : CloudEmailTextBox.Text.Trim())
                : SelfHostedEmailTextBox.Text.Trim();

            _localConfig.ConnectionMode = isCloudMode
                ? KidGuardConstants.ConnectionModeCloudShared
                : KidGuardConstants.ConnectionModeSelfHosted;
            _localConfig.CloudFamilyUid = isCloudMode
                ? (!string.IsNullOrWhiteSpace(_currentAuthState?.CloudFamilyUid)
                    ? _currentAuthState!.CloudFamilyUid
                    : _localConfig.CloudFamilyUid)
                : null;
            _localConfig.DeviceId = targetDeviceId;
            _localConfig.DeviceName = targetDeviceName;
            _localConfig.LinkedParentEmail = linkedEmail;
            _localConfig.IsDeviceLinked = true;
            try
            {
                LocalConfigManager.Save(_localConfig);
            }
            catch (UnauthorizedAccessException) when (_firebaseBridge.UseServicePipeProxy)
            {
                // KidGuard.Tray runs asInvoker; KidGuard.Service (SYSTEM) persists local_config.json via RegisterDeviceAsync.
            }

            await _firebaseBridge.RegisterDeviceAsync(effectiveReplaceExisting);

            ReplaceExistingSelected = effectiveReplaceExisting;
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            _localConfig.IsDeviceLinked = false;
            ShowError(FormatAuthOrFirebaseError(ex));
        }
        finally
        {
            SetBusy(false, "Lưu & Kích hoạt");
        }
    }

    private async Task<bool> EnsureServiceSelfHostedInitializedAsync()
    {
        try
        {
            CloudAuthState current = await _firebaseBridge.GetAuthStateAsync();
            if (!current.IsCloudSharedMode && current.IsInitialized)
            {
                _currentAuthState = current;
                return true;
            }
        }
        catch
        {
            // Service might be restarting or needs restart
        }

        bool restarted = await TryRestartKidGuardServiceElevatedAsync();
        if (!restarted)
        {
            return false;
        }

        for (int attempt = 0; attempt < 15; attempt++)
        {
            try
            {
                CloudAuthState state = await _firebaseBridge.GetAuthStateAsync();
                _currentAuthState = state;
                if (!state.IsCloudSharedMode && state.IsInitialized)
                {
                    return true;
                }
            }
            catch
            {
                // Pipe may still be initializing immediately after service restart
            }

            await Task.Delay(700);
        }

        return false;
    }

    private static async Task<bool> TryRestartKidGuardServiceElevatedAsync()
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -Command \"Restart-Service -Name '{KidGuardConstants.ServiceName}' -Force\"",
                Verb = "runas",
                UseShellExecute = true,
                CreateNoWindow = true
            };

            using Process? proc = Process.Start(startInfo);
            if (proc is null)
            {
                return false;
            }

            await proc.WaitForExitAsync();
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> TryCopyAdminKeyElevatedAsync(string sourcePath, string destinationPath)
    {
        try
        {
            string escapedSrc = sourcePath.Replace("'", "''", StringComparison.Ordinal);
            string escapedDst = destinationPath.Replace("'", "''", StringComparison.Ordinal);
            string psScript =
                $"Copy-Item -LiteralPath '{escapedSrc}' -Destination '{escapedDst}' -Force; " +
                $"& icacls.exe '{escapedDst}' /inheritance:r /grant:r '*S-1-5-18:F' '*S-1-5-32-544:F' | Out-Null";

            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -Command \"{psScript.Replace("\"", "\\\"", StringComparison.Ordinal)}\"",
                Verb = "runas",
                UseShellExecute = true,
                CreateNoWindow = true
            };

            using Process? proc = Process.Start(startInfo);
            if (proc is null)
            {
                return false;
            }

            await proc.WaitForExitAsync();
            return proc.ExitCode == 0 && File.Exists(destinationPath);
        }
        catch
        {
            return false;
        }
    }

    private string ResolveAdminKeyPath()
    {
        if (!string.IsNullOrWhiteSpace(_localConfig.FirebaseCredentialPath)
            && File.Exists(_localConfig.FirebaseCredentialPath))
        {
            return _localConfig.FirebaseCredentialPath;
        }

        return KidGuardConstants.DefaultFirebaseCredentialPath;
    }

    private static bool ValidateServiceAccountJsonFile(string filePath, out string? errorMessage)
    {
        errorMessage = null;
        string rawJson;
        try
        {
            rawJson = File.ReadAllText(filePath, Encoding.UTF8).TrimStart('\uFEFF').Trim();
        }
        catch (Exception ex)
        {
            errorMessage = $"Không thể đọc tệp đã chọn: {ex.Message}";
            return false;
        }

        if (string.IsNullOrWhiteSpace(rawJson))
        {
            errorMessage = "Tệp JSON đang trống.";
            return false;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(rawJson);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errorMessage = "Tệp JSON không hợp lệ (cần đối tượng JSON Service Account).";
                return false;
            }

            if (root.TryGetProperty("project_info", out _) && root.TryGetProperty("client", out _))
            {
                errorMessage = "Đây là tệp google-services.json (dành cho Android), không phải tệp firebase-admin.json (Service Account PC).";
                return false;
            }

            string type = root.TryGetProperty("type", out JsonElement typeEl) && typeEl.ValueKind == JsonValueKind.String
                ? typeEl.GetString() ?? string.Empty
                : string.Empty;
            string projectId = root.TryGetProperty("project_id", out JsonElement projEl) && projEl.ValueKind == JsonValueKind.String
                ? projEl.GetString() ?? string.Empty
                : string.Empty;
            string privateKey = root.TryGetProperty("private_key", out JsonElement keyEl) && keyEl.ValueKind == JsonValueKind.String
                ? keyEl.GetString() ?? string.Empty
                : string.Empty;

            if (!string.Equals(type.Trim(), "service_account", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(projectId)
                || string.IsNullOrWhiteSpace(privateKey))
            {
                errorMessage = "Tệp đã chọn không phải tệp khóa firebase-admin.json hợp lệ (thiếu type=service_account, project_id hoặc private_key).";
                return false;
            }

            return true;
        }
        catch (JsonException)
        {
            errorMessage = "Tệp không đúng định dạng JSON hợp lệ.";
            return false;
        }
    }

    private string GetIdlePrimaryButtonText()
    {
        if (_isSelectionStep)
        {
            return "Lưu & Kích hoạt";
        }

        if (!IsCloudModeSelected)
        {
            return "Tiếp tục";
        }

        if (_currentAuthState is { IsCloudSharedMode: true, IsAuthenticated: true })
        {
            return "Tiếp tục";
        }

        return IsCloudSignUpSelected ? "Đăng ký tài khoản" : "Đăng nhập";
    }

    private void FocusActiveInput()
    {
        if (_isSelectionStep)
        {
            return;
        }

        if (IsCloudModeSelected)
        {
            if (_currentAuthState is { IsCloudSharedMode: true, IsAuthenticated: true })
            {
                PrimaryButton.Focus();
            }
            else if (string.IsNullOrWhiteSpace(CloudEmailTextBox.Text))
            {
                CloudEmailTextBox.Focus();
            }
            else
            {
                CloudPasswordBox.Focus();
            }
        }
        else
        {
            PinPasswordBox.Focus();
        }
    }

    private static bool IsValidEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        return MailAddress.TryCreate(email, out MailAddress? parsed)
            && parsed.Host.Contains('.', StringComparison.Ordinal);
    }

    private static string FormatAuthOrFirebaseError(Exception ex)
    {
        string formatted = FirebaseErrorFormatter.FormatFriendlyError(ex);
        if (ex is InvalidOperationException inv
            && formatted.StartsWith("Lỗi kết nối Firebase: ", StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(inv.Message)
            && !inv.Message.Contains("Pipe", StringComparison.OrdinalIgnoreCase)
            && !inv.Message.Contains("StatusCode=", StringComparison.OrdinalIgnoreCase))
        {
            return inv.Message;
        }

        return formatted;
    }

    private void SetBusy(bool busy, string primaryButtonText)
    {
        _isBusy = busy;
        PrimaryButton.IsEnabled = !busy;
        BackButton.IsEnabled = !busy;
        CancelButton.IsEnabled = !busy;
        QrPairingButton.IsEnabled = !busy;
        CloudModeTab.IsEnabled = !busy;
        SelfHostedModeTab.IsEnabled = !busy;
        CloudSignInRadio.IsEnabled = !busy;
        CloudSignUpRadio.IsEnabled = !busy;
        CloudSignOutButton.IsEnabled = !busy;
        ForgotPasswordButton.IsEnabled = !busy;
        BrowseAdminKeyButton.IsEnabled = !busy;
        PrimaryButton.Content = primaryButtonText;
    }

    private void ShowInfo(string message)
    {
        ErrorText.Foreground = StatusOkBrush;
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void ShowError(string message)
    {
        ErrorText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38));
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void HideError()
    {
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private sealed record DeviceChoiceItem(string DeviceId, string DeviceName)
    {
        public string DisplayText => $"{DeviceName} ({DeviceId})";
    }
}
