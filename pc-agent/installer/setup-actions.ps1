[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('PreInstall', 'Install', 'Uninstall')]
    [string]$Action,

    [string]$DeviceName = $env:COMPUTERNAME,

    [string]$FirebaseKeyPath = '',

    [string]$InstallDir = 'C:\Program Files\KidGuard'
)

$ErrorActionPreference = 'Stop'
$ConfirmPreference = 'None'
$ProgressPreference = 'SilentlyContinue'

$DataDir = 'C:\ProgramData\KidGuard'
$LogsDir = Join-Path $DataDir 'logs'
$CacheDir = Join-Path $DataDir 'cache'
$InstallLogPath = Join-Path $LogsDir 'install.log'
$LocalConfigPath = Join-Path $DataDir 'local_config.json'
$TargetFirebaseKeyPath = Join-Path $DataDir 'firebase-admin.json'
$CloudSessionPath = Join-Path $DataDir 'cloud_session.dat'
$UnlockTokenPath = Join-Path $DataDir 'uninstall_unlock.token'
$ServiceName = 'KidGuardService'
$TaskName = 'KidGuardTrayStartup'

function Write-InstallLog {
    param([string]$Message)

    try {
        if (-not (Test-Path -LiteralPath $LogsDir)) {
            New-Item -ItemType Directory -Path $LogsDir -Force -Confirm:$false | Out-Null
        }

        $line = "[{0}] [{1}] {2}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Action, $Message
        $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
        $sw = New-Object System.IO.StreamWriter($InstallLogPath, $true, $utf8NoBom)
        try {
            $sw.WriteLine($line)
        }
        finally {
            $sw.Dispose()
        }
    }
    catch {
        # Khong lam gian doan qua trinh cai dat/go cai dat neu ghi log that bai
    }
}

function Invoke-PreInstall {
    Write-InstallLog 'Bat dau PreInstall: dung em KidGuardService va tat KidGuard.Tray...'

    $svc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
    if ($null -ne $svc) {
        if ($svc.Status -ne [System.ServiceProcess.ServiceControllerStatus]::Stopped) {
            try {
                Stop-Service -Name $ServiceName -Confirm:$false -ErrorAction SilentlyContinue
                $svc.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Stopped, [TimeSpan]::FromSeconds(10))
                Write-InstallLog "Da dung em dich vu $ServiceName."
            }
            catch {
                & sc.exe stop $ServiceName | Out-Null
                Start-Sleep -Seconds 2
                Write-InstallLog "Da gui lenh sc.exe stop $ServiceName."
            }
        }
        else {
            Write-InstallLog "Dich vu $ServiceName da o trang thai Stopped."
        }
    }

    # Gui tin hieu dong em cho KidGuard.Tray truoc khi dung taskkill /F
    $trayProcs = Get-Process -Name 'KidGuard.Tray' -ErrorAction SilentlyContinue
    if ($null -ne $trayProcs) {
        foreach ($tp in $trayProcs) {
            try {
                $null = $tp.CloseMainWindow()
            }
            catch { }
        }
        Start-Sleep -Milliseconds 1000
    }

    foreach ($procName in @('KidGuard.Tray', 'KidGuard.Service')) {
        $procs = Get-Process -Name $procName -ErrorAction SilentlyContinue
        if ($null -ne $procs) {
            $procs | Stop-Process -Force -Confirm:$false -ErrorAction SilentlyContinue
            Write-InstallLog "Da tat cuong buc tien trinh con sot: $procName."
        }
    }

    Start-Sleep -Milliseconds 1500
    Write-InstallLog 'Hoan tat PreInstall.'
}

function Invoke-Install {
    Write-InstallLog "Bat dau Install (InstallDir='$InstallDir', DeviceName='$DeviceName', FirebaseKeyPath='$FirebaseKeyPath')."

    New-Item -ItemType Directory -Path $DataDir -Force -Confirm:$false | Out-Null
    New-Item -ItemType Directory -Path $LogsDir -Force -Confirm:$false | Out-Null
    New-Item -ItemType Directory -Path $CacheDir -Force -Confirm:$false | Out-Null

    if (-not [string]::IsNullOrWhiteSpace($FirebaseKeyPath) -and (Test-Path -LiteralPath $FirebaseKeyPath)) {
        $srcFull = [System.IO.Path]::GetFullPath($FirebaseKeyPath)
        $dstFull = [System.IO.Path]::GetFullPath($TargetFirebaseKeyPath)
        if (-not [string]::Equals($srcFull, $dstFull, [System.StringComparison]::OrdinalIgnoreCase)) {
            Copy-Item -LiteralPath $srcFull -Destination $dstFull -Force -Confirm:$false
            Write-InstallLog "Da copy file khoa Firebase tu '$srcFull' sang '$dstFull'."
        }
        else {
            Write-InstallLog "File khoa Firebase da co san tai '$dstFull'; bo qua buoc copy."
        }
    }
    elseif (Test-Path -LiteralPath $TargetFirebaseKeyPath) {
        Write-InstallLog "Su dung file khoa Firebase da giai nen san tai '$TargetFirebaseKeyPath'."
    }
    else {
        Write-InstallLog 'Chế độ Cloud dùng chung (0 file JSON): không cần firebase-admin.json'
    }

    $resolvedDeviceName = if ([string]::IsNullOrWhiteSpace($DeviceName)) { $env:COMPUTERNAME } else { $DeviceName.Trim() }
    $existingConfig = $null
    if (Test-Path -LiteralPath $LocalConfigPath) {
        try {
            $existingConfig = Get-Content -LiteralPath $LocalConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
        }
        catch {
            $existingConfig = $null
        }
    }

    $deviceId = if ($null -ne $existingConfig -and -not [string]::IsNullOrWhiteSpace($existingConfig.DeviceId)) {
        $existingConfig.DeviceId
    }
    else {
        [Guid]::NewGuid().ToString()
    }

    $telegramToken = if ($null -ne $existingConfig -and $null -ne $existingConfig.TelegramBotToken) {
        [string]$existingConfig.TelegramBotToken
    }
    else {
        ''
    }

    $telegramChatId = if ($null -ne $existingConfig -and $null -ne $existingConfig.TelegramChatId) {
        [long]$existingConfig.TelegramChatId
    }
    else {
        [long]0
    }

    $isDeviceLinked = if ($null -ne $existingConfig -and $null -ne $existingConfig.PSObject.Properties['IsDeviceLinked'] -and $null -ne $existingConfig.IsDeviceLinked) {
        [bool]$existingConfig.IsDeviceLinked
    }
    else {
        $false
    }

    $linkedParentEmail = if ($null -ne $existingConfig -and $null -ne $existingConfig.PSObject.Properties['LinkedParentEmail'] -and $null -ne $existingConfig.LinkedParentEmail) {
        [string]$existingConfig.LinkedParentEmail
    }
    else {
        ''
    }

    $autoStartWithWindows = if ($null -ne $existingConfig -and $null -ne $existingConfig.PSObject.Properties['AutoStartWithWindows'] -and $null -ne $existingConfig.AutoStartWithWindows) {
        [bool]$existingConfig.AutoStartWithWindows
    }
    else {
        $true
    }

    $hasFirebaseKey = Test-Path -LiteralPath $TargetFirebaseKeyPath
    $connectionMode = if ($isDeviceLinked -and $null -ne $existingConfig -and $null -ne $existingConfig.PSObject.Properties['ConnectionMode'] -and -not [string]::IsNullOrWhiteSpace([string]$existingConfig.ConnectionMode)) {
        ([string]$existingConfig.ConnectionMode).Trim()
    }
    elseif ($hasFirebaseKey) {
        'self_hosted'
    }
    else {
        'cloud_shared'
    }

    $cloudFamilyUid = if ($null -ne $existingConfig -and $null -ne $existingConfig.PSObject.Properties['CloudFamilyUid'] -and -not [string]::IsNullOrWhiteSpace([string]$existingConfig.CloudFamilyUid)) {
        ([string]$existingConfig.CloudFamilyUid).Trim()
    }
    else {
        $null
    }

    $lastUpdateCheckUtc = if ($null -ne $existingConfig -and $null -ne $existingConfig.PSObject.Properties['LastUpdateCheckUtc'] -and $null -ne $existingConfig.LastUpdateCheckUtc) {
        $existingConfig.LastUpdateCheckUtc
    }
    else {
        $null
    }

    $configObj = [ordered]@{
        DeviceId               = $deviceId
        DeviceName             = $resolvedDeviceName
        FirebaseCredentialPath = $TargetFirebaseKeyPath
        TelegramBotToken       = $telegramToken
        TelegramChatId         = $telegramChatId
        IsDeviceLinked         = $isDeviceLinked
        LinkedParentEmail      = $linkedParentEmail
        AutoStartWithWindows   = $autoStartWithWindows
        ConnectionMode         = $connectionMode
        CloudFamilyUid         = $cloudFamilyUid
        LastUpdateCheckUtc     = $lastUpdateCheckUtc
    }

    $jsonText = $configObj | ConvertTo-Json -Depth 4
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($LocalConfigPath, $jsonText, $utf8NoBom)
    Write-InstallLog "Da ghi '$LocalConfigPath' (DeviceId=$deviceId, DeviceName=$resolvedDeviceName)."

    # Cap quyen NTFS tren C:\ProgramData\KidGuard\: SYSTEM/Administrators toan quyen (F); Users chi doc/chay + ghi log/stats (RX,W), khong duoc xoa
    & icacls.exe $DataDir /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)(RX,W)' | Out-Null
    Write-InstallLog "Da cau hinh quyen NTFS tren '$DataDir' (icacls exit=$LASTEXITCODE)."

    # Khoa cung tep firebase-admin.json: chi SYSTEM va Administrators duoc phep truy cap (loai bo hoan toan Users)
    if (Test-Path -LiteralPath $TargetFirebaseKeyPath) {
        & icacls.exe $TargetFirebaseKeyPath /inheritance:r /grant:r '*S-1-5-18:F' '*S-1-5-32-544:F' | Out-Null
        Write-InstallLog "Da khoa cung quyen truy cap chi danh cho SYSTEM & Administrators tren '$TargetFirebaseKeyPath' (icacls exit=$LASTEXITCODE)."
    }

    # Khoa cung tep bi mat DPAPI (cloud_session.dat, totp_secret.dat): CHI NT AUTHORITY\SYSTEM duoc phep truy cap
    $TotpSecretPath = Join-Path $DataDir 'totp_secret.dat'
    foreach ($secretDatPath in @($CloudSessionPath, $TotpSecretPath)) {
        if (Test-Path -LiteralPath $secretDatPath) {
            & icacls.exe $secretDatPath /inheritance:r /grant:r '*S-1-5-18:F' | Out-Null
            Write-InstallLog "Da khoa cung quyen SYSTEM-only tren '$secretDatPath' (icacls exit=$LASTEXITCODE)."
        }
    }

    # Xoa file token mo khoa cu (neu con sot) de bat che do bao ve ngay sau khi cai dat
    if (Test-Path -LiteralPath $UnlockTokenPath) {
        Remove-Item -LiteralPath $UnlockTokenPath -Force -Confirm:$false -ErrorAction SilentlyContinue
        Write-InstallLog "Da xoa file token mo khoa cu tai '$UnlockTokenPath'."
    }

    # Khoa quyen ghi/xoa cua nhom Users thuong (*S-1-5-32-545) doi voi thu muc cai dat C:\Program Files\KidGuard
    if (Test-Path -LiteralPath $InstallDir) {
        & icacls.exe $InstallDir /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)RX' | Out-Null
        Write-InstallLog "Da bao ve thu muc '$InstallDir' (chan Write/Delete cua Users, icacls exit=$LASTEXITCODE)."
    }

    $serviceExePath = Join-Path $InstallDir 'KidGuard.Service.exe'
    $trayExePath = Join-Path $InstallDir 'KidGuard.Tray.exe'
    $quotedServiceBin = "`"$serviceExePath`""

    $existingSvc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
    if ($null -eq $existingSvc) {
        & sc.exe create $ServiceName binPath= $quotedServiceBin start= auto DisplayName= "KidGuard DNS & Watchdog Service" | Out-Null
        Write-InstallLog "Da tao moi Windows Service '$ServiceName'."
    }
    else {
        & sc.exe config $ServiceName binPath= $quotedServiceBin start= auto DisplayName= "KidGuard DNS & Watchdog Service" | Out-Null
        Write-InstallLog "Da cap nhat Windows Service '$ServiceName'."
    }

    & sc.exe description $ServiceName "KidGuard local DNS filtering proxy, blocklist updater, and tray watchdog service." | Out-Null
    & sc.exe failure $ServiceName reset= 0 actions= restart/1000/restart/1000/restart/1000 | Out-Null
    & sc.exe failureflag $ServiceName 1 | Out-Null
    Set-Service -Name $ServiceName -StartupType Automatic -Confirm:$false -ErrorAction SilentlyContinue

    # Don sach Scheduled Task & Registry Run cu cua KidGuardTray (tu v3.2.0 Service tu khoi chay Tray qua CreateProcessAsUser, an khoi Startup Apps)
    try {
        Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue
    }
    catch {
        & schtasks.exe /delete /f /tn $TaskName 2>$null | Out-Null
    }
    foreach ($legacyRunPath in @(
        'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'
    )) {
        Remove-ItemProperty -LiteralPath $legacyRunPath -Name 'KidGuardTray' -Force -Confirm:$false -ErrorAction SilentlyContinue
    }
    Write-InstallLog "Da don sach cac khoa Startup Apps / Scheduled Task cu ('$TaskName', HKLM/HKCU Run)."

    # Dang ky Scheduled Task du phong quyen SYSTEM (KidGuardSystemWatchdog, chay --watchdog-check moi 2 phut)
    $watchdogTaskName = 'KidGuardSystemWatchdog'
    try {
        $wdAction = New-ScheduledTaskAction -Execute $serviceExePath -Argument '--watchdog-check' -WorkingDirectory $InstallDir
        $wdStartupTrigger = New-ScheduledTaskTrigger -AtStartup
        $wdRepeatTrigger = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 2)
        $wdPrincipal = New-ScheduledTaskPrincipal -UserId 'NT AUTHORITY\SYSTEM' -LogonType ServiceAccount -RunLevel Highest
        $wdSettings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -Hidden -ExecutionTimeLimit (New-TimeSpan -Minutes 1) -MultipleInstances IgnoreNew
        Register-ScheduledTask -TaskName $watchdogTaskName -Action $wdAction -Trigger @($wdStartupTrigger, $wdRepeatTrigger) -Principal $wdPrincipal -Settings $wdSettings -Force | Out-Null
        Write-InstallLog "Da dang ky Scheduled Task du phong '$watchdogTaskName' (SYSTEM, Highest, 2 phut)."
    }
    catch {
        Write-InstallLog "Canh bao dang ky ScheduledTask cmdlet: $($_.Exception.Message). Thu fallback schtasks.exe..."
        try {
            $trArg = '\"' + $serviceExePath + '\" --watchdog-check'
            $proc = Start-Process -FilePath 'schtasks.exe' -ArgumentList @('/create', '/f', '/tn', $watchdogTaskName, '/tr', $trArg, '/sc', 'minute', '/mo', '2', '/ru', 'NT AUTHORITY\SYSTEM', '/rl', 'HIGHEST') -WindowStyle Hidden -Wait -PassThru
            Write-InstallLog "Da dang ky Scheduled Task '$watchdogTaskName' bang schtasks.exe (exit=$($proc.ExitCode))."
        }
        catch {
            Write-InstallLog "Canh bao: khong the dang ky Scheduled Task '$watchdogTaskName': $($_.Exception.Message)"
        }
    }

    try {
        Start-Service -Name $ServiceName -Confirm:$false -ErrorAction SilentlyContinue
        $svcAfterStart = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
        if ($null -ne $svcAfterStart) {
            $svcAfterStart.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Running, [TimeSpan]::FromSeconds(10))
            $svcAfterStart.Refresh()
            Write-InstallLog "Trang thai dich vu '$ServiceName' sau khi khoi dong: $($svcAfterStart.Status)."
        }
    }
    catch {
        Write-InstallLog "CANH BAO: Cho dich vu '$ServiceName' chuyen sang Running vuot qua 10 giay: $($_.Exception.Message)"
    }

    # Chan che do Khach (Guest Mode) tren Chrome, Edge, Brave va Coc Coc de tranh vuot rao
    foreach ($browserPolicyPath in @(
        'HKLM:\SOFTWARE\Policies\Google\Chrome',
        'HKLM:\SOFTWARE\Policies\Microsoft\Edge',
        'HKLM:\SOFTWARE\Policies\BraveSoftware\Brave',
        'HKLM:\SOFTWARE\Policies\CocCoc\Browser'
    )) {
        try {
            if (-not (Test-Path -LiteralPath $browserPolicyPath)) {
                New-Item -Path $browserPolicyPath -Force -Confirm:$false | Out-Null
            }
            New-ItemProperty -LiteralPath $browserPolicyPath -Name 'BrowserGuestModeEnabled' -Value 0 -PropertyType DWord -Force -Confirm:$false | Out-Null
            Write-InstallLog "Da tat Guest Mode ($browserPolicyPath\BrowserGuestModeEnabled = 0)."
        }
        catch {
            Write-InstallLog "CANH BAO: Khong the ghi BrowserGuestModeEnabled tai '$browserPolicyPath': $($_.Exception.Message)"
        }
    }

    Write-InstallLog 'Hoan tat Install thanh cong (giu nguyen cau hinh mang/DNS cua he thong; KidGuard.Tray se duoc khoi chay ngay trong phien nguoi dung).'
}

function Invoke-Uninstall {
    Write-InstallLog 'Bat dau Uninstall: dung dich vu, khoi phuc DNS DHCP va xoa khoa DoH...'

    # 1. Dung va xoa Windows Service KidGuardService
    $svc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
    if ($null -ne $svc) {
        try {
            Stop-Service -Name $ServiceName -Force -Confirm:$false -ErrorAction SilentlyContinue
            $svc.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Stopped, [TimeSpan]::FromSeconds(10))
        }
        catch {
            & sc.exe stop $ServiceName | Out-Null
            Start-Sleep -Seconds 2
        }
        & sc.exe delete $ServiceName | Out-Null
        Write-InstallLog "Da dung va xoa dich vu '$ServiceName'."
    }

    # 2. Xoa Scheduled Task (KidGuardTrayStartup & KidGuardSystemWatchdog), Registry Run va tat tien trinh KidGuard
    foreach ($tn in @($TaskName, 'KidGuardSystemWatchdog')) {
        try {
            Unregister-ScheduledTask -TaskName $tn -Confirm:$false -ErrorAction SilentlyContinue
        }
        catch {
            & schtasks.exe /delete /f /tn $tn 2>$null | Out-Null
        }
    }
    Write-InstallLog "Da xoa Scheduled Task '$TaskName' va 'KidGuardSystemWatchdog'."

    foreach ($runRegPath in @(
        'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'
    )) {
        Remove-ItemProperty -LiteralPath $runRegPath -Name 'KidGuardTray' -Force -Confirm:$false -ErrorAction SilentlyContinue
    }
    Write-InstallLog "Da xoa cac khoa Registry Run 'KidGuardTray' (HKLM & HKCU)."

    foreach ($procName in @('KidGuard.Tray', 'KidGuard.Service')) {
        Get-Process -Name $procName -ErrorAction SilentlyContinue | Stop-Process -Force -Confirm:$false -ErrorAction SilentlyContinue
    }

    # 3. Fail-safe: Khoi phuc DNS ca IPv4 va IPv6 cua tat ca card mang ve DHCP
    try {
        Get-NetIPInterface -ErrorAction SilentlyContinue | ForEach-Object {
            Set-DnsClientServerAddress -InterfaceIndex $_.InterfaceIndex -ResetServerAddresses -Confirm:$false -ErrorAction SilentlyContinue
        }
        Get-NetAdapter -ErrorAction SilentlyContinue | ForEach-Object {
            & netsh.exe interface ip set dns name="$($_.Name)" source=dhcp | Out-Null
            & netsh.exe interface ipv6 set dnsservers name="$($_.Name)" source=dhcp | Out-Null
        }
        & ipconfig.exe /flushdns | Out-Null
        Write-InstallLog 'Da khoi phuc DNS IPv4 & IPv6 tat ca card mang ve DHCP.'
    }
    catch {
        Get-NetAdapter -ErrorAction SilentlyContinue | ForEach-Object {
            & netsh.exe interface ip set dns name="$($_.Name)" source=dhcp | Out-Null
            & netsh.exe interface ipv6 set dnsservers name="$($_.Name)" source=dhcp | Out-Null
        }
        Write-InstallLog 'Da khoi phuc DNS ve DHCP qua netsh.'
    }

    # 4. Xoa cac khoa Registry tat DoH, BuiltInDnsClientEnabled, chan An danh va chan Guest Mode cua Chrome, Edge, Brave, Coc Coc va Firefox
    foreach ($chromiumEntry in @(
        @{ Path = 'HKLM:\SOFTWARE\Policies\Google\Chrome'; Incognito = 'IncognitoModeAvailability' },
        @{ Path = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge'; Incognito = 'InPrivateModeAvailability' },
        @{ Path = 'HKLM:\SOFTWARE\Policies\BraveSoftware\Brave'; Incognito = 'IncognitoModeAvailability' },
        @{ Path = 'HKLM:\SOFTWARE\Policies\CocCoc\Browser'; Incognito = 'IncognitoModeAvailability' }
    )) {
        Remove-ItemProperty -Path $chromiumEntry.Path -Name 'DnsOverHttpsMode' -Force -Confirm:$false -ErrorAction SilentlyContinue
        Remove-ItemProperty -Path $chromiumEntry.Path -Name 'BuiltInDnsClientEnabled' -Force -Confirm:$false -ErrorAction SilentlyContinue
        Remove-ItemProperty -Path $chromiumEntry.Path -Name $chromiumEntry.Incognito -Force -Confirm:$false -ErrorAction SilentlyContinue
        Remove-ItemProperty -Path $chromiumEntry.Path -Name 'BrowserGuestModeEnabled' -Force -Confirm:$false -ErrorAction SilentlyContinue
    }

    Remove-Item -Path 'HKLM:\SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS' -Recurse -Force -Confirm:$false -ErrorAction SilentlyContinue
    Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Policies\Mozilla\Firefox' -Name 'DisablePrivateBrowsing' -Force -Confirm:$false -ErrorAction SilentlyContinue

    # Chi xoa distribution\policies.json cua Firefox neu co marker .kidguard_managed (tranh xoa policy doanh nghiep)
    foreach ($ffDir in @(
        'C:\Program Files\Mozilla Firefox',
        'C:\Program Files (x86)\Mozilla Firefox'
    )) {
        $distDir = Join-Path $ffDir 'distribution'
        $markerFile = Join-Path $distDir '.kidguard_managed'
        $policiesFile = Join-Path $distDir 'policies.json'
        if (Test-Path -LiteralPath $markerFile) {
            if (Test-Path -LiteralPath $policiesFile) {
                Remove-Item -LiteralPath $policiesFile -Force -Confirm:$false -ErrorAction SilentlyContinue
            }
            Remove-Item -LiteralPath $markerFile -Force -Confirm:$false -ErrorAction SilentlyContinue
            if ((Test-Path -LiteralPath $distDir) -and -not (Get-ChildItem -LiteralPath $distDir -Force -ErrorAction SilentlyContinue)) {
                Remove-Item -LiteralPath $distDir -Force -Confirm:$false -ErrorAction SilentlyContinue
            }
            Write-InstallLog "Da don dep Firefox distribution\policies.json do KidGuard quan ly tai '$distDir'."
        }
    }

    if (Test-Path -LiteralPath $UnlockTokenPath) {
        Remove-Item -LiteralPath $UnlockTokenPath -Force -Confirm:$false -ErrorAction SilentlyContinue
    }
    Write-InstallLog 'Da xoa cac khoa Registry DoH/BuiltInDns/Incognito/GuestMode (5 trinh duyet) va token mo khoa. Hoan tat Uninstall.'
}

try {
    switch ($Action) {
        'PreInstall' { Invoke-PreInstall }
        'Install'    { Invoke-Install }
        'Uninstall'  { Invoke-Uninstall }
    }
}
catch {
    Write-InstallLog "LOI NGHIEM TRONG: $($_.Exception.ToString())"
    throw
}
