# PawPeek R4.8 · Windows 桌面伙伴与 Android 提醒

这是 `feature/r48` 的有限试用源码快照，不是正式发布版。**尚未通过原版 Codex 与 Cherry Studio 同时各两个后台会话的日用验收。** 当前没有真实任务对照样本，不能据此判断提醒准确率。

| 来源 | 能观察到的信号 | 主要限制 |
| --- | --- | --- |
| Codex 桌面 | 接入后通过来源检查的提交、权限申请、停止和中断事件 | 不能补回存量；权限事件不等于仍在等待，停止不等于成功 |
| Cherry Studio | 查询授权范围内的 Agent 主会话执行及结构化交互 | 需要本人配对；原版网关要求局域网监听，Agent 授权范围大于监控所需权限 |
| Android 9+ | 可信局域网内的有序通知、去重与定向撤销 | 目前桌面仅投递已核实的 Cherry 问题与审批；无蜂窝推送、回复或审批功能 |

首次启动不启用采集或手机监听。小猫只打开本地列表，不能精确跳转原会话。不要将未观察到任务理解为没有待办。

## 构建和验证

在 Windows x64 的仓库根目录运行。桌面使用 .NET Framework 4.8，先将 `QR_DLL` 环境变量指向 QRCoder 1.6.0 的 `lib\net40\QRCoder.dll`。**使用 `r48\build.cmd`，根目录的旧构建入口不是本版产品。**

```bat
r48\build.cmd
r48\build.cmd test
mkdir captures
r48\bin\Checks.exe captures
r48\codex\build.cmd
r48\cherry\build.cmd
node --test r48\cherry\core.test.mjs
```

主程序为 `r48\bin\PawPeek.exe`。将 `r48\codex` 下的 `CodexHook.exe`、`hooks.example.json`、`Codex接入.txt` 复制到主程序旁；将 `r48\cherry\接入与证据.txt` 复制为主程序旁的 `Cherry接入.txt`。在主程序旁新建 `cherry` 子目录，放入 Node.js 24 x64 的 `node.exe`、对应许可证及 `r48\cherry\bin` 的 `monitor.mjs` 和 `THIRD-PARTY.txt`。分发时保留第三方许可。手机独立试签构建必须带 `--r48`。

- [Codex 钩子、来源限制与撤销](r48/codex/Codex接入.txt)
- [Cherry 配对、授权边界与只读查询](r48/cherry/接入与证据.txt)
- [Android 独立试用构建与验证](r48/android/Android.txt)

桌面控件、合成事件、内存协议和 JVM 替身测试不代表原版后台、真机或跨网端到端实测。请勿上传个人配置、会话、配对二维码、签名材料或本机日志。
