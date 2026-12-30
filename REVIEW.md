# R3.1 本地审查入口

当前目标是 `feature/pp014-r31-stability`，直接基线 `1079faf8fffa30342d83e89ab94bdd7ae334e15d`。核实当前 SHA、`git diff 1079faf HEAD`，Windows 0.14.0-visual.4、Android 0.13.1 (9)。先看 TESTING.md 新增入口和下方原审查清单；旧的文件行号、版本、命令只适用于 R3。R4 原型不在产品构建中。

# R3 只读审查入口

**不要只看默认分支。** 目标分支是 `feature/pp014-settings-r3`，基线为 `9f4ab48c59bbc694760c0b5a88e623aa8d39c072`。审查时先解析目标 SHA 并固定到该提交，避免分支移动导致行号变化。检查 `build.cmd` 中版本为 `0.14.0-visual.3`、`android/AndroidManifest.xml` 为 `0.13.0`，并确认存在 `SettingsSurface.cs`。如果无法查看源码，请说明访问限制，不能根据说明文档推断已实现。

## 直接交给审查者

> 请只读审查 PawPing 的 R3 开发分支。先给出实际读取的分支、提交 SHA、版本与检查过的关键文件。对照基线检查改动，再沿调用链核实与旧模块的交互。只报告有代码证据的问题，按影响排序；每项给出文件和行号、触发条件、预期与实际行为、用户影响、最小改法与回归方法。把确认的缺陷、潜在风险、已知未实现功能分开。未实际构建、未运行的项目要明确标注，不得以模拟测试当正式验收。不要改代码、发起 PR 或发布内容，不要请求真实凭据或用户对话。

## 建议顺序

1. **设置和来源隔离**：`Program.cs` 的 `StartPet`、`TogglePause`、`ResetSamples`，`Runtime.cs` 的 `StartMonitoring`，`SettingsSurface.cs` 的 `SwitchSource`、`ApplySurface`。仅陪伴、全部断开、单独重连、配置损坏或锁定、重启后，开关与实际采样是否一致？切页、丢焦、快捷键冲突及多 DPI 时是否还能恢复操作？
2. **提醒准确性**：从 `Monitor.cs` 的 `Round` 跟到 `Program.cs` 的 `ApplyReading`、`FlushCompletions` 与 `Reminders.cs` 的 `Pending`。信号中断、前台切换、合并窗口内新任务、关闭再打开开关时，是否误报、漏报、重复或重放旧通知？区分动画、气泡、系统通知和手机发送。
3. **用户数据与配对**：核对 `SettingsSurface.cs`、`PhonePanel.cs` 两条二维码路径的可见性和生命周期，`PairStore.cs`、`Lan.cs`、`Delivery.cs` 的存储、撤销、取消和回执语义。确认不会在未选择网络时新开监听、自动切换地址或把隐藏二维码当成撤销。
4. **Android 多电脑**：看 `android/src/dev/pawping/` 下的 `Receiver.java`、`SavedPair.java`、`Link.java`、`Alerts.java`。逐项检查同 IP 不同电脑、槽位复用、旧线程迟到、独立暂停或忘记、重启恢复和通知标识。确认标准版升级不丢失旧配对。
5. **桌宠与界面**：核对 `Character.cs`、`Companion.cs`、`Performance.cs`、`PetBubble.cs`、`SettingsSurface.cs`。检查无 AI 使用、拖动与摸头冲突、隐藏后计时器、穿透恢复、菜单关闭、设置存盘与资源释放。对照 [DESIGN.md](DESIGN.md) 区分界面缺口和功能错误。
6. **复现与覆盖**：检查 `build.cmd`、`android/build.js`、`WindowTests.cs`、`ReliabilityTests.cs` 和 [TESTING.md](TESTING.md)。列出关键未覆盖路径和可在本地安全复现的最小用例，不对日用设备操作。

## 本地定位

```sh
git rev-parse HEAD
git diff --stat 9f4ab48c59bbc694760c0b5a88e623aa8d39c072 HEAD
git diff 9f4ab48c59bbc694760c0b5a88e623aa8d39c072 HEAD -- Program.cs Runtime.cs Layout.cs android/src/dev/pawping/Receiver.java
```

同时阅读 [架构](ARCHITECTURE.md)、[待办](ROADMAP.md) 与 [审查约束](AGENTS.md)。不能访问私有原稿时，不对视觉一致程度作逐像素结论。
