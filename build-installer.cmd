@echo off
rem HyperPane - Designed by Nadhim Al.riyami
rem Packages HyperPane.exe into a standalone Windows 11 installer (HyperPane-Setup.exe).
rem Requires the free Inno Setup 6:  winget install JRSoftware.InnoSetup
setlocal
cd /d "%~dp0"
call build.cmd nostart || exit /b 1
set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" (
  echo Inno Setup 6 was not found. Install it with:   winget install JRSoftware.InnoSetup
  pause & exit /b 1
)
"%ISCC%" installer\HyperPane.iss || (pause & exit /b 1)
echo.
echo Installer written to  %~dp0installer\Output\HyperPane-Setup.exe
pause
