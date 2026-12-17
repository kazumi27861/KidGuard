<#
.SYNOPSIS
    Applies maintainer cloud-config.json values into PC (CloudDefaults.cs), Mobile (cloud_defaults.dart), and Web (cloudDefaults.ts).
.DESCRIPTION
    Reads cloud-config.json from the repository root (or -ConfigPath), validates required public Firebase client
    fields, strictly rejects any accidentally pasted service-account private keys, and rewrites the single-point
    CloudDefaults constants for KidGuard.Shared, mobile-app, and web-app.
.PARAMETER ConfigPath
    Path to the JSON configuration file. Defaults to .\cloud-config.json.
.PARAMETER WebTargetPath
    Path to the Web App cloudDefaults.ts file. Defaults to .\web-app\src\config\cloudDefaults.ts.
.PARAMETER WebOnly
    Updates only the Web App target (web-app\src\config\cloudDefaults.ts) without touching pc-agent or mobile-app.
.PARAMETER DryRun
    Validates cloud-config.json and previews targets without modifying files.
#>
[CmdletBinding()]
param(
    [string]$ConfigPath = '',
    [string]$PcTargetPath = '',
    [string]$MobileTargetPath = '',
    [string]$WebTargetPath = '',
    [switch]$WebOnly,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

$scriptRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if ([string]::IsNullOrWhiteSpace($ConfigPath)) { $ConfigPath = Join-Path $scriptRoot 'cloud-config.json' }
if ([string]::IsNullOrWhiteSpace($PcTargetPath)) { $PcTargetPath = Join-Path $scriptRoot 'pc-agent\KidGuard.Shared\Constants\CloudDefaults.cs' }
if ([string]::IsNullOrWhiteSpace($MobileTargetPath)) { $MobileTargetPath = Join-Path $scriptRoot 'mobile-app\lib\config\cloud_defaults.dart' }
if ([string]::IsNullOrWhiteSpace($WebTargetPath)) { $WebTargetPath = Join-Path $scriptRoot 'web-app\src\config\cloudDefaults.ts' }

function Test-IsPlaceholderOrEmpty {
    param([string]$Value)
    if ([string]::IsNullOrWhiteSpace($Value)) {
        return $true
    }

    $trimmed = $Value.Trim()
    return $trimmed.StartsWith('YOUR_', [System.StringComparison]::OrdinalIgnoreCase) `
        -or $trimmed.StartsWith('REPLACE_', [System.StringComparison]::OrdinalIgnoreCase) `
        -or ($trimmed.StartsWith('<') -and $trimmed.EndsWith('>'))
}

function ConvertTo-CSharpStringContent {
    param([string]$Value)
    if ($null -eq $Value) { return '' }
    return $Value.Replace('\', '\\').Replace('"', '\"')
}

function ConvertTo-DartSingleQuotedContent {
    param([string]$Value)
    if ($null -eq $Value) { return '' }
    return $Value.Replace('\', '\\').Replace("'", "\'").Replace('$', '\$')
}

function ConvertTo-TsSingleQuotedContent {
    param([string]$Value)
    if ($null -eq $Value) { return '' }
    return $Value.Replace('\', '\\').Replace("'", "\'")
}

function Update-ConstantLine {
    param(
        [string]$Content,
        [string]$Pattern,
        [string]$ReplacementLine,
        [string]$FileLabel,
        [string]$FieldName
    )

    $regex = [System.Text.RegularExpressions.Regex]::new(
        $Pattern,
        [System.Text.RegularExpressions.RegexOptions]::Multiline)

    if (-not $regex.IsMatch($Content)) {
        throw "Could not locate constant '$FieldName' in '$FileLabel'. Verify the file template was not modified."
    }

    return $regex.Replace($Content, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $ReplacementLine }, 1)
}

if (-not (Test-Path -LiteralPath $ConfigPath)) {
    throw "Config file not found: '$ConfigPath'. Copy 'cloud-config.example.json' to 'cloud-config.json' and fill in your public Firebase project fields first."
}

$rawJson = [System.IO.File]::ReadAllText($ConfigPath, [System.Text.Encoding]::UTF8)
if ([string]::IsNullOrWhiteSpace($rawJson)) {
    throw "Config file '$ConfigPath' is empty."
}

# Security guard: strictly reject private keys or service account credentials
$forbiddenTextPatterns = @(
    '"private_key"',
    '"private_key_id"',
    '"client_email"',
    'BEGIN PRIVATE KEY',
    'FIREBASE_SERVICE_ACCOUNT_JSON'
)
foreach ($pattern in $forbiddenTextPatterns) {
    if ($rawJson.IndexOf($pattern, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) {
        throw "SECURITY ERROR: '$ConfigPath' contains forbidden service-account material ('$pattern'). NEVER put firebase-admin.json / private_key inside cloud-config.json!"
    }
}

try {
    $config = $rawJson | ConvertFrom-Json
}
catch {
    throw "Invalid JSON in '$ConfigPath': $($_.Exception.Message)"
}

if ($null -eq $config) {
    throw "Failed to parse JSON object from '$ConfigPath'."
}

$propNames = @($config.PSObject.Properties | ForEach-Object { $_.Name })
foreach ($forbiddenKey in @('private_key', 'private_key_id', 'client_email', 'privateKey', 'serviceAccount')) {
    if ($propNames -contains $forbiddenKey) {
        throw "SECURITY ERROR: Forbidden field '$forbiddenKey' found in '$ConfigPath'. Only public Firebase client fields are allowed."
    }
}

if ($propNames -contains 'type' -and ([string]$config.type).Trim().Equals('service_account', [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "SECURITY ERROR: 'type: service_account' detected in '$ConfigPath'. NEVER use firebase-admin.json here!"
}

$projectId = ([string]$config.projectId).Trim()
$apiKey = ([string]$config.apiKey).Trim()
$appId = ([string]$config.appId).Trim()
$messagingSenderId = ([string]$config.messagingSenderId).Trim()
$storageBucket = if ($propNames -contains 'storageBucket' -and $null -ne $config.storageBucket) { ([string]$config.storageBucket).Trim() } else { '' }
$pushRelayUrl = if ($propNames -contains 'pushRelayUrl' -and $null -ne $config.pushRelayUrl) { ([string]$config.pushRelayUrl).Trim().TrimEnd('/') } else { '' }
$webAppId = if ($propNames -contains 'webAppId' -and $null -ne $config.webAppId) { ([string]$config.webAppId).Trim() } else { '' }
$vapidKey = if ($propNames -contains 'vapidKey' -and $null -ne $config.vapidKey) { ([string]$config.vapidKey).Trim() } else { '' }
$explicitAuthDomain = if ($propNames -contains 'authDomain' -and $null -ne $config.authDomain) { ([string]$config.authDomain).Trim() } else { '' }
$authDomain = if (-not [string]::IsNullOrWhiteSpace($explicitAuthDomain)) { $explicitAuthDomain } else { "$projectId.firebaseapp.com" }

$missing = New-Object System.Collections.Generic.List[string]
if (Test-IsPlaceholderOrEmpty $projectId) { $missing.Add('projectId') }
if (Test-IsPlaceholderOrEmpty $apiKey) { $missing.Add('apiKey') }
if (Test-IsPlaceholderOrEmpty $appId) { $missing.Add('appId') }
if (Test-IsPlaceholderOrEmpty $messagingSenderId) { $missing.Add('messagingSenderId') }

if ($missing.Count -gt 0) {
    throw "Missing or placeholder required fields in '$ConfigPath': $($missing -join ', ')."
}

if (-not [string]::IsNullOrWhiteSpace($pushRelayUrl)) {
    [Uri]$parsedUri = $null
    if (-not [Uri]::TryCreate($pushRelayUrl, [UriKind]::Absolute, [ref]$parsedUri) -or ($parsedUri.Scheme -ne 'https' -and $parsedUri.Scheme -ne 'http')) {
        throw "Invalid 'pushRelayUrl' in '$ConfigPath': '$pushRelayUrl'. Must be a valid http:// or https:// URL."
    }
}

$pcTarget = $PcTargetPath
$mobileTarget = $MobileTargetPath
$webTarget = $WebTargetPath

$updatePcAndMobile = -not $WebOnly
$updateWeb = $false

if ($updatePcAndMobile) {
    if (-not (Test-Path -LiteralPath $pcTarget)) {
        throw "Target file missing: '$pcTarget'"
    }
    if (-not (Test-Path -LiteralPath $mobileTarget)) {
        throw "Target file missing: '$mobileTarget'"
    }
    $updateWeb = Test-Path -LiteralPath $webTarget
}
else {
    if (-not (Test-Path -LiteralPath $webTarget)) {
        throw "Target file missing: '$webTarget'"
    }
    $updateWeb = $true
}

$pcContent = $null
$mobileContent = $null
$webContent = $null

if ($updatePcAndMobile) {
    $pcContent = [System.IO.File]::ReadAllText($pcTarget, [System.Text.Encoding]::UTF8)
    $pcContent = Update-ConstantLine -Content $pcContent -Pattern '^[^\S\r\n]*public const string ProjectId = "[^"]*";[^\S\r\n]*\r?$' -ReplacementLine ('    public const string ProjectId = "' + (ConvertTo-CSharpStringContent $projectId) + '";') -FileLabel $pcTarget -FieldName 'ProjectId'
    $pcContent = Update-ConstantLine -Content $pcContent -Pattern '^[^\S\r\n]*public const string ApiKey = "[^"]*";[^\S\r\n]*\r?$' -ReplacementLine ('    public const string ApiKey = "' + (ConvertTo-CSharpStringContent $apiKey) + '";') -FileLabel $pcTarget -FieldName 'ApiKey'
    $pcContent = Update-ConstantLine -Content $pcContent -Pattern '^[^\S\r\n]*public const string AppId = "[^"]*";[^\S\r\n]*\r?$' -ReplacementLine ('    public const string AppId = "' + (ConvertTo-CSharpStringContent $appId) + '";') -FileLabel $pcTarget -FieldName 'AppId'
    $pcContent = Update-ConstantLine -Content $pcContent -Pattern '^[^\S\r\n]*public const string MessagingSenderId = "[^"]*";[^\S\r\n]*\r?$' -ReplacementLine ('    public const string MessagingSenderId = "' + (ConvertTo-CSharpStringContent $messagingSenderId) + '";') -FileLabel $pcTarget -FieldName 'MessagingSenderId'
    $pcContent = Update-ConstantLine -Content $pcContent -Pattern '^[^\S\r\n]*public const string StorageBucket = "[^"]*";[^\S\r\n]*\r?$' -ReplacementLine ('    public const string StorageBucket = "' + (ConvertTo-CSharpStringContent $storageBucket) + '";') -FileLabel $pcTarget -FieldName 'StorageBucket'
    $pcContent = Update-ConstantLine -Content $pcContent -Pattern '^[^\S\r\n]*public const string PushRelayUrl = "[^"]*";[^\S\r\n]*\r?$' -ReplacementLine ('    public const string PushRelayUrl = "' + (ConvertTo-CSharpStringContent $pushRelayUrl) + '";') -FileLabel $pcTarget -FieldName 'PushRelayUrl'

    $mobileContent = [System.IO.File]::ReadAllText($mobileTarget, [System.Text.Encoding]::UTF8)
    $mobileContent = Update-ConstantLine -Content $mobileContent -Pattern "^[^\S\r\n]*static const String projectId = '[^']*';[^\S\r\n]*\r?$" -ReplacementLine ("  static const String projectId = '" + (ConvertTo-DartSingleQuotedContent $projectId) + "';") -FileLabel $mobileTarget -FieldName 'projectId'
    $mobileContent = Update-ConstantLine -Content $mobileContent -Pattern "^[^\S\r\n]*static const String apiKey = '[^']*';[^\S\r\n]*\r?$" -ReplacementLine ("  static const String apiKey = '" + (ConvertTo-DartSingleQuotedContent $apiKey) + "';") -FileLabel $mobileTarget -FieldName 'apiKey'
    $mobileContent = Update-ConstantLine -Content $mobileContent -Pattern "^[^\S\r\n]*static const String appId = '[^']*';[^\S\r\n]*\r?$" -ReplacementLine ("  static const String appId = '" + (ConvertTo-DartSingleQuotedContent $appId) + "';") -FileLabel $mobileTarget -FieldName 'appId'
    $mobileContent = Update-ConstantLine -Content $mobileContent -Pattern "^[^\S\r\n]*static const String messagingSenderId = '[^']*';[^\S\r\n]*\r?$" -ReplacementLine ("  static const String messagingSenderId = '" + (ConvertTo-DartSingleQuotedContent $messagingSenderId) + "';") -FileLabel $mobileTarget -FieldName 'messagingSenderId'
    $mobileContent = Update-ConstantLine -Content $mobileContent -Pattern "^[^\S\r\n]*static const String storageBucket = '[^']*';[^\S\r\n]*\r?$" -ReplacementLine ("  static const String storageBucket = '" + (ConvertTo-DartSingleQuotedContent $storageBucket) + "';") -FileLabel $mobileTarget -FieldName 'storageBucket'
    $mobileContent = Update-ConstantLine -Content $mobileContent -Pattern "^[^\S\r\n]*static const String pushRelayUrl = '[^']*';[^\S\r\n]*\r?$" -ReplacementLine ("  static const String pushRelayUrl = '" + (ConvertTo-DartSingleQuotedContent $pushRelayUrl) + "';") -FileLabel $mobileTarget -FieldName 'pushRelayUrl'
}

if ($updateWeb) {
    $webContent = [System.IO.File]::ReadAllText($webTarget, [System.Text.Encoding]::UTF8)
    $webContent = Update-ConstantLine -Content $webContent -Pattern "^[^\S\r\n]*projectId:\s*'[^']*',[^\S\r\n]*\r?$" -ReplacementLine ("  projectId: '" + (ConvertTo-TsSingleQuotedContent $projectId) + "',") -FileLabel $webTarget -FieldName 'projectId'
    $webContent = Update-ConstantLine -Content $webContent -Pattern "^[^\S\r\n]*apiKey:\s*'[^']*',[^\S\r\n]*\r?$" -ReplacementLine ("  apiKey: '" + (ConvertTo-TsSingleQuotedContent $apiKey) + "',") -FileLabel $webTarget -FieldName 'apiKey'
    $webContent = Update-ConstantLine -Content $webContent -Pattern "^[^\S\r\n]*appId:\s*'[^']*',[^\S\r\n]*\r?$" -ReplacementLine ("  appId: '" + (ConvertTo-TsSingleQuotedContent $appId) + "',") -FileLabel $webTarget -FieldName 'appId'
    $webContent = Update-ConstantLine -Content $webContent -Pattern "^[^\S\r\n]*webAppId:\s*'[^']*',[^\S\r\n]*\r?$" -ReplacementLine ("  webAppId: '" + (ConvertTo-TsSingleQuotedContent $webAppId) + "',") -FileLabel $webTarget -FieldName 'webAppId'
    $webContent = Update-ConstantLine -Content $webContent -Pattern "^[^\S\r\n]*messagingSenderId:\s*'[^']*',[^\S\r\n]*\r?$" -ReplacementLine ("  messagingSenderId: '" + (ConvertTo-TsSingleQuotedContent $messagingSenderId) + "',") -FileLabel $webTarget -FieldName 'messagingSenderId'
    $webContent = Update-ConstantLine -Content $webContent -Pattern "^[^\S\r\n]*storageBucket:\s*'[^']*',[^\S\r\n]*\r?$" -ReplacementLine ("  storageBucket: '" + (ConvertTo-TsSingleQuotedContent $storageBucket) + "',") -FileLabel $webTarget -FieldName 'storageBucket'
    $webContent = Update-ConstantLine -Content $webContent -Pattern "^[^\S\r\n]*authDomain:\s*'[^']*',[^\S\r\n]*\r?$" -ReplacementLine ("  authDomain: '" + (ConvertTo-TsSingleQuotedContent $authDomain) + "',") -FileLabel $webTarget -FieldName 'authDomain'
    $webContent = Update-ConstantLine -Content $webContent -Pattern "^[^\S\r\n]*pushRelayUrl:\s*'[^']*',[^\S\r\n]*\r?$" -ReplacementLine ("  pushRelayUrl: '" + (ConvertTo-TsSingleQuotedContent $pushRelayUrl) + "',") -FileLabel $webTarget -FieldName 'pushRelayUrl'
    $webContent = Update-ConstantLine -Content $webContent -Pattern "^[^\S\r\n]*vapidKey:\s*'[^']*',[^\S\r\n]*\r?$" -ReplacementLine ("  vapidKey: '" + (ConvertTo-TsSingleQuotedContent $vapidKey) + "',") -FileLabel $webTarget -FieldName 'vapidKey'
}

if ($DryRun) {
    Write-Host "[DryRun] Validated '$ConfigPath' (projectId='$projectId', pushRelayConfigured=$(-not [string]::IsNullOrWhiteSpace($pushRelayUrl)), webOnly=$WebOnly). No files modified." -ForegroundColor Cyan
    exit 0
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$updatedTargets = New-Object System.Collections.Generic.List[string]

if ($updatePcAndMobile) {
    [System.IO.File]::WriteAllText($pcTarget, $pcContent, $utf8NoBom)
    [System.IO.File]::WriteAllText($mobileTarget, $mobileContent, $utf8NoBom)
    $updatedTargets.Add($pcTarget)
    $updatedTargets.Add($mobileTarget)
}

if ($updateWeb) {
    [System.IO.File]::WriteAllText($webTarget, $webContent, $utf8NoBom)
    $updatedTargets.Add($webTarget)
}

Write-Host "Applied KidGuard Cloud config (projectId='$projectId') to:" -ForegroundColor Green
foreach ($target in $updatedTargets) {
    Write-Host "  - $target"
}

$gitignorePath = Join-Path $scriptRoot '.gitignore'
if (Test-Path -LiteralPath $gitignorePath) {
    $gitignoreRaw = [System.IO.File]::ReadAllText($gitignorePath, [System.Text.Encoding]::UTF8)
    if ($gitignoreRaw -notmatch '(?m)^cloud-config\.json\s*$') {
        Write-Warning "Reminder: Add 'cloud-config.json' to .gitignore before committing your config."
    }
}
