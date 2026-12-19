@echo off
setlocal EnableExtensions

:: ============================================================================
:: KidGuard Emergency DNS Restore & Browser Policy Cleanup Tool (IPv4 & IPv6 -> DHCP)
:: Run as Administrator
:: ============================================================================

net session >nul 2>&1
if %errorlevel% neq 0 (
    echo [ERROR] Vui long chay Restore-DNS.bat voi quyen Administrator ^(Run as administrator^).
    pause
    exit /b 1
)

echo Dang khoi phuc DNS ^(IPv4 ^& IPv6^) cho tat ca card mang ve che do tu dong ^(DHCP^)...
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-NetIPInterface -ErrorAction SilentlyContinue | ForEach-Object { Set-DnsClientServerAddress -InterfaceIndex $_.InterfaceIndex -ResetServerAddresses -Confirm:$false -ErrorAction SilentlyContinue }; Get-NetAdapter -ErrorAction SilentlyContinue | ForEach-Object { netsh interface ip set dns name=\"$($_.Name)\" source=dhcp | Out-Null; netsh interface ipv6 set dnsservers name=\"$($_.Name)\" source=dhcp | Out-Null }"

echo Dang xoa cac chinh sach trinh duyet cua KidGuard ^(Chrome, Edge, Brave, Coc Coc, Firefox^)...
for %%K in (
    "HKLM\SOFTWARE\Policies\Google\Chrome"
    "HKLM\SOFTWARE\Policies\BraveSoftware\Brave"
    "HKLM\SOFTWARE\Policies\CocCoc\Browser"
) do (
    reg delete %%K /v DnsOverHttpsMode /f >nul 2>&1
    reg delete %%K /v BuiltInDnsClientEnabled /f >nul 2>&1
    reg delete %%K /v IncognitoModeAvailability /f >nul 2>&1
    reg delete %%K /v BrowserGuestModeEnabled /f >nul 2>&1
)

reg delete "HKLM\SOFTWARE\Policies\Microsoft\Edge" /v DnsOverHttpsMode /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Edge" /v BuiltInDnsClientEnabled /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Edge" /v InPrivateModeAvailability /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Edge" /v BrowserGuestModeEnabled /f >nul 2>&1

reg delete "HKLM\SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Mozilla\Firefox" /v DisablePrivateBrowsing /f >nul 2>&1

for %%D in (
    "%ProgramFiles%\Mozilla Firefox\distribution"
    "%ProgramFiles(x86)%\Mozilla Firefox\distribution"
) do (
    if exist "%%~D\.kidguard_managed" (
        del /f /q "%%~D\policies.json" >nul 2>&1
        del /f /q "%%~D\.kidguard_managed" >nul 2>&1
    )
)

ipconfig /flushdns >nul 2>&1

echo Hoan tat! Tat ca card mang da tro ve DNS tu dong ^(DHCP^) va cac chinh sach KidGuard da duoc xoa.
pause
exit /b 0
