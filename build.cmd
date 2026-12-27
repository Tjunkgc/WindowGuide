@echo off
setlocal
cd /d "%~dp0"
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "KIND=winexe"
set "NAME=WindowGuide.exe"
if /i "%~1"=="test" set "KIND=exe"
if /i "%~1"=="test" set "NAME=WindowGuide.Tests.exe"
"%FX%\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:%KIND% /win32manifest:src\app.manifest /out:%NAME% /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:"%FX%\WPF\PresentationCore.dll" /r:"%FX%\WPF\WindowsBase.dll" src\*.cs
if errorlevel 1 exit /b 1
if /i "%~1"=="test" WindowGuide.Tests.exe --test
exit /b %errorlevel%
