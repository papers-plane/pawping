@echo off
setlocal
cd /d "%~dp0"
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%QR_DLL%" (
  echo Set QR_DLL to QRCoder 1.6.0 net40 QRCoder.dll 1>&2
  exit /b 2
)
if not exist bin mkdir bin
set "VERSION=0.14.0-visual.8"
set "TARGET=/target:winexe /out:bin\PawPing-%VERSION%.exe"
if /i "%~1"=="qr-tests" set "TARGET=/define:TEST_SANDBOX /target:exe /out:bin\QrRegression-%VERSION%.exe /main:PawPing.QrRegression QrRegression.cs"
if /i "%~1"=="window-tests" set "TARGET=/define:TEST_SANDBOX /target:exe /out:bin\WindowTests-%VERSION%.exe /main:PawPing.WindowTests WindowTests.cs"
if /i "%~1"=="reliability" set "TARGET=/define:TEST_SANDBOX /target:exe /out:bin\ReliabilityTests-%VERSION%.exe /main:PawPing.ReliabilityTests ReliabilityTests.cs"
if /i "%~1"=="smoke" set "TARGET=/target:winexe /out:bin\SmokeHost.exe /main:PawPing.SmokeHost SmokeHost.cs"
if /i "%~1"=="monitor-tests" set "TARGET=/define:TEST_SANDBOX /target:exe /out:bin\R31MonitorTests-%VERSION%.exe /main:PawPing.R31MonitorTests R31MonitorTests.cs"
if /i "%~1"=="surface-tests" set "TARGET=/define:TEST_SANDBOX /target:exe /out:bin\SurfaceTests-%VERSION%.exe /main:PawPing.SurfaceTests SurfaceTests.cs"
"%FX%\csc.exe" /nologo %TARGET% /platform:x64 /optimize+ /codepage:65001 /win32manifest:app.manifest /win32icon:PawPing.ico /resource:THIRD-PARTY-NOTICES.txt,Notices.txt @WindowsSources.rsp /r:"%FX%\WPF\UIAutomationClient.dll" /r:"%FX%\WPF\UIAutomationTypes.dll" /r:"%FX%\WPF\WindowsBase.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:"%QR_DLL%" /resource:"%QR_DLL%",QRCoder.dll /r:System.Security.dll /resource:Lake.png,Lake.png /resource:Motion0.png,Motion0.png /resource:Motion1.png,Motion1.png /resource:Motion2.png,Motion2.png /resource:Peek311.png,Peek311.png /resource:Sit320.png,Sit320.png /resource:Rest320.png,Rest320.png
exit /b %errorlevel%
