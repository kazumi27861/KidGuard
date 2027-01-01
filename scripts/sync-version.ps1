<#
.SYNOPSIS
    Single-source-of-truth version synchronizer & CI drift checker for KidGuard (PC, Android, Web).
.PARAMETER Check
    Verify that all tracked files match version.json without modifying files. Exits with code 1 on any mismatch.
#>
[CmdletBinding()]
param(
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path -Parent $PSScriptRoot
$VersionFile = Join-Path $RepoRoot 'version.json'

if (-not (Test-Path -LiteralPath $VersionFile)) {
    throw "Missing version.json at '$VersionFile'."
}

$meta = Get-Content -LiteralPath $VersionFile -Raw -Encoding UTF8 | ConvertFrom-Json
$ver = [string]$meta.version
$asmVer = [string]$meta.assemblyVersion
$androidBuild = [int]$meta.androidBuildNumber
$androidFull = "$ver+$androidBuild"

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$mismatches = New-Object System.Collections.Generic.List[string]

function Sync-RegexFile {
    param(
        [string]$RelativePath,
        [array]$Rules
    )

    $fullPath = Join-Path $RepoRoot $RelativePath
    if (-not (Test-Path -LiteralPath $fullPath)) {
        $mismatches.Add("MISSING: $RelativePath")
        return
    }

    $original = [System.IO.File]::ReadAllText($fullPath, [System.Text.Encoding]::UTF8)
    $updated = $original

    foreach ($rule in $Rules) {
        $pattern = [string]$rule.Pattern
        $replacement = [string]$rule.Replacement
        if (-not [System.Text.RegularExpressions.Regex]::IsMatch($updated, $pattern)) {
            $mismatches.Add("PATTERN_NOT_FOUND in ${RelativePath}: $pattern")
            return
        }
        $updated = [System.Text.RegularExpressions.Regex]::Replace($updated, $pattern, $replacement)
    }

    if ($updated -ne $original) {
        if ($Check) {
            $mismatches.Add("DRIFT: $RelativePath does not match version.json ($ver / $androidFull)")
        }
        else {
            [System.IO.File]::WriteAllText($fullPath, $updated, $utf8NoBom)
            Write-Host "[SYNC] Updated $RelativePath"
        }
    }
    else {
        Write-Host "[OK]   $RelativePath"
    }
}

# 1. PC .NET projects
foreach ($csproj in @(
    'pc-agent\KidGuard.Shared\KidGuard.Shared.csproj',
    'pc-agent\KidGuard.Service\KidGuard.Service.csproj',
    'pc-agent\KidGuard.Tray\KidGuard.Tray.csproj'
)) {
    Sync-RegexFile -RelativePath $csproj -Rules @(
        @{ Pattern = '<Version>[^<]+</Version>'; Replacement = "<Version>$ver</Version>" },
        @{ Pattern = '<AssemblyVersion>[^<]+</AssemblyVersion>'; Replacement = "<AssemblyVersion>$asmVer</AssemblyVersion>" },
        @{ Pattern = '<FileVersion>[^<]+</FileVersion>'; Replacement = "<FileVersion>$asmVer</FileVersion>" }
    )
}

# 2. PC KidGuardConstants.cs
Sync-RegexFile -RelativePath 'pc-agent\KidGuard.Shared\Constants\KidGuardConstants.cs' -Rules @(
    @{ Pattern = 'public const string AppVersion = "[^"]+";'; Replacement = "public const string AppVersion = `"$ver`";" }
)

# 3. Inno Setup installer script (CRLF/LF safe)
Sync-RegexFile -RelativePath 'pc-agent\installer\KidGuard_Setup.iss' -Rules @(
    @{ Pattern = '(?m)^AppVersion=[^\r\n]*'; Replacement = "AppVersion=$ver" },
    @{ Pattern = '(?m)^OutputBaseFilename=KidGuard_Setup_Public_v[^\r\n]*'; Replacement = "OutputBaseFilename=KidGuard_Setup_Public_v$ver" },
    @{ Pattern = '(?m)^OutputBaseFilename=KidGuard_Setup_v[^\r\n]*'; Replacement = "OutputBaseFilename=KidGuard_Setup_v$ver" }
)

# 4. Android pubspec.yaml & UpdateCheckService
Sync-RegexFile -RelativePath 'mobile-app\pubspec.yaml' -Rules @(
    @{ Pattern = '(?m)^version:\s*\d+\.\d+\.\d+\+\d+'; Replacement = "version: $androidFull" }
)

Sync-RegexFile -RelativePath 'mobile-app\lib\services\update_check_service.dart' -Rules @(
    @{ Pattern = "static const String currentVersion = '[^']+';"; Replacement = "static const String currentVersion = '$ver';" },
    @{ Pattern = "static const String currentBuildVersion = '[^']+';"; Replacement = "static const String currentBuildVersion = '$androidFull';" }
)

# 5. Web package.json & root metadata in package-lock.json
Sync-RegexFile -RelativePath 'web-app\package.json' -Rules @(
    @{ Pattern = '(?m)^(\s*"version":\s*)"[^"]+"'; Replacement = "`$1`"$ver`"" }
)

# Update only top-level version and packages[""].version in package-lock.json (never dependency versions)
$lockRel = 'web-app\package-lock.json'
$lockFull = Join-Path $RepoRoot $lockRel
if (Test-Path -LiteralPath $lockFull) {
    $lockRaw = [System.IO.File]::ReadAllText($lockFull, [System.Text.Encoding]::UTF8)
    $lockUpdated = [System.Text.RegularExpressions.Regex]::Replace(
        $lockRaw,
        '(?s)^(\{\r?\n\s*"name":\s*"kidguard-web-parent",\r?\n\s*"version":\s*)"[^"]+"',
        "`$1`"$ver`""
    )
    $lockUpdated = [System.Text.RegularExpressions.Regex]::Replace(
        $lockUpdated,
        '(?s)("packages":\s*\{\r?\n\s*"":\s*\{\r?\n\s*"name":\s*"kidguard-web-parent",\r?\n\s*"version":\s*)"[^"]+"',
        "`$1`"$ver`""
    )
    if ($lockUpdated -ne $lockRaw) {
        if ($Check) {
            $mismatches.Add("DRIFT: $lockRel root metadata does not match $ver")
        }
        else {
            [System.IO.File]::WriteAllText($lockFull, $lockUpdated, $utf8NoBom)
            Write-Host "[SYNC] Updated $lockRel"
        }
    }
    else {
        Write-Host "[OK]   $lockRel"
    }
}

if ($mismatches.Count -gt 0) {
    Write-Error ("Version sync check failed:`n - " + ($mismatches -join "`n - "))
    exit 1
}

Write-Host "All KidGuard component versions match version.json ($ver / Android $androidFull)."
exit 0
