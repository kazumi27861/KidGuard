<#
.SYNOPSIS
    Deterministic / Reproducible Build script for KidGuard pc-agent (.NET 8).

.DESCRIPTION
    Reproducible Builds ensure that compiling the exact same source commit produces
    bit-for-bit identical core .NET binaries (KidGuard.Service.exe, KidGuard.Tray.exe,
    and managed DLL outputs) regardless of machine or directory path.

    Users can verify integrity by running this script on a tagged release commit and
    comparing reproducibility-manifest.json against the published release manifest.

    Note: Path trong manifest được chuẩn hóa POSIX (dùng dấu '/' thay vì '\') để so
    sánh cross-platform giữa Windows runner (build-1/build-2) và Ubuntu runner
    (verify-reproducibility).

    ⚠️ NuGet restore chưa đảm bảo deterministic hoàn toàn (chưa có packages.lock.json).
    Đề xuất: chạy `dotnet restore --use-lock-file` một lần và commit packages.lock.json
    ở sprint sau.
#>
[CmdletBinding()]
param(
    [string]$OutputDir = "dist",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$slnPath = Join-Path $repoRoot "pc-agent\KidGuard.sln"
$outFull = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $repoRoot $OutputDir }

if (Test-Path $outFull) {
    Remove-Item -Recurse -Force $outFull
}
New-Item -ItemType Directory -Path $outFull -Force | Out-Null

$commitSha = (git -C $repoRoot rev-parse HEAD).Trim()
$sourceDate = (git -C $repoRoot log -1 --format=%ct).Trim()
$dotnetSdkVersion = (dotnet --version).Trim()
$osVersion = [System.Runtime.InteropServices.RuntimeInformation]::OSDescription

Write-Host "Restoring pc-agent dependencies..."
dotnet restore $slnPath

$projects = @(
    @{ Name = "KidGuard.Service"; Path = "pc-agent\KidGuard.Service\KidGuard.Service.csproj" },
    @{ Name = "KidGuard.Tray"; Path = "pc-agent\KidGuard.Tray\KidGuard.Tray.csproj" }
)

$commonProps = @(
    "/p:Deterministic=true",
    "/p:ContinuousIntegrationBuild=true",
    "/p:DeterministicSourcePaths=true",
    "/p:SourceRevisionId=$commitSha",
    "/p:PathMap=$repoRoot=/src",
    "/p:DebugType=embedded"
)

$artifacts = @()
foreach ($proj in $projects) {
    $projFull = Join-Path $repoRoot $proj.Path
    $projOut = Join-Path $outFull $proj.Name
    Write-Host "Publishing $($proj.Name) ($Configuration) -> $projOut"
    dotnet publish $projFull -c $Configuration -o $projOut --no-restore @commonProps
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed for $($proj.Name)"
    }

    $files = Get-ChildItem -Path $projOut -Recurse -File | Where-Object {
        $_.Extension -in @(".exe", ".dll")
    }
    foreach ($file in $files) {
        $rel = $file.FullName.Substring($outFull.Length).TrimStart('\', '/')
        $posixPath = $rel -replace '\\', '/'
        $hash = (Get-FileHash -Path $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $artifacts += [PSCustomObject]@{
            path   = $posixPath
            sha256 = $hash
        }
    }
}

$sortedArtifacts = $artifacts | Sort-Object -Property path

$manifest = [ordered]@{
    commit_sha         = $commitSha
    source_date_epoch  = [int64]$sourceDate
    dotnet_sdk_version = $dotnetSdkVersion
    os_version         = $osVersion
    artifacts          = $sortedArtifacts
}

$manifestPath = Join-Path $outFull "reproducibility-manifest.json"
$manifest | ConvertTo-Json -Depth 5 | Set-Content -Path $manifestPath -Encoding UTF8
Write-Host "Wrote manifest: $manifestPath ($($sortedArtifacts.Count) artifacts)"
