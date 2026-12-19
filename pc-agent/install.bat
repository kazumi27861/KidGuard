@echo off
setlocal EnableExtensions EnableDelayedExpansion

:: ============================================================================
:: KidGuard Installer (Run as Administrator)
:: ============================================================================

net session >nul 2>&1
if %errorlevel% neq 0 (
    echo [ERROR] Vui long chay install.bat voi quyen Administrator ^(Run as administrator^).
    pause
    exit /b 1
)

set "SCRIPT_DIR=%~dp0"
if "%SCRIPT_DIR:~-1%"=="\" set "SCRIPT_DIR=%SCRIPT_DIR:~0,-1%"

set "INSTALL_DIR=C:\Program Files\KidGuard"
set "SERVICE_DIR=%INSTALL_DIR%\Service"
set "TRAY_DIR=%INSTALL_DIR%\Tray"
set "DATA_DIR=C:\ProgramData\KidGuard"
set "CACHE_DIR=%DATA_DIR%\cache"
set "LOGS_DIR=%DATA_DIR%\logs"
set "STAGE_DIR=%TEMP%\KidGuardPublish_%RANDOM%"
set "SERVICE_NAME=KidGuardService"
set "TASK_NAME=KidGuardTrayStartup"

:: Locate dotnet CLI
set "DOTNET_EXE=dotnet"
where dotnet >nul 2>&1
if %errorlevel% neq 0 (
    if exist "%USERPROFILE%\.dotnet\dotnet.exe" (
        set "DOTNET_EXE=%USERPROFILE%\.dotnet\dotnet.exe"
    ) else (
        echo [ERROR] Khong tim thay .NET 8 SDK ^(dotnet.exe^). Vui long cai dat .NET 8 SDK truoc.
        pause
        exit /b 1
    )
)

echo [1/7] Dung phien ban KidGuard cu ^(neu co^)...
sc query "%SERVICE_NAME%" >nul 2>&1
if %errorlevel% equ 0 (
    sc stop "%SERVICE_NAME%" >nul 2>&1
    timeout /t 3 /nobreak >nul
    sc delete "%SERVICE_NAME%" >nul 2>&1
    timeout /t 2 /nobreak >nul
)
taskkill /f /im KidGuard.Tray.exe >nul 2>&1
taskkill /f /im KidGuard.Service.exe >nul 2>&1

echo [2/7] Dang publish ban Release cho KidGuard.Service va KidGuard.Tray...
"%DOTNET_EXE%" publish "%SCRIPT_DIR%\KidGuard.Service\KidGuard.Service.csproj" -c Release -r win-x64 --self-contained true -o "%STAGE_DIR%\Service"
if %errorlevel% neq 0 (
    echo [ERROR] Publish KidGuard.Service that bai.
    rmdir /s /q "%STAGE_DIR%" >nul 2>&1
    pause
    exit /b 1
)

"%DOTNET_EXE%" publish "%SCRIPT_DIR%\KidGuard.Tray\KidGuard.Tray.csproj" -c Release -r win-x64 --self-contained true -o "%STAGE_DIR%\Tray"
if %errorlevel% neq 0 (
    echo [ERROR] Publish KidGuard.Tray that bai.
    rmdir /s /q "%STAGE_DIR%" >nul 2>&1
    pause
    exit /b 1
)

echo [3/7] Copy tep cai dat vao "%INSTALL_DIR%"...
if not exist "%SERVICE_DIR%" mkdir "%SERVICE_DIR%"
if not exist "%TRAY_DIR%" mkdir "%TRAY_DIR%"
xcopy "%STAGE_DIR%\Service\*" "%SERVICE_DIR%\" /E /I /Y /Q >nul
xcopy "%STAGE_DIR%\Tray\*" "%TRAY_DIR%\" /E /I /Y /Q >nul
rmdir /s /q "%STAGE_DIR%" >nul 2>&1

echo [4/7] Khoi tao va bao ve thu muc "%DATA_DIR%"...
if not exist "%DATA_DIR%" mkdir "%DATA_DIR%"
if not exist "%CACHE_DIR%" mkdir "%CACHE_DIR%"
if not exist "%LOGS_DIR%" mkdir "%LOGS_DIR%"

if exist "%SCRIPT_DIR%\firebase-admin.json" (
    if not exist "%DATA_DIR%\firebase-admin.json" (
        copy /Y "%SCRIPT_DIR%\firebase-admin.json" "%DATA_DIR%\firebase-admin.json" >nul
        echo       Da copy firebase-admin.json vao "%DATA_DIR%".
    )
)

:: Khoa quyen chi cho SYSTEM (*S-1-5-18) va Administrators (*S-1-5-32-544) doc/ghi/xoa
icacls "%DATA_DIR%" /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" >nul
if %errorlevel% neq 0 (
    echo [WARN] Khong the thiet lap icacls tren "%DATA_DIR%".
)

echo [5/7] Dang ky va khoi dong Windows Service "%SERVICE_NAME%"...
sc create "%SERVICE_NAME%" binPath= "\"%SERVICE_DIR%\KidGuard.Service.exe\"" start= auto DisplayName= "KidGuard DNS & Watchdog Service" >nul
if %errorlevel% neq 0 (
    echo [ERROR] Khong the tao Windows Service "%SERVICE_NAME%".
    pause
    exit /b 1
)
sc description "%SERVICE_NAME%" "KidGuard local DNS filtering proxy, blocklist updater, and tray watchdog service." >nul
sc failure "%SERVICE_NAME%" reset= 86400 actions= restart/5000/restart/5000/restart/5000 >nul
sc start "%SERVICE_NAME%" >nul
if %errorlevel% neq 0 (
    echo [WARN] Dich vu chua khoi dong ngay; kiem tra lai trong Services hoac Event Viewer.
)

echo [6/7] Tao Scheduled Task "%TASK_NAME%" va Registry Run de khoi dong KidGuard.Tray khi dang nhap...
schtasks /create /f /tn "%TASK_NAME%" /tr "\"%TRAY_DIR%\KidGuard.Tray.exe\"" /sc onlogon /rl highest >nul
if %errorlevel% neq 0 (
    echo [ERROR] Khong the tao Scheduled Task "%TASK_NAME%".
    pause
    exit /b 1
)
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run" /v "KidGuardTray" /t REG_SZ /d "\"%TRAY_DIR%\KidGuard.Tray.exe\"" /f >nul 2>&1
if %errorlevel% neq 0 (
    echo [WARN] Khong the ghi Registry Run cho KidGuardTray.
)
schtasks /run /tn "%TASK_NAME%" >nul 2>&1

echo [7/7] Cau hinh DNS cac card mang dang ket noi ve 127.0.0.1...
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-NetAdapter | Where-Object { $_.Status -eq 'Up' -and $_.InterfaceDescription -notmatch 'Loopback' } | ForEach-Object { Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses '127.0.0.1' }" >nul 2>&1
ipconfig /flushdns >nul 2>&1

echo.
echo ============================================================================
echo Cai dat KidGuard thanh cong!
if not exist "%DATA_DIR%\firebase-admin.json" (
    echo [LUU Y] Hay dat tep firebase-admin.json vao "%DATA_DIR%\firebase-admin.json"
    echo         roi khoi dong lai dich vu "%SERVICE_NAME%" va KidGuard.Tray.
)
echo ============================================================================
pause
exit /b 0
