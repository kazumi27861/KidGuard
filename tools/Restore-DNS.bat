@echo off
setlocal EnableExtensions

:: ============================================================================
:: KidGuard Emergency DNS Restore Tool (IPv4 & IPv6 -> DHCP)
:: Run as Administrator
:: ============================================================================

net session >nul 2>&1
if %errorlevel% neq 0 (
    echo [ERROR] Vui long chay Restore-DNS.bat voi quyen Administrator ^(Run as administrator^).
    pause
    exit /b 1
)

echo Dang khoi phuc DNS ^(IPv4 & IPv6^) cho tat ca card mang ve che do tu dong ^(DHCP^)...
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-NetIPInterface -ErrorAction SilentlyContinue | ForEach-Object { Set-DnsClientServerAddress -InterfaceIndex $_.InterfaceIndex -ResetServerAddresses -Confirm:$false -ErrorAction SilentlyContinue }; Get-NetAdapter -ErrorAction SilentlyContinue | ForEach-Object { netsh interface ip set dns name=\"$($_.Name)\" source=dhcp | Out-Null; netsh interface ipv6 set dnsservers name=\"$($_.Name)\" source=dhcp | Out-Null }"
reg delete "HKLM\SOFTWARE\Policies\Google\Chrome" /v BrowserGuestModeEnabled /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Edge" /v BrowserGuestModeEnabled /f >nul 2>&1
ipconfig /flushdns >nul 2>&1

echo Hoan tat! Tat ca card mang da tro ve DNS tu dong ^(DHCP^).
pause
exit /b 0
