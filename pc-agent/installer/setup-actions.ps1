[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('PreInstall', 'Install', 'Uninstall', 'VerifyBackup', 'RestoreBackup', 'PostUpgradeVerify')]
    [string]$Action,

    [string]$DeviceName = $env:COMPUTERNAME,

    [string]$FirebaseKeyPath = '',

    [string]$InstallDir = 'C:\Program Files\KidGuard',

    [string]$DataDir = 'C:\ProgramData\KidGuard',

    [string]$BackupRoot = '',

    [string]$BackupDir = '',

    [string]$TargetVersion = '3.3.0',

    [string]$SourceVersion = '',

    [switch]$SkipServiceAndProcessControl
)

$ErrorActionPreference = 'Stop'
$ConfirmPreference = 'None'
$ProgressPreference = 'SilentlyContinue'

if ([string]::IsNullOrWhiteSpace($BackupRoot)) {
    $BackupRoot = Join-Path $env:ProgramData 'KidGuard_Backups'
}
$LogsDir = Join-Path $DataDir 'logs'
$CacheDir = Join-Path $DataDir 'cache'
$InstallLogPath = Join-Path $LogsDir 'install.log'
$LocalConfigPath = Join-Path $DataDir 'local_config.json'
$TargetFirebaseKeyPath = Join-Path $DataDir 'firebase-admin.json'
$CloudSessionPath = Join-Path $DataDir 'cloud_session.dat'
$UnlockTokenPath = Join-Path $DataDir 'uninstall_unlock.token'
$ServiceName = 'KidGuardService'
$TaskName = 'KidGuardTrayStartup'
$DataSchemaVersion = 2

$ExcludedSecretFilePatterns = @(
    'firebase-admin.json',
    '*firebase-adminsdk*.json',
    'cloud_session.dat',
    'totp_secret.dat',
    'uninstall_unlock.token',
    '*.tmp',
    '*.lock'
)

$ProtectedDataFileNames = @(
    'local_config.json',
    'daily_stats.json',
    'daily_stats.json.bak',
    'kidstudy_rewards.json',
    'approved_files.json',
    'config_cache.json',
    'runtime_state.json',
    'offline_queue_service.json',
    'offline_queue_tray.json'
)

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

function Invoke-CheckedIcacls {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments,
        [Parameter(Mandatory = $true)]
        [string]$Context
    )

    $output = & icacls.exe @Arguments 2>&1
    $exitCode = $LASTEXITCODE
    if ($exitCode -ne 0) {
        $detail = ($output | ForEach-Object { "$_" }) -join ' | '
        Write-InstallLog "LOI icacls ($Context, exit=$exitCode): $detail"
        throw "icacls failed ($Context, exit=$exitCode): $detail"
    }
    Write-InstallLog "icacls OK ($Context, exit=0)."
}

function Test-IsExcludedSecretOrTempFile {
    param([string]$FileName)

    foreach ($pat in $ExcludedSecretFilePatterns) {
        if ($FileName -like $pat) {
            return $true
        }
    }
    return $false
}

function Get-InstalledSourceVersion {
    if (-not [string]::IsNullOrWhiteSpace($SourceVersion)) {
        return $SourceVersion.Trim()
    }

    foreach ($exeName in @('KidGuard.Service.exe', 'KidGuard.Tray.exe')) {
        $candidate = Join-Path $InstallDir $exeName
        try {
            if (Test-Path -LiteralPath $candidate) {
                $vi = (Get-Item -LiteralPath $candidate).VersionInfo
                if (-not [string]::IsNullOrWhiteSpace($vi.ProductVersion)) {
                    return $vi.ProductVersion.Trim()
                }
                if (-not [string]::IsNullOrWhiteSpace($vi.FileVersion)) {
                    return $vi.FileVersion.Trim()
                }
            }
        }
        catch {
            # Ignore unreadable binary metadata; fallback below
        }
    }
    return 'unknown'
}

function Get-BackupSourceFileList {
    param([string]$RootDataDir)

    $results = New-Object System.Collections.Generic.List[object]
    $seenRel = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

    # 1. Explicit durable data files + any additional non-secret *.json files at root of DataDir
    foreach ($fileName in $ProtectedDataFileNames) {
        if (Test-IsExcludedSecretOrTempFile -FileName $fileName) { continue }
        $fullPath = Join-Path $RootDataDir $fileName
        if ([System.IO.File]::Exists($fullPath)) {
            $fi = New-Object System.IO.FileInfo($fullPath)
            if ($seenRel.Add($fileName)) {
                $results.Add([pscustomobject]@{
                    RelativePath = $fileName
                    FullPath     = $fi.FullName
                    SizeBytes    = [int64]$fi.Length
                })
            }
        }
    }

    # Enumerate root directory strictly (no SilentlyContinue: permission errors MUST fail!)
    $rootEntries = [System.IO.Directory]::GetFiles($RootDataDir, '*', [System.IO.SearchOption]::TopDirectoryOnly)
    foreach ($entryPath in $rootEntries) {
        $name = [System.IO.Path]::GetFileName($entryPath)
        if (Test-IsExcludedSecretOrTempFile -FileName $name) { continue }
        if ($name -like '*.json' -or $name -like '*.json.bak') {
            if ($seenRel.Add($name)) {
                $fi = New-Object System.IO.FileInfo($entryPath)
                $results.Add([pscustomobject]@{
                    RelativePath = $name
                    FullPath     = $fi.FullName
                    SizeBytes    = [int64]$fi.Length
                })
            }
        }
    }

    # 2. Recursive durable subdirectories: history/ and quarantine/ (strict enumeration, zero SilentlyContinue)
    foreach ($subName in @('history', 'quarantine')) {
        $subPath = Join-Path $RootDataDir $subName
        if ([System.IO.Directory]::Exists($subPath)) {
            $subFiles = [System.IO.Directory]::GetFiles($subPath, '*', [System.IO.SearchOption]::AllDirectories)
            foreach ($sf in $subFiles) {
                $leaf = [System.IO.Path]::GetFileName($sf)
                if (Test-IsExcludedSecretOrTempFile -FileName $leaf) { continue }
                $rel = $sf.Substring($RootDataDir.Length).TrimStart('\', '/')
                if ($seenRel.Add($rel)) {
                    $fi = New-Object System.IO.FileInfo($sf)
                    $results.Add([pscustomobject]@{
                        RelativePath = $rel
                        FullPath     = $fi.FullName
                        SizeBytes    = [int64]$fi.Length
                    })
                }
            }
        }
    }

    return @($results | Sort-Object RelativePath)
}

function Test-VerifiedBackupDirectory {
    param(
        [Parameter(Mandatory = $true)]
        [string]$TargetBackupDir
    )

    if (-not [System.IO.Directory]::Exists($TargetBackupDir)) {
        throw "Thu muc sao luu khong ton tai: $TargetBackupDir"
    }

    $manifestPath = Join-Path $TargetBackupDir 'backup_manifest.json'
    if (-not [System.IO.File]::Exists($manifestPath)) {
        throw "Thieu tep backup_manifest.json trong '$TargetBackupDir' (khong dung backup chua hoan tat)."
    }

    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($null -eq $manifest -or $manifest.completed -ne $true) {
        throw "Ban sao luu '$TargetBackupDir' chua danh dau completed=true."
    }

    $declaredFiles = @($manifest.files)
    if ([int]$manifest.totalFiles -ne $declaredFiles.Count) {
        throw "Tong so tep trong manifest khong khop ($($manifest.totalFiles) vs $($declaredFiles.Count))."
    }

    foreach ($entry in $declaredFiles) {
        $rel = [string]$entry.relativePath
        $fullPath = Join-Path $TargetBackupDir $rel
        if (-not [System.IO.File]::Exists($fullPath)) {
            throw "Thieu tep trong ban sao luu: $rel"
        }
        $fi = New-Object System.IO.FileInfo($fullPath)
        if ([int64]$fi.Length -ne [int64]$entry.sizeBytes) {
            throw "Kich thuoc tep khong khop cho '$rel' ($($fi.Length) vs $($entry.sizeBytes))."
        }
        $actualHash = (Get-FileHash -LiteralPath $fullPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne ([string]$entry.sha256).ToLowerInvariant()) {
            throw "SHA-256 khong khop cho '$rel' (expected=$($entry.sha256), actual=$actualHash)."
        }
    }

    return $manifest
}

function Invoke-CreateVerifiedPreUpgradeBackup {
    param(
        [bool]$HasExistingInstallation
    )

    # Phan biet ro cai moi hoan toan vs nang cap vs thu muc du lieu bi loi truy cap!
    $dataDirExists = $false
    try {
        $dataDirExists = [System.IO.Directory]::Exists($DataDir)
        if ($dataDirExists) {
            # Verify readable access explicitly — access denied MUST NOT be treated as clean install!
            $null = [System.IO.Directory]::GetFileSystemEntries($DataDir)
        }
    }
    catch {
        throw "Khong the truy cap thu muc du lieu '$DataDir' (KHONG coi la cai moi): $($_.Exception.Message)"
    }

    if (-not $dataDirExists -and -not $HasExistingInstallation) {
        Write-InstallLog 'Phat hien cai dat moi hoan toan (chua co thu muc du lieu va chua co cai dat cu); khong can sao luu truoc nang cap.'
        return $null
    }

    if (-not $dataDirExists -and $HasExistingInstallation) {
        throw "Phat hien cai dat KidGuard cu nhung thu muc du lieu '$DataDir' khong ton tai hoac khong truy cap duoc."
    }

    $sourceFiles = Get-BackupSourceFileList -RootDataDir $DataDir
    if ($sourceFiles.Count -eq 0 -and -not $HasExistingInstallation) {
        Write-InstallLog "Thu muc '$DataDir' chua co tep du lieu ben vung nao (cai dat moi)."
        return $null
    }
    if ($sourceFiles.Count -eq 0 -and $HasExistingInstallation) {
        Write-InstallLog "Canh bao: co cai dat cu nhung chua co tep du lieu nao trong '$DataDir'; van tao manifest xac minh."
    }

    if (-not [System.IO.Directory]::Exists($BackupRoot)) {
        New-Item -ItemType Directory -Path $BackupRoot -Force -Confirm:$false | Out-Null
    }

    $stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMdd_HHmmss_fff')
    $targetBackupDir = Join-Path $BackupRoot "pre_upgrade_$stamp"
    $suffix = 1
    while ([System.IO.Directory]::Exists($targetBackupDir)) {
        $targetBackupDir = Join-Path $BackupRoot ("pre_upgrade_{0}_{1}" -f $stamp, $suffix)
        $suffix++
    }
    New-Item -ItemType Directory -Path $targetBackupDir -Force -Confirm:$false | Out-Null

    # Apply strict NTFS ACL on BackupRoot & targetBackupDir (SYSTEM + Administrators ONLY; no Standard User access!)
    if (-not $SkipServiceAndProcessControl) {
        Invoke-CheckedIcacls -Arguments @($BackupRoot, '/inheritance:r', '/grant:r', '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F') -Context "BackupRoot ACL ($BackupRoot)"
        Invoke-CheckedIcacls -Arguments @($targetBackupDir, '/inheritance:r', '/grant:r', '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F') -Context "BackupDir ACL ($targetBackupDir)"
    }

    $manifestEntries = New-Object System.Collections.Generic.List[object]
    $shaLines = New-Object System.Collections.Generic.List[string]
    $sourceRelSet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

    foreach ($sf in $sourceFiles) {
        $null = $sourceRelSet.Add($sf.RelativePath)
        $dstPath = Join-Path $targetBackupDir $sf.RelativePath
        $dstParent = [System.IO.Path]::GetDirectoryName($dstPath)
        if (-not [System.IO.Directory]::Exists($dstParent)) {
            New-Item -ItemType Directory -Path $dstParent -Force -Confirm:$false | Out-Null
        }

        [System.IO.File]::Copy($sf.FullPath, $dstPath, $true)
        $dstInfo = New-Object System.IO.FileInfo($dstPath)
        if ($dstInfo.Length -ne $sf.SizeBytes) {
            throw "Kich thuoc tep dich khong khop nguon cho '$($sf.RelativePath)' ($($dstInfo.Length) vs $($sf.SizeBytes))."
        }

        $srcHash = (Get-FileHash -LiteralPath $sf.FullPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $dstHash = (Get-FileHash -LiteralPath $dstPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($srcHash -ne $dstHash) {
            throw "SHA-256 khong khop cho '$($sf.RelativePath)' (src=$srcHash, dst=$dstHash)."
        }

        $manifestEntries.Add([ordered]@{
            relativePath = $sf.RelativePath
            sizeBytes    = $sf.SizeBytes
            sha256       = $dstHash
        })
        $shaLines.Add("$dstHash  $($sf.RelativePath)")
    }

    # Verify 100% parity between source list and actual copied files in targetBackupDir
    $copiedFiles = [System.IO.Directory]::GetFiles($targetBackupDir, '*', [System.IO.SearchOption]::AllDirectories)
    if ($copiedFiles.Count -ne $sourceFiles.Count) {
        throw "So luong tep sao luu khong khop nguon (source=$($sourceFiles.Count), dest=$($copiedFiles.Count))."
    }
    foreach ($cf in $copiedFiles) {
        $rel = $cf.Substring($targetBackupDir.Length).TrimStart('\', '/')
        if (-not $sourceRelSet.Contains($rel)) {
            throw "Phat hien tep la trong thu muc sao luu: $rel"
        }
    }

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $shaPath = Join-Path $targetBackupDir 'SHA256SUMS.txt'
    [System.IO.File]::WriteAllLines($shaPath, $shaLines, $utf8NoBom)

    $manifestObj = [ordered]@{
        sourceVersion = (Get-InstalledSourceVersion)
        targetVersion = $TargetVersion
        backupUtc     = (Get-Date).ToUniversalTime().ToString('o')
        schemaVersion = $DataSchemaVersion
        totalFiles    = $manifestEntries.Count
        files         = $manifestEntries
        completed     = $true
    }
    $manifestPath = Join-Path $targetBackupDir 'backup_manifest.json'
    [System.IO.File]::WriteAllText($manifestPath, ($manifestObj | ConvertTo-Json -Depth 6), $utf8NoBom)

    # Final independent read-back verification of the completed manifest + every SHA-256
    $null = Test-VerifiedBackupDirectory -TargetBackupDir $targetBackupDir

    # Mark files ReadOnly as an extra belt-and-suspenders guard on top of NTFS ACL
    foreach ($cf in $copiedFiles) {
        Set-ItemProperty -LiteralPath $cf -Name IsReadOnly -Value $true -ErrorAction SilentlyContinue
    }
    Set-ItemProperty -LiteralPath $shaPath -Name IsReadOnly -Value $true -ErrorAction SilentlyContinue
    Set-ItemProperty -LiteralPath $manifestPath -Name IsReadOnly -Value $true -ErrorAction SilentlyContinue

    Write-InstallLog "Da tao va xac minh 100% ban sao luu truoc nang cap tai '$targetBackupDir' ($($manifestEntries.Count) tep, sourceVersion=$($manifestObj.sourceVersion) -> $TargetVersion)."
    return $targetBackupDir
}

function Restore-PreviousRuntimeState {
    param(
        [bool]$WasServiceRunning,
        [bool]$WasTrayRunning,
        [string]$TrayExePath
    )

    if ($SkipServiceAndProcessControl) { return }

    if ($WasServiceRunning) {
        try {
            Start-Service -Name $ServiceName -Confirm:$false -ErrorAction Stop
            Write-InstallLog "Da khoi phuc trang thai Running cho dich vu '$ServiceName' sau khi huy nang cap."
        }
        catch {
            Write-InstallLog "CANH BAO: Khong the khoi dong lai '$ServiceName' sau khi huy nang cap: $($_.Exception.Message)"
        }
    }

    if ($WasTrayRunning -and -not [string]::IsNullOrWhiteSpace($TrayExePath) -and (Test-Path -LiteralPath $TrayExePath)) {
        try {
            $runningTray = Get-Process -Name 'KidGuard.Tray' -ErrorAction SilentlyContinue
            if ($null -eq $runningTray) {
                Start-Process -FilePath $TrayExePath -WorkingDirectory ([System.IO.Path]::GetDirectoryName($TrayExePath)) | Out-Null
                Write-InstallLog "Da khoi dong lai KidGuard.Tray sau khi huy nang cap."
            }
        }
        catch {
            Write-InstallLog "CANH BAO: Khong the khoi dong lai KidGuard.Tray sau khi huy nang cap: $($_.Exception.Message)"
        }
    }
}

function Invoke-PreInstall {
    Write-InstallLog 'Bat dau PreInstall: ghi nhan trang thai, xa du lieu Tray, tao va xac minh sao luu truoc nang cap...'

    $wasServiceRunning = $false
    $wasTrayRunning = $false
    $hasExistingInstall = $false
    $trayExePath = Join-Path $InstallDir 'KidGuard.Tray.exe'

    if (-not $SkipServiceAndProcessControl) {
        $svc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
        if ($null -ne $svc) {
            $hasExistingInstall = $true
            $wasServiceRunning = ($svc.Status -eq [System.ServiceProcess.ServiceControllerStatus]::Running)
        }
        if (Test-Path -LiteralPath (Join-Path $InstallDir 'KidGuard.Service.exe')) {
            $hasExistingInstall = $true
        }

        $trayProcs = Get-Process -Name 'KidGuard.Tray' -ErrorAction SilentlyContinue
        if ($null -ne $trayProcs) {
            $wasTrayRunning = $true
            try {
                $firstPath = ($trayProcs | Select-Object -First 1).MainModule.FileName
                if (-not [string]::IsNullOrWhiteSpace($firstPath)) { $trayExePath = $firstPath }
            }
            catch { }
        }
    }
    elseif (Test-Path -LiteralPath $LocalConfigPath) {
        $hasExistingInstall = $true
    }

    try {
        # 1. Xa du lieu KidGuard.Tray TRUOC KHI dung KidGuardService de IPC Tray->Service ghi xuong dia thanh cong!
        if (-not $SkipServiceAndProcessControl -and $wasTrayRunning) {
            $ackEvent = $null
            $flushEvent = $null
            try {
                $ackEvent = New-Object System.Threading.EventWaitHandle($false, [System.Threading.EventResetMode]::ManualReset, 'Global\KidGuardTray_GracefulFlushAck')
                $flushEvent = [System.Threading.EventWaitHandle]::OpenExisting('Global\KidGuardTray_GracefulFlush')
                $null = $flushEvent.Set()
                Write-InstallLog 'Da gui tin hieu Global\KidGuardTray_GracefulFlush khi Service van dang chay...'
                $acked = $ackEvent.WaitOne(5000)
                Write-InstallLog "Ket qua cho KidGuard.Tray flush lich su: acked=$acked."
            }
            catch {
                Write-InstallLog "Khong mo duoc Global\KidGuardTray_GracefulFlush (co the la ban cu <= 3.2.7): $($_.Exception.Message)"
            }
            finally {
                if ($null -ne $flushEvent) { $flushEvent.Dispose() }
                if ($null -ne $ackEvent) { $ackEvent.Dispose() }
            }

            foreach ($tp in (Get-Process -Name 'KidGuard.Tray' -ErrorAction SilentlyContinue)) {
                try { $null = $tp.CloseMainWindow() } catch { }
            }
            Start-Sleep -Milliseconds 1200
        }

        # 2. Dung em KidGuardService va cac tien trinh de tranh ghi dong thoi khi chup sao luu
        if (-not $SkipServiceAndProcessControl) {
            $svc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
            if ($null -ne $svc -and $svc.Status -ne [System.ServiceProcess.ServiceControllerStatus]::Stopped) {
                try {
                    Stop-Service -Name $ServiceName -Confirm:$false -ErrorAction Stop
                    $svc.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Stopped, [TimeSpan]::FromSeconds(10))
                    Write-InstallLog "Da dung em dich vu $ServiceName."
                }
                catch {
                    & sc.exe stop $ServiceName | Out-Null
                    Start-Sleep -Seconds 2
                    Write-InstallLog "Da gui lenh sc.exe stop $ServiceName."
                }
            }

            foreach ($procName in @('KidGuard.Tray', 'KidGuard.Service')) {
                $procs = Get-Process -Name $procName -ErrorAction SilentlyContinue
                if ($null -ne $procs) {
                    $procs | Stop-Process -Force -Confirm:$false -ErrorAction SilentlyContinue
                    Write-InstallLog "Da tat tien trinh con sot truoc khi sao luu: $procName."
                }
            }
            Start-Sleep -Milliseconds 1000
        }

        # 3. Tao va xac minh 100% ban sao luu truoc nang cap
        $null = Invoke-CreateVerifiedPreUpgradeBackup -HasExistingInstallation $hasExistingInstall
        Write-InstallLog 'Hoan tat PreInstall an toan.'
    }
    catch {
        Write-InstallLog "LOI NGHIEM TRONG PreInstall: $($_.Exception.Message). Khoi phuc trang thai cu va huy cap nhat!"
        Restore-PreviousRuntimeState -WasServiceRunning $wasServiceRunning -WasTrayRunning $wasTrayRunning -TrayExePath $trayExePath
        exit 10
    }
}

function Invoke-RestoreFromVerifiedBackup {
    param(
        [Parameter(Mandatory = $true)]
        [string]$SourceBackupDir
    )

    $manifest = Test-VerifiedBackupDirectory -TargetBackupDir $SourceBackupDir
    if (-not [System.IO.Directory]::Exists($DataDir)) {
        New-Item -ItemType Directory -Path $DataDir -Force -Confirm:$false | Out-Null
    }

    $restoredCount = 0
    foreach ($entry in @($manifest.files)) {
        $rel = [string]$entry.relativePath
        $srcFile = Join-Path $SourceBackupDir $rel
        $dstFile = Join-Path $DataDir $rel
        $dstParent = [System.IO.Path]::GetDirectoryName($dstFile)
        if (-not [System.IO.Directory]::Exists($dstParent)) {
            New-Item -ItemType Directory -Path $dstParent -Force -Confirm:$false | Out-Null
        }
        if ([System.IO.File]::Exists($dstFile)) {
            Set-ItemProperty -LiteralPath $dstFile -Name IsReadOnly -Value $false -ErrorAction SilentlyContinue
        }
        [System.IO.File]::Copy($srcFile, $dstFile, $true)
        Set-ItemProperty -LiteralPath $dstFile -Name IsReadOnly -Value $false -ErrorAction SilentlyContinue
        $actualHash = (Get-FileHash -LiteralPath $dstFile -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne ([string]$entry.sha256).ToLowerInvariant()) {
            throw "SHA-256 sau khi phuc hoi khong khop cho '$rel'."
        }
        $restoredCount++
    }

    Write-InstallLog "Da phuc hoi va xac minh thanh cong $restoredCount tep tu '$SourceBackupDir'."
}

function Invoke-PostUpgradeVerify {
    Write-InstallLog 'Bat dau xac minh sau nang cap (PostUpgradeVerify)...'

    if (-not [System.IO.File]::Exists($LocalConfigPath)) {
        throw "PostUpgradeVerify that bai: thieu '$LocalConfigPath'."
    }
    $cfg = Get-Content -LiteralPath $LocalConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($null -eq $cfg -or [string]::IsNullOrWhiteSpace([string]$cfg.DeviceId)) {
        throw "PostUpgradeVerify that bai: DeviceId trong '$LocalConfigPath' khong hop le."
    }

    # Doi chieu DeviceId voi ban sao luu gan nhat da hoan tat (neu co)
    if ([System.IO.Directory]::Exists($BackupRoot)) {
        $latestBk = Get-ChildItem -LiteralPath $BackupRoot -Directory -Filter 'pre_upgrade_*' -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1
        if ($null -ne $latestBk) {
            try {
                $null = Test-VerifiedBackupDirectory -TargetBackupDir $latestBk.FullName
                $bkCfgPath = Join-Path $latestBk.FullName 'local_config.json'
                if ([System.IO.File]::Exists($bkCfgPath)) {
                    $bkCfg = Get-Content -LiteralPath $bkCfgPath -Raw -Encoding UTF8 | ConvertFrom-Json
                    if ($null -ne $bkCfg -and -not [string]::IsNullOrWhiteSpace([string]$bkCfg.DeviceId)) {
                        if ($bkCfg.DeviceId -ne $cfg.DeviceId) {
                            throw "PostUpgradeVerify PHAT HIEN SAI LECH DeviceId! Truoc=$($bkCfg.DeviceId), Sau=$($cfg.DeviceId)."
                        }
                    }
                }
            }
            catch {
                if ($_.Exception.Message -like 'PostUpgradeVerify*') { throw }
                Write-InstallLog "Bo qua doi chieu backup cu khong hop le ($($latestBk.Name)): $($_.Exception.Message)"
            }
        }
    }

    $historyDir = Join-Path $DataDir 'history'
    $dayCount = 0
    if ([System.IO.Directory]::Exists($historyDir)) {
        $dayFiles = [System.IO.Directory]::GetFiles($historyDir, '????-??-??.json', [System.IO.SearchOption]::AllDirectories)
        $dayCount = $dayFiles.Count
        foreach ($df in $dayFiles) {
            $null = Get-Content -LiteralPath $df -Raw -Encoding UTF8 | ConvertFrom-Json
        }
    }

    foreach ($optJson in @('kidstudy_rewards.json', 'approved_files.json', 'daily_stats.json')) {
        $p = Join-Path $DataDir $optJson
        if ([System.IO.File]::Exists($p)) {
            $null = Get-Content -LiteralPath $p -Raw -Encoding UTF8 | ConvertFrom-Json
        }
    }

    # Kiem tra kha nang doc/ghi tren thu muc du lieu
    $probePath = Join-Path $DataDir ('.verify_probe_' + [Guid]::NewGuid().ToString('N') + '.tmp')
    [System.IO.File]::WriteAllText($probePath, 'ok')
    $probeRead = [System.IO.File]::ReadAllText($probePath)
    [System.IO.File]::Delete($probePath)
    if ($probeRead -ne 'ok') {
        throw 'PostUpgradeVerify that bai: kiem tra doc/ghi tren DataDir khong khop.'
    }

    $svcStatus = 'SkippedInTest'
    if (-not $SkipServiceAndProcessControl) {
        $svc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
        $svcStatus = if ($null -ne $svc) { "$($svc.Status)" } else { 'Missing' }
    }

    Write-InstallLog "PostUpgradeVerify OK: DeviceId=$($cfg.DeviceId), Mode=$($cfg.ConnectionMode), DurableDays=$dayCount, Service=$svcStatus."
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

    # P0-03: Detect accurately whether this is an upgrade vs a genuinely clean first-time install.
    $dataDirAccessible = $true
    try {
        if ([System.IO.Directory]::Exists($DataDir)) {
            $null = [System.IO.Directory]::GetFileSystemEntries($DataDir)
        }
    }
    catch {
        $dataDirAccessible = $false
        Write-InstallLog "LOI NGHIEM TRONG: Khong the truy cap '$DataDir': $($_.Exception.Message). Dung an toan (KHONG tao DeviceId moi)."
        exit 11
    }

    $hasLocalConfig = [System.IO.File]::Exists($LocalConfigPath)
    $hasStatsOrHistory = [System.IO.File]::Exists((Join-Path $DataDir 'daily_stats.json')) -or
        [System.IO.File]::Exists((Join-Path $DataDir 'daily_stats.json.bak')) -or
        ([System.IO.Directory]::Exists((Join-Path $DataDir 'history')) -and
         [System.IO.Directory]::GetFiles((Join-Path $DataDir 'history'), '*', [System.IO.SearchOption]::AllDirectories).Count -gt 0)
    $hasVerifiedBackupDir = $false
    if ([System.IO.Directory]::Exists($BackupRoot)) {
        $hasVerifiedBackupDir = (@(Get-ChildItem -LiteralPath $BackupRoot -Directory -Filter 'pre_upgrade_*' -ErrorAction SilentlyContinue).Count -gt 0)
    }
    $hasExistingBinary = $false
    if (-not $SkipServiceAndProcessControl) {
        $svcCheck = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
        $hasExistingBinary = ($null -ne $svcCheck) -or [System.IO.File]::Exists((Join-Path $InstallDir 'KidGuard.Service.exe'))
    }
    $isUpgrade = $hasLocalConfig -or $hasStatsOrHistory -or $hasVerifiedBackupDir -or $hasExistingBinary

    function Test-IsValidConfigSchema {
        param($Candidate)
        if ($null -eq $Candidate) { return $false }
        if (-not ($Candidate -is [pscustomobject])) { return $false }
        $prop = $Candidate.PSObject.Properties['DeviceId']
        if ($null -eq $prop -or $null -eq $prop.Value) { return $false }
        if (-not ($prop.Value -is [string])) { return $false }
        $val = ([string]$prop.Value).Trim()
        if ([string]::IsNullOrWhiteSpace($val)) { return $false }
        return $true
    }

    $existingConfig = $null
    $configNeedsRecovery = $false
    if ($hasLocalConfig) {
        try {
            $parsed = Get-Content -LiteralPath $LocalConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
            if (Test-IsValidConfigSchema -Candidate $parsed) {
                $existingConfig = $parsed
            }
            else {
                $configNeedsRecovery = $true
                Write-InstallLog 'CANH BAO: local_config.json hop le JSON nhung thieu/rong/sai schema DeviceId; chuyen sang khoi phuc tu backup da xac minh.'
            }
        }
        catch {
            $configNeedsRecovery = $true
            Write-InstallLog "CANH BAO: local_config.json bi hong JSON: $($_.Exception.Message); chuyen sang khoi phuc tu backup da xac minh."
        }
    }
    elseif ($isUpgrade) {
        $configNeedsRecovery = $true
        Write-InstallLog 'CANH BAO: Phat hien nang cap nhung thieu local_config.json; chuyen sang khoi phuc tu backup da xac minh (KHONG tao DeviceId moi).'
    }

    if ($configNeedsRecovery) {
        $recovered = $false
        if ([System.IO.Directory]::Exists($BackupRoot)) {
            $latestBackups = Get-ChildItem -LiteralPath $BackupRoot -Directory -Filter 'pre_upgrade_*' -ErrorAction SilentlyContinue | Sort-Object Name -Descending
            foreach ($bk in $latestBackups) {
                try {
                    $null = Test-VerifiedBackupDirectory -TargetBackupDir $bk.FullName
                    $bkCfg = Join-Path $bk.FullName 'local_config.json'
                    if ([System.IO.File]::Exists($bkCfg)) {
                        $candidate = Get-Content -LiteralPath $bkCfg -Raw -Encoding UTF8 | ConvertFrom-Json
                        if (Test-IsValidConfigSchema -Candidate $candidate) {
                            $existingConfig = $candidate
                            $recovered = $true
                            Write-InstallLog "Da khoi phuc thanh cong local_config.json tu ban sao luu da xac minh '$bkCfg' (DeviceId=$($candidate.DeviceId))."
                            break
                        }
                    }
                }
                catch {
                    Write-InstallLog "Bo qua ban sao luu chua hoan tat hoac sai SHA-256 '$($bk.FullName)': $($_.Exception.Message)"
                }
            }
        }
        if (-not $recovered) {
            Write-InstallLog 'LOI NGHIEM TRONG (P0-03): Khong the phuc hoi DeviceId hop le tu backup da xac minh khi nang cap. Dung an toan (KHONG sinh DeviceId moi)!'
            exit 11
        }
    }

    $deviceId = if ($null -ne $existingConfig -and (Test-IsValidConfigSchema -Candidate $existingConfig)) {
        ([string]$existingConfig.DeviceId).Trim()
    }
    elseif (-not $isUpgrade) {
        $newGuid = [Guid]::NewGuid().ToString()
        Write-InstallLog "Cai dat moi hoan toan: tao DeviceId moi ($newGuid)."
        $newGuid
    }
    else {
        Write-InstallLog 'LOI NGHIEM TRONG (P0-03): Tu choi sinh DeviceId moi trong qua trinh nang cap.'
        exit 11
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

    # P1 Security Hardening: Khoa quyen NTFS chat che tren C:\ProgramData\KidGuard\
    # - Root DataDir & history/ & daily_stats.json*: SYSTEM + Administrators (F), Standard Users CHI DOC (RX)!
    # - KidGuard.Service (SYSTEM) ghi lich su thong qua Named Pipe IPC da xac thuc; Standard User KHONG the xoa/sua lich su!
    # - Chi thu muc logs/ cho phep Users ghi bo sung (RX,W) khong co quyen xoa.
    # - Thu muc KidGuard_Backups: CHI SYSTEM + Administrators (F), Standard Users khong duoc truy cap.
    $HistoryDir = Join-Path $DataDir 'history'
    New-Item -ItemType Directory -Path $HistoryDir -Force -Confirm:$false | Out-Null
    New-Item -ItemType Directory -Path $LogsDir -Force -Confirm:$false | Out-Null
    if (-not (Test-Path -LiteralPath $BackupRoot)) {
        New-Item -ItemType Directory -Path $BackupRoot -Force -Confirm:$false | Out-Null
    }

    if (-not $SkipServiceAndProcessControl) {
        Invoke-CheckedIcacls -Arguments @($DataDir, '/inheritance:r', '/grant:r', '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F', '*S-1-5-32-545:(OI)(CI)RX') -Context "DataDir RX ($DataDir)"
        Invoke-CheckedIcacls -Arguments @($HistoryDir, '/inheritance:r', '/grant:r', '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F', '*S-1-5-32-545:(OI)(CI)RX') -Context "HistoryDir RX ($HistoryDir)"
        Invoke-CheckedIcacls -Arguments @($LogsDir, '/inheritance:r', '/grant:r', '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F', '*S-1-5-32-545:(OI)(CI)(RX,W)') -Context "LogsDir RX,W ($LogsDir)"
        Invoke-CheckedIcacls -Arguments @($BackupRoot, '/inheritance:r', '/grant:r', '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F') -Context "BackupRoot SYSTEM+Admin ($BackupRoot)"

        foreach ($statsFile in @((Join-Path $DataDir 'daily_stats.json'), (Join-Path $DataDir 'daily_stats.json.bak'), (Join-Path $DataDir 'daily_stats.json.tmp'))) {
            if (Test-Path -LiteralPath $statsFile) {
                Invoke-CheckedIcacls -Arguments @($statsFile, '/inheritance:r', '/grant:r', '*S-1-5-18:F', '*S-1-5-32-544:F', '*S-1-5-32-545:RX') -Context "StatsFile RX ($statsFile)"
            }
        }

        # Khoa cung tep firebase-admin.json: chi SYSTEM va Administrators duoc phep truy cap (loai bo hoan toan Users)
        if (Test-Path -LiteralPath $TargetFirebaseKeyPath) {
            Invoke-CheckedIcacls -Arguments @($TargetFirebaseKeyPath, '/inheritance:r', '/grant:r', '*S-1-5-18:F', '*S-1-5-32-544:F') -Context "FirebaseAdminKey ($TargetFirebaseKeyPath)"
        }

        # Khoa cung tep bi mat DPAPI (cloud_session.dat, totp_secret.dat): CHI NT AUTHORITY\SYSTEM duoc phep truy cap
        $TotpSecretPath = Join-Path $DataDir 'totp_secret.dat'
        foreach ($secretDatPath in @($CloudSessionPath, $TotpSecretPath)) {
            if (Test-Path -LiteralPath $secretDatPath) {
                Invoke-CheckedIcacls -Arguments @($secretDatPath, '/inheritance:r', '/grant:r', '*S-1-5-18:F') -Context "SecretDat SYSTEM-only ($secretDatPath)"
            }
        }

        # Khoa quyen ghi/xoa cua nhom Users thuong (*S-1-5-32-545) doi voi thu muc cai dat C:\Program Files\KidGuard
        if (Test-Path -LiteralPath $InstallDir) {
            Invoke-CheckedIcacls -Arguments @($InstallDir, '/inheritance:r', '/grant:r', '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F', '*S-1-5-32-545:(OI)(CI)RX') -Context "InstallDir RX ($InstallDir)"
        }
    }

    # Xoa file token mo khoa cu (neu con sot) de bat che do bao ve ngay sau khi cai dat
    if (Test-Path -LiteralPath $UnlockTokenPath) {
        Remove-Item -LiteralPath $UnlockTokenPath -Force -Confirm:$false -ErrorAction SilentlyContinue
        Write-InstallLog "Da xoa file token mo khoa cu tai '$UnlockTokenPath'."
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

    Invoke-PostUpgradeVerify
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
        'PreInstall'        { Invoke-PreInstall }
        'Install'           { Invoke-Install }
        'Uninstall'         { Invoke-Uninstall }
        'VerifyBackup'      {
            if ([string]::IsNullOrWhiteSpace($BackupDir)) { throw 'Missing -BackupDir for VerifyBackup.' }
            $null = Test-VerifiedBackupDirectory -TargetBackupDir $BackupDir
            Write-Output "BACKUP_VERIFIED=OK"
        }
        'RestoreBackup'     {
            if ([string]::IsNullOrWhiteSpace($BackupDir)) { throw 'Missing -BackupDir for RestoreBackup.' }
            Invoke-RestoreFromVerifiedBackup -SourceBackupDir $BackupDir
            Write-Output "BACKUP_RESTORED=OK"
        }
        'PostUpgradeVerify' {
            Invoke-PostUpgradeVerify
            Write-Output "POST_UPGRADE_VERIFY=OK"
        }
    }
}
catch {
    Write-InstallLog "LOI NGHIEM TRONG: $($_.Exception.ToString())"
    throw
}
