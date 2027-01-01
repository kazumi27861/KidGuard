<#
.SYNOPSIS
    Runs automated Firestore Security Rules tests against a local Firebase Firestore Emulator.
    NEVER connects to or modifies Firebase production!
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')

# Ensure Java is on PATH (required by Firebase Firestore Emulator)
if (-not (Get-Command java -ErrorAction SilentlyContinue)) {
    if (-not [string]::IsNullOrWhiteSpace($env:JAVA_HOME) -and (Test-Path (Join-Path $env:JAVA_HOME 'bin\java.exe'))) {
        $env:PATH = (Join-Path $env:JAVA_HOME 'bin') + ';' + $env:PATH
    }
    else {
        throw 'Java JDK is required for Firebase Firestore Emulator. Set JAVA_HOME or add java to PATH.'
    }
}

$tmpConfigDir = Join-Path $env:TEMP ('kidguard_fs_emu_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmpConfigDir -Force | Out-Null
try {
    Copy-Item -Force (Join-Path $RepoRoot 'firestore.rules') (Join-Path $tmpConfigDir 'firestore.rules')
    $fbJson = @{
        firestore = @{ rules = 'firestore.rules' }
        emulators = @{
            firestore = @{ host = '127.0.0.1'; port = 8080 }
            ui        = @{ enabled = $false }
        }
    } | ConvertTo-Json -Depth 4
    [System.IO.File]::WriteAllText((Join-Path $tmpConfigDir 'firebase.json'), $fbJson, (New-Object System.Text.UTF8Encoding($false)))

    $testScript = Join-Path $RepoRoot 'scripts\firestore-rules-tests\rules.test.mjs'
    $cmd = "node --test `"$testScript`""

    $javaVerLine = (cmd /c "java -version 2>&1" | Select-Object -First 1) -as [string]
    $javaMajor = 21
    if ($javaVerLine -match '"(\d+)') { $javaMajor = [int]$Matches[1] }
    $fbPkg = if ($javaMajor -ge 25) { 'firebase-tools@latest' } else { 'firebase-tools@14' }

    Push-Location $tmpConfigDir
    try {
        & npx.cmd -y $fbPkg emulators:exec --only firestore --project demo-kidguard-rules-test $cmd
        exit $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
}
finally {
    Remove-Item -Recurse -Force $tmpConfigDir -ErrorAction SilentlyContinue
}
