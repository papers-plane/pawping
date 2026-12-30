# PawPing 里程碑交付规范

每次里程碑分别交付一个私人 Full-Review ZIP 和一个 Release-Candidate ZIP。前者能够离线审查，不等于离线自带工具链；后者不含开发资料。不得将这两个包或私人输入目录直接提交或发布。推送、安装、签名、发布均不在此脚本职责内。

## 1. 冻结和取证

1. 先读 [协作约束](../AGENTS.md)、[审查入口](../REVIEW.md)、[测试入口](../TESTING.md)。在独立开发分支用 `git status --porcelain -uall`、`git ls-files --others -i --exclude-standard`、`git worktree list` 核查目录。逐一确认构建输入被跟踪；缺少的必要文件先核查再提交，不从本地缓存随意补入。记录完整基线与目标 SHA、提交时区、产品版本、远端读取时间及同步情况。后续提交产生新 SHA 必须重打包。
2. 使用隔离配置完成 [构建](../DEVELOPMENT.md) 和无设备回归；分类保留失败、修复后和整合记录。保留命令、环境、开始时间、耗时、退出码、stdout/stderr、断言与跳过原因，不以通过数代替覆盖分析。真实环境、回环、模拟、源码推断分列；真实设备需另行授权。
3. 私人资料独立准备。脱敏后逐项审批文件路径和内容，检查图片、压缩容器、工作簿、代码和补丁；严禁密钥、真实配对、可用二维码、私人路径或会话、系统凭据、私有配置、安装缓存。只收可分发的必要运行资源和许可。测试截图须注明夹具；原型、正式实现、路线图严格分离。对照设计资产版本和缺失项，不伪造。

## 2. 输入契约

需要 Git、Python 3.12（仅标准库）、PowerShell 5.1+。运行入口 [package-review.ps1](../scripts/package-review.ps1) 和 [verify-review.ps1](../scripts/verify-review.ps1) 调用 [review_archive.py](../scripts/review_archive.py)。配置为仓库外的 UTF-8 JSON，以下是字段示例，省略部分条目，不能直接照抄占位值：

```json
{
  "base":"40 hex", "head":"40 hex", "baseBranch":"feature/base", "branch":"feature/milestone",
  "series":"R31", "reviewSeries":"R31-R4", "date":"20261231",
  "repository":"https://github.com/papers-plane/pawping",
  "version":"Windows 0.14.0-visual.4 / Android 0.13.1 (9)",
  "remoteStatus":"核实时间、分支、SHA 或未同步原因", "ignoredReview":"忽略项用途和排除原因",
  "materials":"material", "release":"rc",
  "labels":{"Program.cs":["监控","修正等待计数","P0-01"]},
  "sections":{"Review":"总入口","01-SOURCE":"项目快照","02-GIT-CHANGES":"差异及历史"},
  "versions":{"08-R4-PROTOTYPE":"实验版本"},
  "approved":{"START-HERE.md":"64 hex"}, "releaseFiles":{"WINDOWS.txt":"64 hex"}
}
```

- `materials`、`release` 相对配置文件；`approved` 与 `releaseFiles` 为各自目录内**人工批准的相对文件名 → SHA256**，不是递归通配符。示例：`(Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash.ToLowerInvariant()`。输入变更须重新审阅再更新哈希。不要将配置和审批清单写进源码。`labels` 逐个填写 `git diff --name-status -M BASE HEAD` 中的目标路径，删除用原路径；可从维护的缺陷台账导出，不根据行数猜测目的。`sections` 包含 Review 及每个顶层目录；`versions` 可覆盖每节版本。
- 私人材料根：START-HERE.md、PROJECT-STATUS.md、REVIEW-GUIDE.md、SOURCE-MAP.md。03-PRODUCT-AND-DESIGN 产品约束、验收及缺失；04-DEVELOPMENT-REPORTS 研发报告和 REQUIREMENT-TRACEABILITY.csv（需求编号、名称、原始需求、实现状态、文件、函数、测试、结果、证据、问题、建议），每项以证据为准；05-TEST-EVIDENCE 测试日志和索引；06-VISUAL-REVIEW 原图和 VISUAL-INDEX.md；07-R4-RESEARCH 调研和矩阵（含 CSV）；08-R4-PROTOTYPE 私人可复现实验源码、样本和负对照；09-ARCHITECTURE 保留与改造；10-NEXT-PLAN 里程碑和门槛；11-DEPENDENCIES-AND-LICENSES 依赖版本、来源、许可及重建步骤。用户验收、缺失测试、法律判断不能自动生成。项目阶段变化时同步调整目录和验证规则。
- 试用资料：使用已经核实的当前版便携 ZIP、安装 EXE、独立 parallel APK、说明、升级回滚 Markdown、第三方许可。脚本核对文件名和批准哈希，不生成签名，不证明产物一定由指定提交构建，仍须人工核实构建证据。

## 3. 自动归档与回读

```powershell
# 在源码根执行，配置文件和输出位于独立的资料目录；输出目录不得已存在
.\scripts\package-review.ps1 -Config ..\handoff\config.json -Output ..\handoff\out
# 从可信交接渠道取得对应完整 SHA256，两个包使用不同的新目录，逐个验证
.\scripts\verify-review.ps1 -Archive $zip -Sha256 $expected -Destination $newPath
```

脚本可传 `-Python` 指定可信解释器。也可直接 `python -I scripts/review_archive.py pack CONFIG NEW_OUTPUT` 或 `python -I scripts/review_archive.py verify ZIP NEW_DIRECTORY SHA256`。仅运行已独立核查的工具，不能用包内自带的脚本证明包自身可信。

- 自动核对提交、干净状态、版本、审批哈希、需求表结构、日志、链接和部分敏感模式。从 `git archive` 导出原始树并与所有 Git blob 精确比对；不支持子模块、符号链接或会改写内容的归档过滤器。自动生成差异、提交、统计、变更 CSV、清单与双包，不读取账号，不推送。日期名称由配置给出；同名输出不会被替换，失败的部分输出不可用于交付。默认上限 10000 项、512 MiB 解压内容，实际目标为 50 MB 内，超出时复核，不裁剪必要资料。
- `MANIFEST.json` 记录所有审查有效载荷，不自列且不列 `SHA256SUMS.txt`；后者覆盖清单和有效载荷，排除自身。试用包清单覆盖除自身外全部文件。外层 SHA256 通过独立可信渠道提供，不等于发行签名。验证器不执行压缩包里的文件；检查 CRC、大小、清单集合、路径、Markdown 常用内联链接，解到新目录再逐字节读取。模式筛查不是完整的隐私审计，仍需人工检查图片、链接目标、日志等。
- 在解出的 `01-SOURCE` 中从空 bin 构建 Windows，编译 Android 生产 Java；跑无设备套件、便携和隔离安装检查。补丁按可逆文本变更核实，二进制以快照为准。复核测试源码、资源、图片数量、敏感内容、遗漏、重复、接收方工具链。最终 ZIP 生成后的实测结果独立记录，不为把自身哈希写回包内而形成循环。最终公布两包大小与哈希、正式及测试/实验文件数、目标 SHA、同步结果和剩余限制。
