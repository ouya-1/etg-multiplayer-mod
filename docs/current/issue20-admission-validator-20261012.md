# #20 窄清单只读机器校验实现（2026-10-12）

## 本轮结论与所有权

基线 `ce1b08115262fce7f1be7d54b0426a8476bc6b49`；开工评论 [#20 / 231](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/20#issuecomment-231)。本轮把上轮人工准入事实落成**可运行的只读校验代码**，不是重新列清单，也不是删除授权。

- 唯一入口仍为 `tools/prune_local.ps1`，新增 `-ReviewManifest`。不自动盘点全部 `local/`。
- 真实样例 **7/7 项证据匹配、46,821 bytes**，状态 `REVIEW_ONLY`。这只表示受支持证据链匹配，**不是 approved-to-delete**。
- `ApplyPlan`（含空值、旧 schema、与 ReviewManifest 混用）仍优先无条件拒绝；实际删除 **0 文件 / 0 bytes**。
- 最终微型测试 137 项检查、40 个清单用例；另运行原有 43 项入口回归，未把断言数累计当验收进度。
- 祖先 junction 负控实际通过。目标文件符号链接创建不可用，负控**未覆盖**，不能计为通过。
- 未修改 AGENTS、存储摘要、产品/#17/#19 文件、旧 plan/manifest、正式 DLL 或游戏/存档/config；未部署或启动游戏。
- 本轮索引/提交/推送由主助手独占。Pi A **未执行 add/commit/push/stash/reset/rebase**；以下 7 个路径待主助手审核同步，不关闭 #20。

## 交付路径与调用

|路径|职责|
|---|---|
|`tools/prune_local.ps1`|唯一入口；新模式路由、模式冲突拒绝、结果及 Apply 禁用门|
|`tools/prune_local_admission.ps1`|窄 schema、路径/身份/Git/provenance/排除集合只读校验|
|`tools/prune_local_policy.json`|独立的历史策略拒绝范围及证据索引；清单不得覆盖|
|`tools/prune_local_sample.json`|3 个旧批次中 7 个真实候选的字面清单，不含历史原始内容|
|`tests/PruneLocalAdmission.ps1`|微型正负控、旧入口回归、身份及容量回执|
|`docs/current/issue20-admission-validator-20261012.md`|本报告|
|`docs/current/issue20-admission-validator-20261012.json`|机器可读结论、各轮容量与完整 SHA256|

`tests/test_prune_local.ps1` 保持未改。生成器 `tests/test_floor_readiness_native.ps1` 与 fixture 来源也未改、未执行。环境未提供可用的 `apply_patch` 可执行工具，实际使用逐段精确编辑/新文件写入，未自动重写他人工作。

在项目根目录使用已核实的 PowerShell **7.6.5**，禁用 profile：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tools/prune_local.ps1 -ReviewManifest tools/prune_local_sample.json
```

该命令仅生成新的 `local/prune-<timestamp>/result.json`。不要同时传 `-Before`；截止取自窄清单。历史大盘点仍使用显式 `-Before`，不与本模式合并。`REVIEW_REQUIRED` 也有结构化回执，调用者必须检查状态及 `approvedToDelete=false`，不能把进程成功返回当删除批准。

## 已实现的机器边界

### 范围、格式与路径

- 只认 `prune-admission-v1`；严格字段集合、值类型、大小写敏感枚举；拒绝重复 JSON 键、未知授权字段、旧 schema 和数组到标量的隐式强转。
- 最多 3 个**字面直接批次**、16 个文件；清单上限 128 KiB，证据单文件 2 MiB，有界读取。没有 glob，也不递归扫描 `local/`。
- 清单内部采用仓库相对 `/` 路径；正规化后仍须在项目下且目标必须属于指定 `local/<batch>` 直接文件范围。拒绝根外、点段、ADS、通配符、反斜杠、8.3 形式、设备名、尾点/空格、重复与大小写别名。
- 逐文件核 SHA256/长度；目标、保留证据、当前 Git 源及祖先均检查 reparse。读取前后元数据比较仅用于发现变化，不宣称消除竞态。
- 截止保持 `2026-10-12`，仅接受严格早于它的批次；不允许未来截止。没有为纳入当天 #17 活跃产物而放宽日期。

### 两种明确生成来源

1. **`result-log-crlf-v1`**：固定已人工审查的生成器路径与 SHA256、固定 Git 提交，限定 `ilOutput → il-test.log` 或 `compileOutput → real-api-compile.log` 及对应依据键。验证保留 `result.json` 完整身份与 `runnerSha256`，把字符串数组按 UTF-8 无 BOM、CRLF 和终止 CRLF 重建，逐字节身份必须与目标一致。
2. **`native-fixture-copy-v1`**：固定 `native-runner.fixtureCopy` 依据、fixture 名称及源路径；目标、保留结果的 `fixtureSha256`、当前源和固定 Git 提交的 blob 身份必须相符。

Git 校验只读解析本工具仓库的对象，计算实际读取字节对应的 Git blob SHA1，并同时使用清单里的完整 SHA256/长度。测试用 ProjectRoot 不得把 Git 来源换成自建伪仓库。生成器指纹来自上轮逐行审查，不把任意脚本自述当来源。

这些匹配证明**内容一致、来源符合支持的生成模式和 Git 身份**，不证明历史命令确实执行过、不证明清单作者拥有执行授权，也不自动推导“现行无消费者”。

### 排除集合与失败回执

`prune_local_policy.json` 独立记录 #5 旧拒绝范围、历史 `gitea-sync-test-*` 等真实策略证据及保守继承范围；`local/issue17-` 另有活跃排除。范围继承不等于其中每个文件都实际遭过拒绝，活跃排除也不伪装为沙箱拒绝。所有排除在目标读取前处理，测试仅提交合成清单，未对旧 BLOCKED 文件做实验。

未知/缺失/篡改/不支持均为 `REVIEW_REQUIRED`，每项给原因；安全根外等预检走 `BLOCKED`，不能安全落盘时只给标准输出回执。回执包含清单、策略、入口/助手、实际目标/保留/Git 源身份以及未解缺口；顶层与逐项 `approvedToDelete` 始终 false。

## 测试、失败与未覆盖项

输出目录均预先明确，不使用真实旧 BLOCKED 目标；没有产品编译、程序集复制或原生启动。

|轮次与目录 `local/` 下|检查 / 清单用例|结果与后续|
|---|---:|---|
|`prune-validator-tests-20261012-01`|93 / 27|当时范围 PASS；后续扩充类型/边界负控，不改写旧回执|
|`prune-validator-tests-20261012-02`|128 / 37|PASS；增加实物缺失、Git 不匹配、限长、不枚举 local 等|
|`prune-validator-tests-20261012-03`|134 / 39|已运行项 PASS；目标文件符号链接创建失败，该负控未运行|
|`prune-validator-tests-20261012-04`|137 / 40|最终已运行项 PASS；修复复制依据 `basis` 的数组强转，显式 `-SkipFileSymlink` 不重试不可用创建|

每轮都运行原 43 项入口回归，但这些与本轮检查都**不是实际删除验收**。最终命令：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tests/PruneLocalAdmission.ps1 -Output local/prune-validator-tests-20261012-04 -SkipFileSymlink
```

该目录现已存在；上式记录已运行命令，不要覆盖重跑。未来复测需另行明确新输出目录及容量。

关键负控包括：同长度篡改；目标和清单同改仍不等保留内容；缺字段/缺保留实物/错误哈希；生成器与 fixture 哈希数组；旧 schema/未知来源/未知批准字段；根外/ADS/尾点/反斜杠/重复/范围外；独立 denylist 与 #17 活跃排除；无效日期/未来截止；Git 提交不可用和实际字节不符；重复 JSON 键；5 字节限长夹具；两模式参数冲突；禁止 `Get-ChildItem` 后窄模式仍可运行；Apply 各变体优先拒绝；合成祖先 junction 拒绝。

已发现并修复的校验缺陷是类型强转和未充分有界的读取/模式边界，并逐轮补负控。没有把早期用例未覆盖这些缺陷说成当时已验证。第 03 轮目标符号链接创建异常只保存了 `UNAVAILABLE_NO_RETRY`，没有异常细节；不猜测具体权限原因，不将未运行的目标负控记为通过。最终测试支持显式跳过；以后新环境若运行创建失败，会保存异常类型和错误 ID。

## 真实样例与历史不变性

样例来自上轮 [逐文件准入报告](issue20-admission-20261012.md)，不是第二套宽泛清理计划。6 份日志全文由保留结果重建，另 1 份为当前 Git 可绑定的生成 fixture 副本。最终回执：

- `local/prune-20261012-200906-998/result.json`
- SHA256 `33473807F76CA750AF99FE42805A5AF3E62089FA1833B6F9EBD72EEA33CD7D85`
- `REVIEW_ONLY`，7 项 / 46,821 bytes；`approvedToDelete=false`、删除 0。

最终重新核对原三批次的 **33 文件 / 705,677 bytes**，长度和 SHA256 均未变；旧计划 SHA256 仍为 `0BEE0EF79ACFFE60E62C519130EDF57D7E9A71D7A16A3B0235594C5F109A7DB6`。未修改 #17 输入，故不重复发 #17 通知。

## 本轮输出容量与清理门禁

按普通文件逻辑长度计；不沿重解析目录量测。各轮测试结尾测量在写终端 `result.json` **之前**，所以同时列含回执的最终值，不能混算。

|输出范围|轮末清理前 → 后（不含终端回执）|含终端回执现存|
|---|---:|---:|
|测试 01|80 文件 / 120,824 → 同值|81 文件 / 150,597 bytes|
|测试 02|103 / 178,330 → 同值|104 / 218,121 bytes|
|测试 03|108 / 186,214 → 同值|109 / 228,085 bytes|
|测试 04|109 / 190,110 → 同值|110 / 233,002 bytes|
|真实样例首次 / 中间 / 最终回执|只读生成，没有清理尝试|各 1 文件，10,104 / 10,688 / 10,688 bytes|

新增上述输出起点为 0，最终 **407 普通文件 / 861,285 bytes**，另有 4 个合成 junction 未计逻辑字节；删除及回收均为 **0**。

- 最终微型夹具与真实回执：111 文件 / 243,690 bytes，供独立审查与定位负控。
- 已被替代的前三轮及前两次真实回执：296 文件 / 617,595 bytes；重复产物可退役，不以历史失败或 pin 永久保留。
- 各轮立即记 **BLOCKED / APPLY_DISABLED_REVIEW_REQUIRED**：当前代码门关闭，未调用任何替代删除 API，也未重试旧策略拒绝。这**不是本轮新遭到沙箱删除拒绝**，更不是清理完成。
- 新源码及两份轻量报告是待交付文件，另计，不混入上述 `local/` 测试输出。各轮精确输入/工具哈希保存在原 `result.json`，最终源码身份与回执哈希见本报告配套 JSON；不把旧回执改写为最终源码。

## 仍待独立执行评审

当前结果明确携带：没有静默窗口许可、打开句柄未知、文件 ID/硬链接数未核、没有稳定祖先/目标句柄、没有 TOCTOU 保证、未做执行/中断验收。日期和 #17 前缀不能代替全部现行消费者或必要回退审查。

未来若要解除执行门，必须另行审查真实策略排除集合与每项现行用途，确认维护者静默窗口，补文件 ID/硬链接/稳定句柄和竞态负控，设计执行前持久化 intent、逐文件结果、异常中断恢复及外部授权边界。应先单文件 canary，而非把本轮 7 项匹配批量当批准。本文**没有授权或实现这些删除步骤**。

## 待主助手审核同步

仅交付上表 7 个清理专用路径；`git diff --check` 已通过，交接检查时索引为空。他人的 #17/#19 修改保留在原处，未纳入本轮。请主助手核对这些源码 SHA256 与最终回执，再用 `tools/sync_gitea.ps1 -Paths <明确路径> -Message '... refs #20'` 审核提交、检查待推每个提交并核远端。本轮由 Pi A 提交 Issue 结论，不自行提交 Git，不宣称已同步、V48/原生通过或完整 Goal 完成。
