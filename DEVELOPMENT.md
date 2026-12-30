# 从源代码构建 R3.1

先确认 `git branch --show-current` 与 `git rev-parse HEAD`。审查分支为 `feature/pp014-r31-stability`，直接基线 `1079faf8fffa30342d83e89ab94bdd7ae334e15d`。不必修改默认分支或覆盖任何现有工作目录。

## Windows

Windows 10/11 x64，系统 .NET Framework 4.8（含 Framework64 C# 编译器和 WPF UI Automation 程序集）。从可信的 NuGet 来源取得 QRCoder **1.6.0**，将 `QR_DLL` 指向其 `lib\net40\QRCoder.dll`。在仓库根目录打开 PowerShell，使用本机实际依赖路径：

```powershell
$env:QR_DLL = 'C:\deps\QRCoder.1.6.0\lib\net40\QRCoder.dll'
.\build.cmd
if ($LASTEXITCODE) { throw 'Windows build failed' }
.\bin\PawPing-0.14.0-visual.4.exe --test | Out-Host
.\build.cmd window-tests
.\build.cmd reliability
```

`build.cmd` 与配对工具共用 `WindowsSources.rsp` 显式列出源码，运行资源由各目标单独指定，不使用项目目录通配符；QRCoder 和运行图集内嵌。测试执行方式见 [TESTING.md](TESTING.md)。普通启动读取当前用户配置，可能恢复记住的监听；在隔离环境下使用 `--no-restore --settings` 可跳过本次恢复并进入设置，不会绕过单实例保护。

便携包：确认构建及回归通过后运行 `powershell.exe -NoProfile -File .\pack-windows.ps1`。只打包主程序、使用说明、第三方许可和清单，拒绝覆盖同名 ZIP；不签名或上传。

目录式安装器由 `SetupVisual.cs` 单独编译，不在主程序中。生成前检查目标文件尚不存在：

```powershell
$app = 'PawPing-0.14.0-visual.4.exe'
$out = 'bin\PawPing-0.14.0-visual.4-Setup-x64.exe'
if (Test-Path $out) { throw 'Choose a clean build directory' }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /target:winexe /codepage:65001 "/out:$out" /win32icon:PawPing.ico /win32manifest:app.manifest "/resource:bin\$app,$app" /resource:WINDOWS.txt,WINDOWS.txt /resource:THIRD-PARTY-NOTICES.txt,THIRD-PARTY-NOTICES.txt SetupVisual.cs
```

## Android

需要 Windows 上的 Node.js、JDK 17、Android SDK Platform 35 / Build-Tools 35 以及 ZXing core 3.5.3。以下变量分别为 JDK 根目录、Build-Tools 目录、`android.jar` 文件、ZXing JAR 文件；请先设好本机路径。

```powershell
node android/check.js $env:JDK17
node android/build.js $env:JDK17 $env:ANDROID_BUILD_TOOLS $env:ANDROID_JAR $env:ZXING_CORE
```

`android/build.js` 正常构建 `dev.pawping`，输出 `bin/PawPing-0.13.1-local.apk`。尾部加 `--parallel` 构建 `dev.pawping.multi`，独立安装、独立数据，不会迁移标准包的配对。脚本会在 `%LOCALAPPDATA%\PawPing\debug-signing` 建立或复用本地测试签名，不能与他人共享。不同签名不能覆盖原安装，不要为测试卸载日用版。

仅做静态审查不需要密钥、APK、网络监听或手机。不提交 `bin/`、调试签名、用户配置、配对文件或设计原件。新增运行依赖时同步核查 `THIRD-PARTY-NOTICES.txt`。

R3.1 可直接运行 `check-setup.ps1` 代替上面的手动安装器编译命令；该脚本先构建、再隔离安装、检查拒绝覆盖、载荷和自检，不要在已生成同名安装器后重复执行。新增测试目标和无 ADB 双回环见 [TESTING.md](TESTING.md)。
