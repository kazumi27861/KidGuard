@echo off
setlocal EnableExtensions EnableDelayedExpansion

:: ============================================================================
:: KidGuard Production Release Installer (Pre-built Single-File EXEs)
:: Run as Administrator. Supports optional /silent flag for Inno Setup.
:: ============================================================================

set "SILENT_MODE=0"
if /I "%~1"=="/silent" set "SILENT_MODE=1"

net session >nul 2>&1
if %errorlevel% neq 0 (
    echo [ERROR] Vui long chay install.bat voi quyen Administrator ^(Run as administrator^).
    if "%SILENT_MODE%"=="0" pause
    exit /b 1
)

set "SOURCE_DIR=%~dp0"
if "%SOURCE_DIR:~-1%"=="\" set "SOURCE_DIR=%SOURCE_DIR:~0,-1%"

set "INSTALL_DIR=C:\Program Files\KidGuard"
set "DATA_DIR=C:\ProgramData\KidGuard"
set "CACHE_DIR=%DATA_DIR%\cache"
set "LOGS_DIR=%DATA_DIR%\logs"
set "SERVICE_NAME=KidGuardService"
set "TASK_NAME=KidGuardTrayStartup"

if not exist "%SOURCE_DIR%\KidGuard.Service.exe" (
    echo [ERROR] Khong tim thay "%SOURCE_DIR%\KidGuard.Service.exe".
    if "%SILENT_MODE%"=="0" pause
    exit /b 1
)

if not exist "%SOURCE_DIR%\KidGuard.Tray.exe" (
    echo [ERROR] Khong tim thay "%SOURCE_DIR%\KidGuard.Tray.exe".
    if "%SILENT_MODE%"=="0" pause
    exit /b 1
)

echo [1/6] Dung phien ban KidGuard cu ^(neu co^)...
sc query "%SERVICE_NAME%" >nul 2>&1
if %errorlevel% equ 0 (
    sc stop "%SERVICE_NAME%" >nul 2>&1
    timeout /t 3 /nobreak >nul
    sc delete "%SERVICE_NAME%" >nul 2>&1
    timeout /t 2 /nobreak >nul
)
taskkill /f /im KidGuard.Tray.exe >nul 2>&1
taskkill /f /im KidGuard.Service.exe >nul 2>&1

echo [2/6] Copy file .exe dong goi san vao "%INSTALL_DIR%"...
if not exist "%INSTALL_DIR%" mkdir "%INSTALL_DIR%"
if /I not "%SOURCE_DIR%"=="%INSTALL_DIR%" (
    copy /Y "%SOURCE_DIR%\KidGuard.Service.exe" "%INSTALL_DIR%\KidGuard.Service.exe" >nul
    if %errorlevel% neq 0 (
        echo [ERROR] Khong the copy KidGuard.Service.exe vao "%INSTALL_DIR%".
        if "%SILENT_MODE%"=="0" pause
        exit /b 1
    )
    copy /Y "%SOURCE_DIR%\KidGuard.Tray.exe" "%INSTALL_DIR%\KidGuard.Tray.exe" >nul
    if %errorlevel% neq 0 (
        echo [ERROR] Khong the copy KidGuard.Tray.exe vao "%INSTALL_DIR%".
        if "%SILENT_MODE%"=="0" pause
        exit /b 1
    )
    if exist "%SOURCE_DIR%\uninstall.bat" (
        copy /Y "%SOURCE_DIR%\uninstall.bat" "%INSTALL_DIR%\uninstall.bat" >nul
    )
)

echo [3/6] Khoi tao thu muc du lieu va bao ve quyen "%DATA_DIR%"...
if not exist "%DATA_DIR%" mkdir "%DATA_DIR%"
if not exist "%CACHE_DIR%" mkdir "%CACHE_DIR%"
if not exist "%LOGS_DIR%" mkdir "%LOGS_DIR%"

if exist "%SOURCE_DIR%\firebase-admin.json" (
    copy /Y "%SOURCE_DIR%\firebase-admin.json" "%DATA_DIR%\firebase-admin.json" >nul
    echo       Da tu dong copy firebase-admin.json vao "%DATA_DIR%".
)

icacls "%DATA_DIR%" /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" >nul
if %errorlevel% neq 0 (
    echo [WARN] Khong the thiet lap icacls tren "%DATA_DIR%".
)

echo [4/6] Dang ky va khoi dong Windows Service "%SERVICE_NAME%"...
sc create "%SERVICE_NAME%" binPath= "\"%INSTALL_DIR%\KidGuard.Service.exe\"" start= auto DisplayName= "KidGuard DNS & Watchdog Service" >nul
if %errorlevel% neq 0 (
    echo [ERROR] Khong the tao Windows Service "%SERVICE_NAME%".
    if "%SILENT_MODE%"=="0" pause
    exit /b 1
)
sc description "%SERVICE_NAME%" "KidGuard local DNS filtering proxy, blocklist updater, and tray watchdog service." >nul
sc failure "%SERVICE_NAME%" reset= 86400 actions= restart/5000/restart/5000/restart/5000 >nul
sc start "%SERVICE_NAME%" >nul
if %errorlevel% neq 0 (
    echo [WARN] Dich vu chua khoi dong ngay; hay kiem tra lai trong Services.
)

echo [5/6] Tao Scheduled Task "%TASK_NAME%" de chay KidGuard.Tray khi dang nhap...
schtasks /create /f /tn "%TASK_NAME%" /tr "\"%INSTALL_DIR%\KidGuard.Tray.exe\"" /sc onlogon /rl highest >nul
if %errorlevel% neq 0 (
    echo [ERROR] Khong the tao Scheduled Task "%TASK_NAME%".
    if "%SILENT_MODE%"=="0" pause
    exit /b 1
)
schtasks /run /tn "%TASK_NAME%" >nul 2>&1

echo [6/6] Cau hinh DNS cac card mang dang ket noi ve 127.0.0.1...
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-NetAdapter | Where-Object { $_.Status -eq 'Up' -and $_.InterfaceDescription -notmatch 'Loopback' } | ForEach-Object { Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses '127.0.0.1' }" >nul 2>&1
ipconfig /flushdns >nul 2>&1

echo.
echo ============================================================================
echo Cai dat KidGuard thanh cong!
if not exist "%DATA_DIR%\firebase-admin.json" (
    echo [LUU Y] Hay dat tep firebase-admin.json vao "%DATA_DIR%\firebase-admin.json"
    echo         roi khoi dong lai "%SERVICE_NAME%" va KidGuard.Tray.
)
echo ============================================================================
if "%SILENT_MODE%"=="0" pause
exit /b 0
