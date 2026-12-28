<#
.SYNOPSIS
    Real-device Android ADB performance & upgrade benchmark script for KidGuard Parent (v3.2.7 RC).

.DESCRIPTION
    Measures real hardware metrics on a connected Android device (e.g., Samsung Galaxy S23 Ultra SM-S918U1,
    Android 17, or low-end test phone) via ADB without fabricating any numbers:
      - 10x Cold startup (am force-stop + am start -W TotalTime)
      - 10x Warm startup (KEYCODE_HOME + am start -W TotalTime)
      - PSS RAM on Home tab (dumpsys meminfo)
      - PSS RAM after 50 tab switches across the 3 bottom tabs (Trang chủ / Quy định / Cài đặt)
      - Idle CPU usage (top / dumpsys cpuinfo)
      - Optional upgrade install verification (adb install -r) and APK versionCode/SHA256 inspection
      - Structured Markdown report appended/written to docs/V327_DEVICE_TEST_RESULTS.md or custom OutputPath.

.EXAMPLE
    .\scripts\benchmark-android-device.ps1 -ApkPath ".\releases\v3.2.7-rc\KidGuard-Parent-Public-v3.2.7-arm64.apk"

.EXAMPLE
    .\scripts\benchmark-android-device.ps1 -Serial "R5CW1234567" -StartupRuns 10 -TabSwitches 50
#>
[CmdletBinding()]
param(
    [string]$PackageName = "com.kidguard.parent",
    [string]$MainActivity = "com.kidguard.parent/.MainActivity",
    [string]$Serial = "",
    [string]$ApkPath = "",
    [int]$StartupRuns = 10,
    [int]$TabSwitches = 50,
    [string]$OutputReport = ""
)

$ErrorActionPreference = "Stop"

$adbExe = Get-Command adb -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
if (-not $adbExe) {
    $sdkAdb = Join-Path $env:LOCALAPPDATA "Android\Sdk\platform-tools\adb.exe"
    if (Test-Path $sdkAdb) {
        $adbExe = $sdkAdb
    }
}
if (-not $adbExe) {
    Write-Error "Không tìm thấy 'adb.exe'. Hãy cài Android Platform-Tools hoặc kiểm tra %LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe."
    exit 1
}

function Invoke-Adb {
    param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Args)
    $fullArgs = @()
    if (-not [string]::IsNullOrWhiteSpace($Serial)) {
        $fullArgs += @("-s", $Serial)
    }
    $fullArgs += $Args
    $out = & $adbExe @fullArgs 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "adb $($fullArgs -join ' ') failed (exit $LASTEXITCODE): $out"
    }
    return ($out -join "`n")
}

function Get-Median {
    param([double[]]$Values)
    if (-not $Values -or $Values.Count -eq 0) { return 0 }
    $sorted = $Values | Sort-Object
    $mid = [int][math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2 -eq 1) {
        return [math]::Round($sorted[$mid], 1)
    }
    return [math]::Round(($sorted[$mid - 1] + $sorted[$mid]) / 2.0, 1)
}

function Get-TotalPssMb {
    param([string]$Pkg)
    $meminfo = Invoke-Adb "shell" "dumpsys" "meminfo" $Pkg
    $match = [regex]::Match($meminfo, "TOTAL PSS:\s+(\d+)|TOTAL\s+(\d+)\s+\d+")
    if ($match.Success) {
        $kb = if ($match.Groups[1].Success) { [double]$match.Groups[1].Value } else { [double]$match.Groups[2].Value }
        return [math]::Round($kb / 1024.0, 2)
    }
    return $null
}

# 1. Verify connected device
$devicesRaw = (& $adbExe devices) -join "`n"
$onlineDevices = [regex]::Matches($devicesRaw, "(?m)^([^\s]+)\s+device$") | ForEach-Object { $_.Groups[1].Value }
if ($onlineDevices.Count -eq 0) {
    Write-Error "Chưa có thiết bị Android nào kết nối qua ADB. Hãy cắm cáp USB, bật USB Debugging và chấp nhận RSA prompt trên điện thoại."
    exit 1
}

if ([string]::IsNullOrWhiteSpace($Serial)) {
    $Serial = $onlineDevices[0]
}

$model = (Invoke-Adb "shell" "getprop" "ro.product.model").Trim()
$brand = (Invoke-Adb "shell" "getprop" "ro.product.brand").Trim()
$androidVer = (Invoke-Adb "shell" "getprop" "ro.build.version.release").Trim()
$sdkVer = (Invoke-Adb "shell" "getprop" "ro.build.version.sdk").Trim()
$abis = (Invoke-Adb "shell" "getprop" "ro.product.cpu.abilist").Trim()

Write-Host "=== Thiết bị kết nối: $brand $model | Android $androidVer (SDK $sdkVer) | ABIs: $abis ===" -ForegroundColor Cyan

# 2. Optional upgrade install test (adb install -r)
if (-not [string]::IsNullOrWhiteSpace($ApkPath)) {
    if (-not (Test-Path $ApkPath)) {
        throw "Không tìm thấy APK: $ApkPath"
    }
    $apkFile = Get-Item $ApkPath
    $apkSha256 = (Get-FileHash $apkFile.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host "Đang cài đặt nâng cấp giữ dữ liệu (-r): $($apkFile.Name) ($([math]::Round($apkFile.Length / 1MB, 2)) MB, SHA256=$apkSha256)..."
    $installOut = Invoke-Adb "install" "-r" $apkFile.FullName
    Write-Host $installOut
}

$pkgDump = Invoke-Adb "shell" "dumpsys" "package" $PackageName
$verNameMatch = [regex]::Match($pkgDump, "versionName=([^\s]+)")
$verCodeMatch = [regex]::Match($pkgDump, "versionCode=(\d+)")
$installedVersionName = if ($verNameMatch.Success) { $verNameMatch.Groups[1].Value } else { "unknown" }
$installedVersionCode = if ($verCodeMatch.Success) { $verCodeMatch.Groups[1].Value } else { "unknown" }
Write-Host "Phiên bản đang cài: versionName=$installedVersionName | versionCode=$installedVersionCode" -ForegroundColor Green

# 3. Measure Cold Startup (N runs)
Write-Host "`n--- Đo Cold Startup ($StartupRuns lần) ---"
$coldTimes = @()
for ($i = 1; $i -le $StartupRuns; $i++) {
    Invoke-Adb "shell" "am" "force-stop" $PackageName | Out-Null
    Start-Sleep -Milliseconds 900
    $startOut = Invoke-Adb "shell" "am" "start" "-W" "-n" $MainActivity
    $m = [regex]::Match($startOut, "TotalTime:\s*(\d+)")
    if ($m.Success) {
        $ms = [double]$m.Groups[1].Value
        $coldTimes += $ms
        Write-Host ("  Cold #{0:D2}: {1} ms" -f $i, $ms)
    }
}

# 4. Measure Warm Startup (N runs)
Write-Host "`n--- Đo Warm Startup ($StartupRuns lần) ---"
$warmTimes = @()
for ($i = 1; $i -le $StartupRuns; $i++) {
    Invoke-Adb "shell" "input" "keyevent" "KEYCODE_HOME" | Out-Null
    Start-Sleep -Milliseconds 800
    $startOut = Invoke-Adb "shell" "am" "start" "-W" "-n" $MainActivity
    $m = [regex]::Match($startOut, "TotalTime:\s*(\d+)")
    if ($m.Success) {
        $ms = [double]$m.Groups[1].Value
        $warmTimes += $ms
        Write-Host ("  Warm #{0:D2}: {1} ms" -f $i, $ms)
    }
}

# 5. Measure PSS RAM on Home tab
Start-Sleep -Seconds 3
$homePssMb = Get-TotalPssMb -Pkg $PackageName
Write-Host "`nPSS RAM trên Trang chủ: $homePssMb MB"

# 6. Automated 50 tab switches across the 3 bottom tabs (Trang chủ / Quy định / Cài đặt)
$sizeOut = Invoke-Adb "shell" "wm" "size"
$sizeMatch = [regex]::Match($sizeOut, "(\d+)x(\d+)")
$screenW = if ($sizeMatch.Success) { [int]$sizeMatch.Groups[1].Value } else { 1080 }
$screenH = if ($sizeMatch.Success) { [int]$sizeMatch.Groups[2].Value } else { 2340 }
$tabY = [int]($screenH * 0.93)
$tabXs = @([int]($screenW * 0.20), [int]($screenW * 0.50), [int]($screenW * 0.80))

Write-Host "`n--- Chuyển tab $TabSwitches lần (tọa độ Y=$tabY, X=$($tabXs -join ', ')) ---"
for ($i = 0; $i -lt $TabSwitches; $i++) {
    $x = $tabXs[$i % 3]
    Invoke-Adb "shell" "input" "tap" "$x" "$tabY" | Out-Null
    Start-Sleep -Milliseconds 180
}
Start-Sleep -Seconds 2
$afterTabsPssMb = Get-TotalPssMb -Pkg $PackageName
Write-Host "PSS RAM sau $TabSwitches lần chuyển tab: $afterTabsPssMb MB"

# 7. Idle CPU check (10s idle sample)
Write-Host "`n--- Đo CPU khi không thao tác (10 giây) ---"
Start-Sleep -Seconds 10
$pidOut = (Invoke-Adb "shell" "pidof" $PackageName).Trim()
$cpuSample = if (-not [string]::IsNullOrWhiteSpace($pidOut)) {
    Invoke-Adb "shell" "top" "-b" "-n" "2" "-p" ($pidOut -split '\s+')[0]
} else {
    "Process not running"
}

$coldMedian = Get-Median -Values $coldTimes
$coldMax = if ($coldTimes.Count -gt 0) { ($coldTimes | Measure-Object -Maximum).Maximum } else { 0 }
$warmMedian = Get-Median -Values $warmTimes
$warmMax = if ($warmTimes.Count -gt 0) { ($warmTimes | Measure-Object -Maximum).Maximum } else { 0 }

$coldList = $coldTimes -join ', '
$warmList = $warmTimes -join ', '
$ramDelta = [math]::Round($afterTabsPssMb - $homePssMb, 2)
$bt = '`'
$fence = '```'

$report = @"
### Kết quả đo thiết bị thật ($(Get-Date -Format 'yyyy-MM-dd HH:mm'))
- **Thiết bị:** $brand $model (Serial: ${bt}$Serial${bt})
- **Hệ điều hành:** Android $androidVer (SDK $sdkVer) | **ABIs:** ${bt}$abis${bt}
- **Gói đã cài:** ${bt}$PackageName${bt} — ${bt}versionName=$installedVersionName${bt}, ${bt}versionCode=$installedVersionCode${bt}
- **Cold startup ($StartupRuns lần):** Trung vị **$coldMedian ms** | Chậm nhất **$coldMax ms** (${bt}$coldList${bt} ms)
- **Warm startup ($StartupRuns lần):** Trung vị **$warmMedian ms** | Chậm nhất **$warmMax ms** (${bt}$warmList${bt} ms)
- **PSS RAM (Trang chủ):** **$homePssMb MB**
- **PSS RAM (Sau $TabSwitches lần chuyển tab):** **$afterTabsPssMb MB** (Chênh lệch: $ramDelta MB)
- **Mẫu CPU không thao tác (${bt}top -b -n 2${bt}):**
${fence}text
$cpuSample
${fence}
- **Checklist thủ công cần tick sau khi đo trên máy:**
  - [ ] FCM khi app foreground
  - [ ] FCM khi app background
  - [ ] FCM khi đóng hẳn app (killed state)
  - [ ] Offline TOTP 6 số khớp PC
  - [ ] Quét mã QR ghép đôi (${bt}mobile_scanner${bt})
  - [ ] Đăng nhập bằng sinh trắc học (${bt}local_auth${bt})
  - [ ] Nâng cấp giữ dữ liệu từ v3.2.5 (PIN, tài khoản, liên kết PC còn nguyên)
  - [ ] Nâng cấp giữ dữ liệu từ v3.2.6 (PIN, tài khoản, liên kết PC còn nguyên)
"@

Write-Host "`n$report"
if (-not [string]::IsNullOrWhiteSpace($OutputReport)) {
    Add-Content -Path $OutputReport -Value "`n$report`n" -Encoding UTF8
    Write-Host "Đã ghi báo cáo vào: $OutputReport" -ForegroundColor Green
}
