@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "TEMP=%CD%"
set "TMP=%CD%"
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /optimize+ /debug- /r:System.Runtime.Serialization.dll /out:CodexHook.exe CodexHook.cs
set "rc=%errorlevel%"
popd
exit /b %rc%
