@echo off
setlocal
cd /d "%~dp0"
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist bin mkdir bin
"%FX%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32manifest:app.manifest /out:bin\PawPing-0.2.exe /r:"%FX%\WPF\UIAutomationClient.dll" /r:"%FX%\WPF\UIAutomationTypes.dll" /r:"%FX%\WPF\WindowsBase.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll Monitor.cs Program.cs Layout.cs
exit /b %errorlevel%
