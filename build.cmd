@echo off
rem ============================================================
rem  HyperPane - Designed by Nadhim Al.riyami
rem  Builds HyperPane.exe with the C# compiler that ships inside
rem  Windows (.NET Framework 4.x). Nothing needs to be installed.
rem ============================================================
setlocal
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" (
  echo Could not find csc.exe in %FW%
  echo .NET Framework 4.8 is part of Windows 10/11 - check that it is enabled in "Windows features".
  pause & exit /b 1
)
taskkill /im HyperPane.exe /f >nul 2>&1
"%FW%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /nowarn:0649,0169,1998 ^
  /out:HyperPane.exe /win32icon:src\app.ico /win32manifest:src\app.manifest ^
  /resource:src\theme.xaml,theme.xaml /resource:src\logo.png,logo.png ^
  /lib:"%FW%\WPF" ^
  /r:System.dll /r:System.Core.dll /r:System.Xaml.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll ^
  /r:Microsoft.Web.WebView2.Core.dll /r:Microsoft.Web.WebView2.Wpf.dll ^
  src\*.cs > build.log 2>&1
if errorlevel 1 (
  echo BUILD FAILED - see build.log
  type build.log
  pause & exit /b 1
)
echo BUILD OK  -^>  %~dp0HyperPane.exe
if /i not "%~1"=="nostart" start "" "HyperPane.exe"
