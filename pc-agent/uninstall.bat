@echo off
setlocal EnableExtensions

:: ============================================================================
:: KidGuard Uninstaller (Run as Administrator)
:: ============================================================================

set "SILENT_MODE=0"
if /I "%~1"=="/silent" set "SILENT_MODE=1"

net session >nul 2>&1
if %errorlevel% neq 0 (
    echo [ERROR] Vui long chay uninstall.bat voi quyen Administrator ^(Run as administrator^).
    if "%SILENT_MODE%"=="0" pause
    exit /b 1
)

set "INSTALL_DIR=C:\Program Files\KidGuard"
set "SERVICE_NAME=KidGuardService"
set "TASK_NAME=KidGuardTrayStartup"

echo [1/5] Dung va go bo Windows Service "%SERVICE_NAME%"...
sc query "%SERVICE_NAME%" >nul 2>&1
if %errorlevel% equ 0 (
    sc stop "%SERVICE_NAME%" >nul 2>&1
    timeout /t 3 /nobreak >nul
    sc delete "%SERVICE_NAME%" >nul 2>&1
)

echo [2/5] Xoa Scheduled Task "%TASK_NAME%", Registry Run va tat KidGuard.Tray...
schtasks /delete /f /tn "%TASK_NAME%" >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run" /v "KidGuardTray" /f >nul 2>&1
reg delete "HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run" /v "KidGuardTray" /f >nul 2>&1
taskkill /f /im KidGuard.Tray.exe >nul 2>&1
taskkill /f /im KidGuard.Service.exe >nul 2>&1

echo [3/5] Khoi phuc DNS tat ca card mang ve DHCP ^(IPv4 & IPv6^)...
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-NetIPInterface -ErrorAction SilentlyContinue | ForEach-Object { Set-DnsClientServerAddress -InterfaceIndex $_.InterfaceIndex -ResetServerAddresses -Confirm:$false -ErrorAction SilentlyContinue }; Get-NetAdapter -ErrorAction SilentlyContinue | ForEach-Object { netsh interface ip set dns name=\"$($_.Name)\" source=dhcp | Out-Null; netsh interface ipv6 set dnsservers name=\"$($_.Name)\" source=dhcp | Out-Null }" >nul 2>&1
ipconfig /flushdns >nul 2>&1

echo [4/5] Xoa cac khoa Registry tat DoH cua trinh duyet...
reg delete "HKLM\SOFTWARE\Policies\Google\Chrome" /v DnsOverHttpsMode /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Google\Chrome" /v BuiltInDnsClientEnabled /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Edge" /v DnsOverHttpsMode /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Edge" /v BuiltInDnsClientEnabled /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS" /f >nul 2>&1

echo [5/5] Xoa thu muc cai dat "%INSTALL_DIR%"...
if exist "%INSTALL_DIR%" (
    rmdir /s /q "%INSTALL_DIR%" >nul 2>&1
)

echo.
echo ============================================================================
echo Go cai dat KidGuard hoan tat!
echo Du lieu log va cau hinh trong C:\ProgramData\KidGuard van duoc giu lai.
echo ============================================================================
if "%SILENT_MODE%"=="0" pause
exit /b 0
