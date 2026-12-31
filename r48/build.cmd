@echo off
setlocal
cd /d "%~dp0.."
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not defined QR_DLL set "QR_DLL=%LOCALAPPDATA%\PawPing\tools042\qr\out\lib\net40\QRCoder.dll"
if not exist "%QR_DLL%" exit /b 2
if not exist r48\bin mkdir r48\bin
set "TARGET=/target:winexe /out:r48\bin\PawPeek.exe"
if "%~1"=="test" set "TARGET=/define:TRIAL_TEST /target:exe /out:r48\bin\Checks.exe /main:PawPing.Checks r48\Checks.cs"
"%FX%\csc.exe" /nologo %TARGET% /platform:x64 /optimize+ /codepage:65001 /win32manifest:app.manifest /win32icon:PawPing.ico /resource:THIRD-PARTY-NOTICES.txt,Notices.txt /define:R48 /r:System.Web.Extensions.dll r48\Board.cs r48\Mobile.cs r48\Desk.cs Character.cs Companion.cs PetBubble.cs DesktopSettings.cs Performance.cs Lan.cs Delivery.cs PhoneRequests.cs PairStore.cs /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:"%QR_DLL%" /resource:"%QR_DLL%",QRCoder.dll /r:System.Security.dll /resource:Lake.png,Lake.png /resource:Motion0.png,Motion0.png /resource:Motion1.png,Motion1.png /resource:Motion2.png,Motion2.png /resource:Peek311.png,Peek311.png /resource:Sit320.png,Sit320.png /resource:Rest320.png,Rest320.png
exit /b %errorlevel%
