@echo off
rem ============================================================
rem  HyperPane - Designed by Nadhim Al.riyami
rem  Safety net: makes Windows Explorer the default file manager
rem  again and removes every HyperPane shell registration.
rem  Only touches the current user's registry (HKCU). Run this if
rem  HyperPane.exe was deleted while "default file manager" was on.
rem ============================================================
reg delete "HKCU\Software\Classes\Folder\shell\open\command" /f >nul 2>&1
reg delete "HKCU\Software\Classes\Folder\shell\explore\command" /f >nul 2>&1
reg delete "HKCU\Software\Classes\Directory\shell\open\command" /f >nul 2>&1
reg delete "HKCU\Software\Classes\Drive\shell\open\command" /f >nul 2>&1
reg delete "HKCU\Software\Classes\CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}" /f >nul 2>&1
reg delete "HKCU\Software\Classes\Directory\shell\HyperPane" /f >nul 2>&1
reg delete "HKCU\Software\Classes\Directory\Background\shell\HyperPane" /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v HyperPane /f >nul 2>&1
if /i "%~1"=="silent" exit /b 0
echo Windows Explorer is the default file manager again.
pause
