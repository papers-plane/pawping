# R3.1 验证入口

基线 1079faf；本地分支 feature/pp014-r31-stability。先设 QR_DLL、JDK17、ZXING_CORE，Windows 交互桌面一次只跑一个窗口套件。测试只写临时配置，发本机测试通知，网络仅用回环。建议在仓库根目录、全新构建目录内执行：

```powershell
.\build.cmd
if ($LASTEXITCODE) { throw 'Build failed' }
.\bin\PawPing-0.14.0-visual.4.exe --test | Out-Host
if ($LASTEXITCODE) { throw 'Self test failed' }
foreach ($t in 'window-tests','monitor-tests','surface-tests','qr-tests','reliability') {
  .\build.cmd $t
  if ($LASTEXITCODE) { throw $t }
}
.\bin\WindowTests-0.14.0-visual.4.exe
.\bin\WindowTests-0.14.0-visual.4.exe --screens
.\bin\R31MonitorTests-0.14.0-visual.4.exe
.\bin\SurfaceTests-0.14.0-visual.4.exe (Join-Path $env:TEMP ([guid]::NewGuid().ToString('N')))
.\bin\QrRegression-0.14.0-visual.4.exe
.\bin\ReliabilityTests-0.14.0-visual.4.exe
.\smoke.ps1
node android/check.js $env:JDK17
node android/pair-check.js --compile-only $env:QR_DLL
node android/pair-check.js --loopback $env:JDK17 $env:ZXING_CORE $env:QR_DLL
.\pack-windows.ps1
.\check-setup.ps1
```

本机：主程序 91、WindowTests 192、三屏 24、监控 43、UI 导出 46、二维码 8、可靠性 9 组、smoke 4 组；Android 诊断 12、服务替身 19、配对编译 1、双主机回环 3。各程序退出码须分别核对。原测试中的自动亮码和仅本次生效两处预期已替换为主动亮码和写入失败必须还原，并保留正向显示、恢复保存检查。smoke 使用独立入口；无真实 AI、日用配对、系统热键或用户开机项。显示器 120/144/192 DPI 不等于热插拔。安装检查调用真实安装方法至临时目录而非点击安装 UI。物理 Android、真实通知、旧版同签名升级仍须复测。下文原记录保留供比较，不代表现状。

# R3 验证记录

测试对象：Windows `0.14.0-visual.3` 试用版及 Android `0.13.0` 源码。记录来自本轮开发与公开前检查，不代表每个新提交都已通过 CI。未提交个人桌面截图、临时凭据、配对码、设备标识或本地测试日志。

## 可复现入口

先按 [DEVELOPMENT.md](DEVELOPMENT.md) 构建。在隔离测试环境执行：

```powershell
.\bin\PawPing-0.14.0-visual.3.exe --test | Out-Host
.\bin\WindowTests-0.14.0-visual.3.exe
.\bin\WindowTests-0.14.0-visual.3.exe --screens
.\bin\ReliabilityTests-0.14.0-visual.3.exe
node android/check.js $env:JDK17
```

| 检查 | 已观察结果 | 证据边界 |
| --- | --- | --- |
| 主程序 `--test` | 91 项通过，含 126 组原面板和配对布局组合 | 状态机、提醒与布局回归，不是 AI 实际完成证明 |
| `WindowTests` | 182 项通过 | 显示真实测试窗口、发本机测试通知；含模拟 UIA 控件、临时配置、测试目录快捷方式、回环二维码；不注册全局热键 |
| `--screens` | 跳过，只有一块屏幕 | 不能据此确认多屏、混合 DPI 或热插拔 |
| `ReliabilityTests` | 9 组通过 | 含时间加速的七天模拟和回环 TLS 通信；不代表持续运行七天或手机实测 |
| Android `check.js` 无 ADB 参数 | 12 项诊断通过 | 编译及执行 Java 诊断测试，不涉及设备或 Android UI |
| Windows 实拍 | 192 DPI，六页深浅色、菜单、列表、两种额外姿态、最大化共 17 张，另有独立进程启动截图 | 独立临时配置的实际窗体，不是手机在线态或真实 AI 端到端验收 |
| 安装和打包 | 临时安装目录载荷一致、拒绝覆盖；安装与便携解压后自检通过 | 未执行真实系统安装或发布签名 |

## 异常与缺口

- 菜单切换曾因焦点变化提前关闭，现改为同窗切换。实拍遇外部遮挡时放弃采集并重试。
- 一次独立启动检查未命中目标窗口，随后两次通过。一次并行测试未检出临时启动快捷方式，之后隔离窗口套件连续三次通过。两项偶发现象根因未确认，应保留回归。
- `smoke.ps1` 的完整旧流程仍查找旧的「提醒设置」按钮，不适合作为 R3 新设置的通过条件。本轮未将该脚本计为通过。先用 `WindowTests.cs` 核对真实设置入口和高级面板。
- 尚未在第二台 Windows、真实手机或实际 AI 完整任务链路上完成本版验收；真实启动项、热键冲突、锁屏送达、系统通知音量也未验收。

## 人工复核建议

从空测试配置选择仅陪伴；依次连接两个来源，断开一个，再暂停、恢复并重启。验证断开的来源不再采样，另一来源不受影响。用两次短任务、一次长任务和一次等待分别检查前台、后台及离开后的去重。切换设置页应隐藏二维码，撤销才使旧凭据失效。

`android/check.js` 带 ADB 参数的测试和 `android/pair-check.js` 会安装测试应用、改变测试权限或清除测试应用数据。仅限独立、可丢弃的 `PawPingTest` 模拟器。不要对真实设备运行。禁止用测试授权控件、模拟回执或示意二维码代替正式验收。
