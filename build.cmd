@echo off
setlocal
cd /d "%~dp0"
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%QR_DLL%" (
  echo Set QR_DLL to QRCoder 1.6.0 net40 QRCoder.dll 1>&2
  exit /b 2
)
if not exist bin mkdir bin
set "VERSION=1.0.0-rc.1"
set "TARGET=/target:winexe /out:bin\PawPing-%VERSION%.exe"
if /i "%~1"=="window-tests" set "TARGET=/target:exe /out:bin\WindowTests-%VERSION%.exe /main:PawPing.WindowTests WindowTests.cs"
if /i "%~1"=="reliability" set "TARGET=/target:exe /out:bin\ReliabilityTests-%VERSION%.exe /main:PawPing.ReliabilityTests ReliabilityTests.cs"
"%FX%\csc.exe" /nologo %TARGET% /platform:x64 /optimize+ /codepage:65001 /win32manifest:app.manifest /win32icon:PawPing.ico /resource:THIRD-PARTY-NOTICES.txt,Notices.txt Runtime.cs /r:"%FX%\WPF\UIAutomationClient.dll" /r:"%FX%\WPF\UIAutomationTypes.dll" /r:"%FX%\WPF\WindowsBase.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:"%QR_DLL%" /resource:"%QR_DLL%",QRCoder.dll /r:System.Security.dll Monitor.cs Delivery.cs Reminders.cs Program.cs Layout.cs PanelArt.cs PhonePanel.cs Lan.cs PairStore.cs Companion.cs DesktopSettings.cs
exit /b %errorlevel%
