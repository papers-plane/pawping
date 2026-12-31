# Android 0.13.5 (13) / Windows R3.5

本轮协议、故障注入、隔离重跑与结果见 `r44/mobile/report.md`、`r44/mobile/before.txt`、`r44/mobile/after.txt`。测试主机只走回环，禁止真机。沿用下文 J/Z/Q 工具参数分别运行 `node android/check.js J`、`node android/pair-check.js --loopback J Z Q`、`node android/pair-check.js --loss J Z Q`。专用模拟器用 `python -I r44/mobile/avd.py --legacy <4391b0a 的 android 目录> --out <全新隔离目录>`；从模板仅复制硬件配置，不使用旧用户盘。不要将测试签名、测试夹具或运行目录作为安装交付物。

以下为历史基线记录，不代表本轮结论。

# Android 0.13.4 (12) 与 Windows R3.4 通知契约

## 协商与作用域

配对码不变。仅记住配对 PP2、固定服务端证书且 TLS 认证成功的连接能使用有序扩展。手机在原密钥行前加 `!3|`（区分于旧 Base64 首字符），电脑严格核对密钥；未收到握手确认时，手机为该 Peer 降级重连旧格式并显示提示。旧手机仍走原 WAIT/DROP 心跳协商；不支持再次提醒的定向旧端拒绝主动 R 并提示。更老的无定向 PP2 和临时 PP1 只能发普通通知，不提供防重承诺。存在升级过渡期：发生降级时未撤销的新版记录会保留，旧连接不会向错误设备执行新版撤销。按配对证书指纹区分代次，Android 仍校验活动槽位持有权，电脑从不把进程内 NoticeId 当作跨重启任务身份。

## 有序扩展

- 单写线程、每次一条在途。通知号 `x` + 15 位十六进制出生序号 + 16 位十六进制随机后缀；旧格式只接受 32 位小写十六进制，两类不混淆。序号使用本地受保护持久化账本 revision，发送前提交；可以有间隙，缺号不推断任何任务结论。每次联网先发送 `S3|证书代次|revision|1|数量|状态及令牌的逗号清单`（1 表示该代次的本地通知记录完整，不是所有 AI 任务都可见）。A 是进程内当前登记记录，U 是重启后未核实记录，D 是已明确登记待撤销记录。拒绝旧版次、错误代次、部分清单、数目不符和重复编号。空集合或缺失均不自动撤销。手机核对本代次数据库及 A 对应的系统通知，返回缺失 A、额外活动记录、U 数量；不上传正文，不把系统已划走当成处理成功。**比对全集、回传差异数量、仅显式 D 修复**，并不双向重建全部活动卡或清除孤儿。没有跨不同电脑共享送达状态。
- `N3|序号|W/R/U|令牌|应用|文字`：W 首发的序号必须等于出生序号；R 是主机用户启用且初次明确提交后的主动再提醒，新的序号、原通知卡；U 只对仍可见的活动卡做静默更新，预留接收能力，当前 Windows 没有主动发 U 的产品路径。`N3|序号|D|令牌` 定向撤销，D/R/U 序号必须大于出生序号。所有操作必须由当前 TLS 连接发送，严禁使用新序号包装同一次网络重试。未知写出不补发；D 允许新序号幂等重试，已在 Android 阶段持久化但未完成系统取消时可再次取消。
- Android SQLite v2 增量升级保留原表。每配对一条单调高水位；D 在一次事务内推进水位并移除该记录，晚到 W 序号不可能超过水位，R/U 也不能创建已撤销的卡。先落盘再调用系统，不重复响优先于崩溃后强行补推，崩溃窗口仍可能漏提醒。旧随机令牌无序，保留旧墓碑上限，不用简单超时。活动限 1024，系统已 32 条时拒绝新增。历史积压 16384 的旧端仍须升级改用新格式，旧墓碑不伪造出生序号。已遗忘证书的历史水位没有跨证书垃圾回收。
- Windows 满载和存储不可用区分。原请求仍有效且可发送，仅在账本恢复可用有空位后由新采样再评估，最多三次竞争补发；磁盘临时写失败在连接工作线程上限三次、间隔至少 15 秒再试，首次加载损坏或并发 revision 变化不覆盖。断电丢失未登记的 Blocked 不盲补，启动后需要新证据。手机系统拒绝不是本地账本满，不自动重试。证书更换不转移旧代次的撤销。

## 复测入口

源版本 6b4b82d 的 android 目录作升级源。沿用下文 J/B/A/Z/D/Q 参数与专用可丢弃模拟器约束。只运行本地 `PawPingTest`，端口 5580，`-read-only -no-snapshot`，禁止真机执行。先构建两个 APK，再串行运行：

```text
node android/check.js J
node android/pair-check.js --compile-only Q
node android/pair-check.js --loopback J Z Q
node android/pair-check.js J B A Z D emulator-5580 Q --legacy-source <6b4b82d的android目录> --previous-multi --screen-off
node android/check.js J D emulator-5580
node android/pair-check.js J B A Z D emulator-5580 Q --multi --scoped --normal-scoped --benchmark
node android/pair-check.js J B A Z D emulator-5580 Q --multi --scoped --normal-scoped --reboot-avd
```

Windows `build.cmd reliability` 运行新版本 ReliabilityTests。`CapacityRecovery` 包含真实满载回环、旧账本满载重开与独占文件锁模拟存储故障。JVM 用替身测试顺序、容量与失联。Android 的主动再提醒是测试宿主设置 Again，不能推断整个日用 UI 计时、铃声或用户可见性。真机项目见文末，未授权时不运行。

---

以下均为历史基线，不代表本轮复测。

# Android 0.13.3（versionCode 11）本轮增量

仅 PP2，握手和消息格式不变，非全量快照。服务线程持有槽位所有权锁后才读取 SQLite v1，以 SHA-256(配对证书 pin) + Windows 随机通知 token 为键。一个 token 必须只属于一个请求，DROP 无应用字段，不能防止同一发送端错误复用 token。标签保留 pc槽位:wait:token 兼容老通知。旧回调无权写入、更改或撤销；槽位暂停、忘记和复用仍执行原先用户操作对应的局部清理。数据库不含私钥、别名或文案，但含可关联的匿名标识，忘记后本版仍保留防重放记录。

- WAIT：先落 PENDING 后 notify，返回后置 POSTED 才回 ACK；通知权限拒绝会释放新预留。已提交且系统列表仍有对应卡片的重复 WAIT 回同等 ACK，不重复 notify。消失、撤销、提交结果不明则回事件拒绝位，不重发、不推断已解决。这也会抑制同 token 的主动周期性二次提醒；协议没有区分目的，宁可少一次也不因丢 ACK 重响。无手机重启重建、无对已划除卡片的自动重推。
- DROP：先持久化 DROPPED 后定向 cancel 再 ACK；掉线未收 ACK 由 Windows 重放；重复 cancel 幂等。先到 DROP 只阻止同令牌迟到，不声称用户回复。进程在 PENDING 或 DROPPED 后崩溃可能保留未知或残留状态，重连不按集合缺失推断撤销。
- 每指纹 1024 未撤销、16384 总记录（含墓碑）；系统活动通知达到 32 也拒绝新 WAIT，避免无声覆盖，厂商可能更低。达到总量后新 WAIT 关闭，已知记录仍可撤销，未知 DROP 被断链且可能导致重试阻塞。不按时间或 FIFO 淘汰；长期重度使用须增加双方认可的代际水位和压缩。测试的 1000 条只属 JVM 存储替身，不代表 Android 可同时显示 1000 条。SQLite 写入/读取异常由连接循环断链，不回虚假成功；锁内 IO 仍需低端机性能验证。

沿用下方构建和专用模拟器约束，升级源改 d15f605 的 android 目录。`--multi --scoped --normal-scoped --reboot-avd` 会先用测试扫码 Activity 建两台配对，再安装无夹具的 local 包执行双等待、重连和 AVD 重启。另跑 `--multi --scoped --normal-scoped --benchmark` 测试 20 次合成 WAIT 和 19 次在线 DROP，末次断开后持久化撤销再另起 Windows 测试进程。时间为 Windows 本地标记至 ADB 观察到 Android 通知列表变化，包括文件、轮询和进程耗时；不是声响、屏幕绘制、用户已看或物理网络用时。两组都要串行；`--benchmark` 单独一组，不替代基线检查。结果以本轮交付日志为准。

---

以下为历史基线，非本版复测结论。

# Android 0.13.2（versionCode 10）验证与边界

## 通知协议与限制

不改二维码、证书固定、配对密钥和 TLS。仅 PP2 在首次带编号的等待或重连补撤销前以 PING 协商：心跳 ACK 的标志位 8 仅在无事件时表示支持扩展；事件 ACK 的位 8 仍表示未提交通知。旧 Windows 只取心跳低三位。旧手机不宣告支持，新 Windows 继续原单应用消息并记录能力降级。PP1 无编号、无撤销、无系统提交详情。完成和测试继续原格式，不覆盖新版等待卡。

`WAIT|32位随机十六进制令牌|应用|短提醒`；`DROP|令牌`。每个显示标签为本机槽位 + wait + 令牌，权限和同一槽位的当前连接所有权须独立校验。重复提醒沿用令牌。明确暂停/移除手机中的电脑时清理该槽位，不清其他槽位。服务器按配对证书指纹和本地 NoticeId 维护每个监控实例最多 128 条内存记录，退役令牌收到撤销 ACK 才移除。重连仅同步已确认失效的差量，不重放等待、不按快照缺失批量清除。连续采样转工作中、稳定空闲或新等待才撤销；来源切换、暂停后身份不确定、采样中断、电脑退出/重启、队列表溢出、配对变化可能残留，不能保证手机缺失的有效通知被重建；长暂停不能证明之前请求是否处理。一次 ACK 在途，常规空闲时轮询 500ms，前一条超时或断线会延迟撤销。

已发送 = 写入 TLS；已接收 = 对端 ACK；已提交系统 = notify 返回且未拒绝；已显示仅测试中用系统活动通知列表验证存在，非用户看见；已处理/采纳无 AI 回执，不作认定。撤销 ACK 仅表示 cancel 调用返回。未增加手机授权、回复、读取会话或中转功能。

## 执行证据

- 真机 0，未授权，不调用物理设备。只读启动独立 PawPingTest（Android 35 x86_64，端口 5580，-read-only -no-snapshot，初始无 dev.pawping）。无实拍二维码，PairFixture 把进程内 QR 图经回环交 ZXing，非相机测试。两个独立 Windows 测试进程不代表两台物理电脑。
- JVM：ReminderStatus 12 项，Receiver 核心服务 22 项（Android、连接与存储为替身）；另有双 Windows 主机 + 真实 Java Link + TLS 回环 3 个检查点。APK local 和 parallel 均通过签名 v3 校验。parallel 包名 dev.pawping.multi，若已装同名旧试验包请勿覆盖；实测模拟器为 dev.pawping，未安装到用户手机。
- 模拟器 `--multi --scoped` 8 条 PASS：二维码图配对和通知、双电脑同 IP、后台同应用两条 WAIT 与断线 DROP 精确撤销（保留另一台）、Windows 重启及勿扰、正常 APK Keystore 恢复、合并完成与再次提醒、暂停一台另一台仍可用、改名和暂停持久化及删除隔离。断线由测试端重置 socket，不是物理 Wi-Fi。撤销用测试端显式 Retire，非真实 AI。首次与勿扰测试同时执行，前置 zen=2（期望 0）失败，两份日志输出交错，保留失败；串行重跑退出 0。

- 模拟器升级组 3 条 PASS：基线 d451de1 的 0.13.1（加测试扫码 Activity）首次配对、原地升级 0.13.2 正常 APK 后仍能免扫码发送、模拟器已进入 Asleep 再发送后系统存在通知。仅证明通知存在，不证明安全锁屏上可见、声音振动或后台长期存活。未重启 AVD。

- 模拟器 check.js 最终串行重跑退出 0：5 条 PASS（关闭权限、普通/勿扰两轮各核对后台活动通知和状态反馈）。模拟器合计 8+3+5=16 个通过检查点，不等于 16 个独立验收场景；重复运行 JVM 测试不重复计数。

## 复跑

只用于无用户数据、无配对、允许清空测试包的专用 PawPingTest 模拟器；脚本会改变其通知权限和勿扰模式，pair-check 结束清理测试包数据。以下参数均为本地绝对路径；J=JDK 17、B=build-tools 35、A=android-35/android.jar、Z=ZXing core.jar、D=adb.exe、Q=QRCoder 1.6 net40。必须串行，每次旧版升级测试从无包状态启动。

```text
node android/build.js J B A Z
node android/build.js J B A Z --parallel
node android/check.js J
node android/pair-check.js --loopback J Z Q
node android/pair-check.js J B A Z D emulator-5580 Q --legacy-source <基线android目录> --previous-multi --screen-off
node android/check.js J D emulator-5580
node android/pair-check.js J B A Z D emulator-5580 Q --multi --scoped
```

## 真机人工验收清单（全部待授权，记录机型/版本/时间、脱敏活动通知和实际视觉结果）

1. 空白测试机首次安装，先拒绝权限后开启，检查服务与提示，不覆盖用户包。
2. 相机扫描测试电脑二维码，确认双方连接；不要拍摄配对码或记录密钥。
3. 两台电脑分别配对，同应用同名任务均各有通知。
4. 原码重扫不能新增或替换；新证书视为新身份，必须显式选择替换。
5. 暂停/恢复/删除一台，另一台不受影响；替换成功保留别名，失败保留原记录。
6. 设置安全锁屏后接收通知，检查公开文案无电脑名、应用和任务；解锁后查看详情。
7. Home 后持续接收，检查前台服务、系统省电策略与厂商后台限制。
8. 断 Wi-Fi 后本地处理 A，保留 B；恢复原网后只撤销 A，不误报离线期间已送达。
9. 关闭通知权限及通道，核对电脑显示未提交，区分勿扰与无声。
10. 电脑处理后记录撤销延时、切换/未知不误撤；旧协议应提示降级。
11. 多条同应用等待、重复提醒和完成并发，检查互不覆盖及重复撤销无副作用。
12. 手机重启、应用重启、手动强停后重新打开分别检查，只恢复已启用配对。
13. 在专用设备上用同签名同包名从 0.13.1 升级，验证别名、暂停状态、配对及权限；独立包首次安装不能算原地升级。
