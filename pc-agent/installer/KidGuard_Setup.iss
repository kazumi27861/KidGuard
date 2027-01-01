; Kịch bản đóng gói KidGuard Một Chạm & Im Lặng bằng Inno Setup 6 (UTF-8 with BOM)

#ifdef PUBLIC_BUILD
  #define HasEmbeddedKey 0
#elif FileExists("embedded\firebase-admin.json")
  #define HasEmbeddedKey 1
#else
  #define HasEmbeddedKey 0
#endif

[Setup]
AppId={{8C9E5A3B-4E12-4F7D-9B21-6A5E0F3C1D84}
AppName=KidGuard
AppVersion=3.3.0
AppPublisher=KidGuard
DefaultDirName={autopf}\KidGuard
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableReadyMemo=yes
DisableFinishedPage=yes
SetupLogging=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\..\releases\PC
#ifdef PUBLIC_BUILD
OutputBaseFilename=KidGuard_Setup_Public_v3.3.0
#else
OutputBaseFilename=KidGuard_Setup_v3.3.0
#endif
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=no
WizardStyle=modern
UninstallDisplayName=KidGuard
UninstallDisplayIcon={app}\KidGuard.Tray.exe
SetupIconFile=..\KidGuard.Tray\Assets\app_icon.ico

[Languages]
Name: "default"; MessagesFile: "compiler:Default.isl"

[Messages]
SetupWindowTitle=Cài đặt %1
UninstallAppTitle=Gỡ cài đặt %1
UninstallAppFullTitle=Gỡ cài đặt %1
ButtonNext=Tiếp tục >
ButtonBack=< Quay lại
ButtonInstall=Cài đặt
ButtonFinish=Hoàn tất
ButtonCancel=Hủy bỏ
ButtonBrowse=Chọn tệp...
WelcomeLabel1=Chào mừng đến với trình cài đặt KidGuard
WelcomeLabel2=Trình hướng dẫn này sẽ tự động cài đặt hệ thống bảo vệ máy tính KidGuard lên máy tính của bạn.
ReadyLabel1=Đã sẵn sàng cài đặt KidGuard
ReadyLabel2a=Nhấn Cài đặt để tự động thiết lập dịch vụ bảo vệ, khóa quyền thư mục và cấu hình mạng cho máy tính.
InstallingLabel=Đang cài đặt và cấu hình KidGuard...
FinishedHeadingLabel=Hoàn tất cài đặt KidGuard
FinishedLabelNoIcons=KidGuard đã được cài đặt thành công và đang bảo vệ máy tính của bạn.
FinishedLabel=KidGuard đã được cài đặt thành công và đang bảo vệ máy tính của bạn.

[Files]
Source: "..\publish\KidGuard.Service.exe"; DestDir: "{app}"; Flags: ignoreversion restartreplace
Source: "..\publish\KidGuard.Tray.exe"; DestDir: "{app}"; Flags: ignoreversion restartreplace
Source: "setup-actions.ps1"; DestDir: "{app}"; Flags: ignoreversion
#if HasEmbeddedKey
Source: "embedded\firebase-admin.json"; DestDir: "{commonappdata}\KidGuard"; DestName: "firebase-admin.json"; Flags: ignoreversion onlyifdoesntexist
#endif

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\setup-actions.ps1"" -Action Install -DeviceName ""{code:GetDeviceName}"" -FirebaseKeyPath ""{code:GetFirebaseKeyPath}"" -InstallDir ""{app}"""; StatusMsg: "Đang cấu hình dịch vụ, bảo mật thư mục và DNS KidGuard..."; Flags: runhidden waituntilterminated; Check: CheckInstallNotAborted
Filename: "{app}\KidGuard.Tray.exe"; StatusMsg: "Đang khởi động KidGuard..."; Flags: nowait runasoriginaluser; Check: CheckInstallNotAborted

[UninstallRun]
Filename: "schtasks.exe"; Parameters: "/Delete /TN ""KidGuardSystemWatchdog"" /F"; RunOnceId: "KidGuardDeleteSystemWatchdog"; Flags: runhidden waituntilterminated
Filename: "powershell.exe"; Parameters: "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\setup-actions.ps1"" -Action Uninstall -InstallDir ""{app}"""; RunOnceId: "KidGuardUninstallCleanup"; Flags: runhidden waituntilterminated

[Code]
procedure GetSystemTimeAsFileTime(var lpSystemTimeAsFileTime: TFileTime);
  external 'GetSystemTimeAsFileTime@kernel32.dll stdcall';

var
  ConfigPage: TWizardPage;
  DeviceNameEdit: TNewEdit;
  FirebaseKeyEdit: TNewEdit;
  BrowseKeyButton: TNewButton;
  AutoSkipConfigPage: Boolean;
  InstallAborted: Boolean;

procedure BrowseKeyButtonClick(Sender: TObject);
var
  SelectedFile: string;
begin
  SelectedFile := FirebaseKeyEdit.Text;
  if GetOpenFileName('Chọn tệp khóa firebase-admin.json', SelectedFile, '', 'Tệp JSON (*.json)|*.json|Tất cả tệp (*.*)|*.*', 'json') then
  begin
    FirebaseKeyEdit.Text := SelectedFile;
  end;
end;

function IsFileTimeNewer(const CandidateTime, CurrentBestTime: TFileTime): Boolean;
begin
  Result := (CandidateTime.dwHighDateTime > CurrentBestTime.dwHighDateTime) or
    ((CandidateTime.dwHighDateTime = CurrentBestTime.dwHighDateTime) and
     (CandidateTime.dwLowDateTime > CurrentBestTime.dwLowDateTime));
end;

function FindKeyInDirectory(const DirPath: string): string;
var
  CleanDir: string;
  ExactPath: string;
  FindRec: TFindRec;
  BestPath: string;
  BestTime: TFileTime;
  HasBest: Boolean;
begin
  Result := '';
  if Trim(DirPath) = '' then
    Exit;

  CleanDir := AddBackslash(DirPath);
  if not DirExists(CleanDir) then
    Exit;

  ExactPath := CleanDir + 'firebase-admin.json';
  if FileExists(ExactPath) then
  begin
    Result := ExactPath;
    Exit;
  end;

  BestPath := '';
  HasBest := False;
  if FindFirst(CleanDir + '*firebase-adminsdk*.json', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) = 0 then
        begin
          if (not HasBest) or IsFileTimeNewer(FindRec.LastWriteTime, BestTime) then
          begin
            BestPath := CleanDir + FindRec.Name;
            BestTime := FindRec.LastWriteTime;
            HasBest := True;
          end;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;

  Result := BestPath;
end;

function DetectRuntimeFirebaseKeyPath(): string;
var
#ifndef PUBLIC_BUILD
  UserProfileDir: string;
#endif
  Candidate: string;
begin
  Result := '';

  { 0. Khi cai dat im lang (OTA /VERYSILENT), uu tien tuyet doi khoa hien co tai C:\ProgramData\KidGuard\ }
  if WizardSilent then
  begin
    Candidate := FindKeyInDirectory(ExpandConstant('{commonappdata}\KidGuard'));
    if Candidate <> '' then
    begin
      Result := Candidate;
      Exit;
    end;
  end;

  { 1. Cùng thư mục với KidGuard_Setup.exe / KidGuard_Setup_Public.exe }
  Candidate := FindKeyInDirectory(ExpandConstant('{src}'));
  if Candidate <> '' then
  begin
    Result := Candidate;
    Exit;
  end;

  { 2. C:\ProgramData\KidGuard\ }
  Candidate := FindKeyInDirectory(ExpandConstant('{commonappdata}\KidGuard'));
  if Candidate <> '' then
  begin
    Result := Candidate;
    Exit;
  end;

#ifndef PUBLIC_BUILD
  { 3. Thư mục Downloads của user hiện tại }
  UserProfileDir := GetEnv('USERPROFILE');
  if UserProfileDir <> '' then
  begin
    Candidate := FindKeyInDirectory(AddBackslash(UserProfileDir) + 'Downloads');
    if Candidate <> '' then
    begin
      Result := Candidate;
      Exit;
    end;
  end;

  { 4. Thư mục Desktop của user hiện tại }
  Candidate := FindKeyInDirectory(ExpandConstant('{userdesktop}'));
  if Candidate <> '' then
  begin
    Result := Candidate;
    Exit;
  end;
#endif
end;

procedure InitializeWizard();
var
  DeviceLabel: TNewStaticText;
  KeyLabel: TNewStaticText;
  HintLabel: TNewStaticText;
  InitialDeviceName: string;
#if !HasEmbeddedKey
  DetectedKey: string;
#endif
  TopPos: Integer;
begin
  InitialDeviceName := Trim(ExpandConstant('{param:DEVICENAME|{computername}}'));
  if InitialDeviceName = '' then
    InitialDeviceName := ExpandConstant('{computername}');

  ConfigPage := CreateCustomPage(
    wpWelcome,
    'Cấu hình thiết bị KidGuard',
    'Nhập tên máy tính hiển thị cho phụ huynh và chọn tệp khóa kết nối Firebase.'
  );

  TopPos := ScaleY(8);

  DeviceLabel := TNewStaticText.Create(ConfigPage);
  DeviceLabel.Parent := ConfigPage.Surface;
  DeviceLabel.Left := 0;
  DeviceLabel.Top := TopPos;
  DeviceLabel.Caption := 'Tên máy tính hiển thị trên App điện thoại:';

  TopPos := DeviceLabel.Top + DeviceLabel.Height + ScaleY(6);

  DeviceNameEdit := TNewEdit.Create(ConfigPage);
  DeviceNameEdit.Parent := ConfigPage.Surface;
  DeviceNameEdit.Left := 0;
  DeviceNameEdit.Top := TopPos;
  DeviceNameEdit.Width := ConfigPage.SurfaceWidth;
  DeviceNameEdit.Text := InitialDeviceName;

  TopPos := DeviceNameEdit.Top + DeviceNameEdit.Height + ScaleY(18);

  KeyLabel := TNewStaticText.Create(ConfigPage);
  KeyLabel.Parent := ConfigPage.Surface;
  KeyLabel.Left := 0;
  KeyLabel.Top := TopPos;
  KeyLabel.Caption := 'Đường dẫn file khóa firebase-admin.json:';

  TopPos := KeyLabel.Top + KeyLabel.Height + ScaleY(6);

  BrowseKeyButton := TNewButton.Create(ConfigPage);
  BrowseKeyButton.Parent := ConfigPage.Surface;
  BrowseKeyButton.Width := ScaleX(100);
  BrowseKeyButton.Height := ScaleY(24);
  BrowseKeyButton.Left := ConfigPage.SurfaceWidth - BrowseKeyButton.Width;
  BrowseKeyButton.Top := TopPos;
  BrowseKeyButton.Caption := 'Chọn tệp...';
  BrowseKeyButton.OnClick := @BrowseKeyButtonClick;

  FirebaseKeyEdit := TNewEdit.Create(ConfigPage);
  FirebaseKeyEdit.Parent := ConfigPage.Surface;
  FirebaseKeyEdit.Left := 0;
  FirebaseKeyEdit.Top := TopPos;
  FirebaseKeyEdit.Width := ConfigPage.SurfaceWidth - BrowseKeyButton.Width - ScaleX(8);

#if HasEmbeddedKey
  FirebaseKeyEdit.Text := ExpandConstant('{commonappdata}\KidGuard\firebase-admin.json');
  AutoSkipConfigPage := True;
  Log('Da nhung san khoa Firebase trong bo cai; bo qua trang cau hinh.');
#else
#ifdef PUBLIC_BUILD
  DetectedKey := DetectRuntimeFirebaseKeyPath();
  FirebaseKeyEdit.Text := DetectedKey;
  AutoSkipConfigPage := True;
  if DetectedKey <> '' then
    Log('PUBLIC_BUILD: Tu dong tim thay firebase-admin.json tai: ' + DetectedKey)
  else
    Log('PUBLIC_BUILD: Che do Cloud dung chung (0 file JSON) — cho phep cai dat 1 cham khong can firebase-admin.json.');
#else
  if WizardSilent and FileExists(ExpandConstant('{commonappdata}\KidGuard\firebase-admin.json')) then
  begin
    DetectedKey := ExpandConstant('{commonappdata}\KidGuard\firebase-admin.json');
    FirebaseKeyEdit.Text := DetectedKey;
    AutoSkipConfigPage := True;
    Log('WizardSilent: Giu nguyen tep khoa Firebase hien co tai: ' + DetectedKey);
  end
  else
  begin
    DetectedKey := DetectRuntimeFirebaseKeyPath();
    FirebaseKeyEdit.Text := DetectedKey;
    AutoSkipConfigPage := (DetectedKey <> '') and FileExists(DetectedKey);
    if AutoSkipConfigPage then
      Log('Tu dong tim thay khoa Firebase tai: ' + DetectedKey)
    else
      Log('Khong tu dong tim thay khoa Firebase tren may.');
  end;
#endif
#endif

  TopPos := FirebaseKeyEdit.Top + FirebaseKeyEdit.Height + ScaleY(14);

  HintLabel := TNewStaticText.Create(ConfigPage);
  HintLabel.Parent := ConfigPage.Surface;
  HintLabel.Left := 0;
  HintLabel.Top := TopPos;
  HintLabel.Width := ConfigPage.SurfaceWidth;
  HintLabel.WordWrap := True;
  HintLabel.Caption := 'Lưu ý: Tệp firebase-admin.json sẽ được sao chép an toàn vào C:\ProgramData\KidGuard\ và chỉ cho phép SYSTEM cùng Administrators truy cập.';

  Log('InitializeWizard: DeviceName=' + InitialDeviceName + ', WizardSilent=' + IntToStr(Integer(WizardSilent)));
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if PageID = ConfigPage.ID then
  begin
    Result := AutoSkipConfigPage or WizardSilent;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  TrimmedDevice: string;
  TrimmedKeyPath: string;
begin
  Result := True;

  if CurPageID = ConfigPage.ID then
  begin
    TrimmedDevice := Trim(DeviceNameEdit.Text);
    TrimmedKeyPath := Trim(FirebaseKeyEdit.Text);

    if TrimmedDevice = '' then
    begin
      if WizardSilent then
      begin
        Log('WizardSilent: DeviceName trong, tu dong dung ten may mac dinh.');
        DeviceNameEdit.Text := ExpandConstant('{computername}');
      end
      else
      begin
        MsgBox('Vui lòng nhập tên máy tính hiển thị trên App điện thoại.', mbError, MB_OK);
        WizardForm.ActiveControl := DeviceNameEdit;
        Result := False;
        Exit;
      end;
    end;

#ifndef PUBLIC_BUILD
    if (TrimmedKeyPath = '') or (not FileExists(TrimmedKeyPath)) then
    begin
      if WizardSilent then
      begin
        Log('WizardSilent: Khong tim thay file khoa Firebase tai "' + TrimmedKeyPath + '". Tiep tuc cai dat o che do du phong.');
      end
      else
      begin
        MsgBox('Không tìm thấy tệp khóa firebase-admin.json. Vui lòng chọn đúng tệp trước khi tiếp tục.', mbError, MB_OK);
        WizardForm.ActiveControl := FirebaseKeyEdit;
        Result := False;
        Exit;
      end;
    end;
#else
    if (TrimmedKeyPath <> '') and (not FileExists(TrimmedKeyPath)) then
    begin
      MsgBox('Không tìm thấy tệp khóa firebase-admin.json tại đường dẫn đã chọn. Vui lòng chọn tệp hợp lệ hoặc để trống để dùng chế độ Cloud.', mbError, MB_OK);
      WizardForm.ActiveControl := FirebaseKeyEdit;
      Result := False;
      Exit;
    end;
#endif
  end;
end;

function CheckInstallNotAborted(): Boolean;
begin
  Result := not InstallAborted;
end;

function PrepareToInstall(var NeedsRestart: Boolean): string;
var
  ExecOk: Boolean;
  ExecOkText: string;
  ResultCode: Integer;
  ScriptPath: string;
  PreInstallArgs: string;
begin
  Result := '';
  InstallAborted := False;

  // Run best-effort PreInstall (flush Tray history, stop service, create verified backup).
  // Do NOT hard-abort upgrades if backup verification fails, so both Public and Internal
  // users can always upgrade smoothly; existing data files in ProgramData are never overwritten.
  try
    ExtractTemporaryFile('setup-actions.ps1');
    ScriptPath := ExpandConstant('{tmp}\setup-actions.ps1');
    PreInstallArgs :=
      '-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File "' +
      ScriptPath + '" -Action PreInstall -InstallDir "' +
      ExpandConstant('{app}') + '" -TargetVersion "3.3.0"';
    ResultCode := -1;
    ExecOk := Exec('powershell.exe', PreInstallArgs, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    if ExecOk then ExecOkText := 'True' else ExecOkText := 'False';
    Log('PrepareToInstall PreInstall ExecOk=' + ExecOkText + ', ResultCode=' + IntToStr(ResultCode));
    if (not ExecOk) or (ResultCode <> 0) then
    begin
      Log('PrepareToInstall WARNING: PreInstall returned non-zero (ExecOk=' + ExecOkText + ', ResultCode=' + IntToStr(ResultCode) + '). Continuing upgrade with fallback process stop.');
      Exec('sc.exe', 'stop KidGuardService', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
      Exec('taskkill.exe', '/F /IM KidGuard.Tray.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
      Exec('taskkill.exe', '/F /IM KidGuard.Service.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    end;
  except
    Log('PrepareToInstall WARNING (exception): ' + GetExceptionMessage + '. Continuing upgrade with fallback process stop.');
    Exec('sc.exe', 'stop KidGuardService', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Exec('taskkill.exe', '/F /IM KidGuard.Tray.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Exec('taskkill.exe', '/F /IM KidGuard.Service.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ExecOk: Boolean;
  ExecOkText: string;
  ResultCode: Integer;
  VerifyArgs: string;
begin
  if (CurStep = ssDone) and (not InstallAborted) then
  begin
    VerifyArgs :=
      '-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File "' +
      ExpandConstant('{app}\setup-actions.ps1') + '" -Action PostUpgradeVerify -InstallDir "' +
      ExpandConstant('{app}') + '" -TargetVersion "3.3.0"';
    ResultCode := -1;
    ExecOk := Exec('powershell.exe', VerifyArgs, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    if ExecOk then ExecOkText := 'True' else ExecOkText := 'False';
    Log('CurStepChanged(ssDone) PostUpgradeVerify ExecOk=' + ExecOkText + ', ResultCode=' + IntToStr(ResultCode));
    if (not ExecOk) or (ResultCode <> 0) then
    begin
      InstallAborted := True;
      if not WizardSilent then
      begin
        MsgBox('Cài đặt đã chép tệp nhưng bước xác minh dữ liệu sau nâng cấp (PostUpgradeVerify) chưa đạt. Vui lòng kiểm tra C:\ProgramData\KidGuard\logs\install.log. Bản sao lưu đã được giữ nguyên tại C:\ProgramData\KidGuard_Backups.', mbError, MB_OK);
      end;
    end;
  end;
end;

function GetDeviceName(Param: string): string;
begin
  Result := Trim(DeviceNameEdit.Text);
  if Result = '' then
    Result := Trim(ExpandConstant('{param:DEVICENAME|{computername}}'));
  if Result = '' then
    Result := ExpandConstant('{computername}');
end;

function GetFirebaseKeyPath(Param: string): string;
begin
  Result := Trim(FirebaseKeyEdit.Text);
end;

function FileTimeToInt64(const FT: TFileTime): Int64;
begin
  Result := (Int64(FT.dwHighDateTime) shl 32) + Int64(FT.dwLowDateTime);
end;

function IsUninstallTokenValid(): Boolean;
var
  TokenPath: string;
  Lines: TArrayOfString;
  FindRec: TFindRec;
  NowTime: TFileTime;
  ElapsedTicks: Int64;
  ElapsedSeconds: Int64;
begin
  Result := False;
  TokenPath := ExpandConstant('{commonappdata}\KidGuard\uninstall_unlock.token');
  if not FileExists(TokenPath) then
    Exit;

  if not LoadStringsFromFile(TokenPath, Lines) then
    Exit;

  if GetArrayLength(Lines) < 3 then
    Exit;

  if Length(Trim(Lines[2])) <> 64 then
    Exit;

  if not FindFirst(TokenPath, FindRec) then
    Exit;

  try
    GetSystemTimeAsFileTime(NowTime);
    ElapsedTicks := FileTimeToInt64(NowTime) - FileTimeToInt64(FindRec.LastWriteTime);
    ElapsedSeconds := ElapsedTicks div 10000000;
    if (ElapsedSeconds >= -60) and (ElapsedSeconds <= 900) then
      Result := True;
  finally
    FindClose(FindRec);
  end;
end;

function InitializeUninstall(): Boolean;
begin
  if IsUninstallTokenValid() then
  begin
    Result := True;
    Exit;
  end;

  Log('InitializeUninstall: Blocked uninstall because uninstall_unlock.token is missing or expired.');
  if not UninstallSilent then
  begin
    MsgBox('KidGuard đang được bật chế độ bảo vệ! Vui lòng nhấp chuột phải vào biểu tượng KidGuard dưới khay hệ thống, chọn ''Mở khóa bảo vệ'' và nhập mã PIN phụ huynh trước khi gỡ cài đặt.', mbError, MB_OK);
  end;
  Result := False;
end;

procedure DeinitializeUninstall();
var
  TokenPath: string;
begin
  TokenPath := ExpandConstant('{commonappdata}\KidGuard\uninstall_unlock.token');
  if FileExists(TokenPath) then
    DeleteFile(TokenPath);
end;
