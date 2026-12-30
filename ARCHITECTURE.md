# R3.1 增量说明

仍为两个窗口来源。Round.RequestId 是本次观察的本地身份；HasRequest 在确认空闲和短暂重试期间维持待办。Probe.RefreshPet 根据当前集合刷新数量和首项，不能由补位路径发送通知。重置销毁旧引用，只保留同窗口同选中项同请求类别的去重提示。手动暂停是本进程内显式状态，与无来源自动停止分开。Pending 的过滤决定和五秒窗口供即时投影与可撤销派发共用。两处二维码显隐受同一连接实例约束；Android 0.13.1 的记住配对可经明确确认替换已暂停槽，认证后再落盘。测试入口不进正式构建；原架构如下。

# 两个窗口来源，一条提醒链路

## Windows 进程

- `Program.cs` 的 `Probe` 是主窗体，跨多个 partial 文件。`Runtime.cs` 的 `RunDesktop` 用当前用户会话的命名事件处理二次启动。无 `--panel` 时主面板启动后隐藏；`--settings` 可在首次启动直接打开六页设置。`--no-restore` 只跳过本次自动恢复配对。
- `Runtime.cs:Sampler` 为各来源安排独立的计时器和后台 UIA 读取，结果回到 UI 线程。重新启动采样会废弃旧票据；超时不代表结束。每个来源最多两个在途读取。
- `Monitor.cs` 从可识别的控件推断 `Signal` 和 `Prompt`，`Round` 保存一轮状态、请求类别和待发送记录。判断维度是选中的应用窗口，不是后端任务 ID。短暂中断可以恢复；从未知直接回到空闲不得报完成。
- `Program.cs:ApplyReading` 更新状态和展示，分别处理等待与完成。结束确认需连续空闲证据（至少三次、跨度至少四秒，采样间隔超过 3.5 秒重置）。`Reminders.cs:Pending` 负责短任务过滤后的去向、输入变化取消与合并等待。默认阈值为 30 秒任务、90 秒空闲，合并窗口为 5 秒。请求提醒不经过完成合并。

## 界面与配置

| 文件 | 职责 |
| --- | --- |
| `Companion.cs`、`Character.cs`、`Performance.cs` | 分层窗体、独立爪条、姿态、命中与动画时间轴 |
| `PetBubble.cs` | 欢迎、完成、等待与收起标记，检查原请求是否仍有效 |
| `SettingsSurface.cs` | 六页自绘设置、快捷菜单、按窗口列出的监工列表，以及新增偏好 |
| `Layout.cs`、`PanelArt.cs`、`PhonePanel.cs` | 原主面板、诊断、高级提醒、许可和配对管理 |
| `DesktopSettings.cs`、`Reminders.cs` | 位置和大小、原提醒规则、原子写入及登录快捷方式 |

正常配置位于 `%LOCALAPPDATA%\PawPing`。`desktop311.ini`、`reminders311.ini` 有旧版回退读取；`surface311.ini` 独立保存主题、来源、提醒开关及显示偏好。`pair.bin` 与旧版共用，不随版本回滚。测试用独立目录。

## 局域网与 Android

1. Windows `Lan.cs` 在明确选定的私有 IPv4 上监听，或恢复已保存的原网卡、地址和端口。PP1 为临时连接，PP2 可记住。Windows `PairStore.cs` 使用当前用户 DPAPI 保护凭据。二维码包含连接机密，隐藏不作废。
2. Android `Link.java` 校验证书指纹，通过 TLS 连接并认证；`SavedPair.java` 使用 Android Keystore 与 AES-GCM，槽 0 兼容旧配置。`Receiver.java` 按槽维护连接、退避、暂停与移除；`Boot.java` 用于启动恢复。`Main.java` 管理扫码和电脑列表。
3. `Delivery.cs` 跟踪排队、写入、已发、回执及取消等结果。未写出与写出后未知必须区分；不确定时不盲目重发。PP1 仅确认收到，PP2 还可反馈系统提交或限制。`Alerts.java` 和 `ReminderStatus.java` 处理通知与诊断。任何回执都不证明用户已读或听到声音。

当前协议是提醒通道，不是远程命令通道。测试夹具可产生虚构控件和回环消息，不能据此证明真实 AI 或真机闭环。
