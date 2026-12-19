[CmdletBinding()]
param(
    [string]$ProjectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
)

$ErrorActionPreference = 'Stop'

$embeddedDir = Join-Path $PSScriptRoot 'embedded'
$embeddedTarget = Join-Path $embeddedDir 'firebase-admin.json'

function Find-FirebaseKeyInFolder {
    param(
        [string]$FolderPath,
        [bool]$ExactFirst = $true
    )

    if ([string]::IsNullOrWhiteSpace($FolderPath) -or -not (Test-Path -LiteralPath $FolderPath)) {
        return $null
    }

    if ($ExactFirst) {
        $exact = Join-Path $FolderPath 'firebase-admin.json'
        if (Test-Path -LiteralPath $exact -PathType Leaf) {
            return $exact
        }
    }

    $matched = Get-ChildItem -LiteralPath $FolderPath -Filter '*firebase-adminsdk*.json' -File -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTimeUtc -Descending |
        Select-Object -First 1

    if ($null -ne $matched) {
        return $matched.FullName
    }

    if (-not $ExactFirst) {
        $exact = Join-Path $FolderPath 'firebase-admin.json'
        if (Test-Path -LiteralPath $exact -PathType Leaf) {
            return $exact
        }
    }

    return $null
}

$foundKeyPath = $null

# (a) C:\ProgramData\KidGuard\firebase-admin.json (bỏ qua nếu thư mục đã bị khóa NTFS với user thường)
$programDataKey = 'C:\ProgramData\KidGuard\firebase-admin.json'
try {
    if (Test-Path -LiteralPath $programDataKey -PathType Leaf -ErrorAction Stop) {
        [void][System.IO.File]::OpenRead($programDataKey).Dispose()
        $foundKeyPath = $programDataKey
    }
}
catch {
    $foundKeyPath = $null
}

# (b) Thư mục gốc dự án hoặc pc-agent\installer\
if ($null -eq $foundKeyPath) {
    $foundKeyPath = Find-FirebaseKeyInFolder -FolderPath $ProjectRoot -ExactFirst $true
}
if ($null -eq $foundKeyPath) {
    $foundKeyPath = Find-FirebaseKeyInFolder -FolderPath $PSScriptRoot -ExactFirst $true
}

# (c) Thư mục Downloads của user hiện tại (*firebase-adminsdk*.json mới nhất)
if ($null -eq $foundKeyPath) {
    $downloadsDir = Join-Path $env:USERPROFILE 'Downloads'
    $foundKeyPath = Find-FirebaseKeyInFolder -FolderPath $downloadsDir -ExactFirst $false
}

if ($null -ne $foundKeyPath) {
    New-Item -ItemType Directory -Path $embeddedDir -Force | Out-Null
    Copy-Item -LiteralPath $foundKeyPath -Destination $embeddedTarget -Force
    Write-Output "[KEY FOUND] Embedded Firebase key from: $foundKeyPath"
}
else {
    if (Test-Path -LiteralPath $embeddedTarget) {
        Remove-Item -LiteralPath $embeddedTarget -Force -ErrorAction SilentlyContinue
    }
    Write-Output '[KEY NOT FOUND] Khong tim thay file khoa Firebase tai (a) ProgramData, (b) goc du an/installer, hoac (c) Downloads. Bo cai se tu dong quet khi chay tren may dich.'
}
