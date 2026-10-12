# Task C / Gitea #19：诊断日志取回工具安全加固与离线验收证据

> 冻结稿 · 2026-10-13（第二版：纳入主审独立复跑发现的两处真缺陷 → §2.8/§2.9、§4.5）
> **任务开始时基线** `23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`（首次基线，**历史保留**）；
> **收尾检查时 / 提交前**（2026-10-13，本地）HEAD / origin/main =
> `3a23bb8ac665c24ba10a716bcbce076402eddac6`（他人 `refs #14` 提交，**不含**本任务六个文件）；
> HEAD 会继续前移，**本行不是「永远是当前 HEAD」的声明**，提交后以 `git log` 为准。
> 实现与实测：DSH 本人完成，**无额外代理**、未使用子工作者或其他提供方。
> 本文件覆盖**整件 C 任务**（gzip 合同修复 → 边界修复 → runner 清理硬线 → 主审复跑返工），
> 不以最后一个返工回合替代整体交付。
> **本次收录范围**：下列 6 个文件（四个脚本 ＋ 本证据文档 ＋ 维护者提示词文档）的**离线合成层通过**；
> **真实服务整体验收未完成**（真实飞书通道 / 凭据归属 / 产品输出祖先 TOCTOU 均未验收，见 §7）。

## 0 冻结身份（四脚本 + 本文档）

| 文件 | 字节 | SHA256 | 角色 |
| --- | --- | --- | --- |
| `tools/diagnostic_log_core.ps1` | 32871 | `51156619B54817539065F4B0D78D1C94FF30CAA0697A1AD1B6E3A4E3E89CC0A2` | 解码/校验/取回主流程 |
| `tools/diagnostic_log_transport.ps1` | 15393 | `64C2FFBE2CC78F86AB4D70D738E32D25053EFF2EE377ACF03E7F85A077AA6E4F` | 传输边界/凭据/Dispose/错误分类 |
| `tools/fetch_diagnostic_log.ps1` | 1471 | `7185E5211048CBC451FCC2C3DC0A9C6EAE5576C4AB3647C8FCB3464F8292A715` | CLI 入口（本 Task 零改动） |
| `tests/test_fetch_diagnostic_log.ps1` | 127367 | `64E0EBCFCBC44E018CDE8529C49B0253DB04547EB4CAAF7F1A7FF407B4F16A5C` | 143 用例离线 runner（含 `-SelfCheck` 自检入口） |
| `docs/current/issue19-dsh-fetch-review-20261012.md` | 本文件 | 不写自哈希（内容即证据） | 中文证据 |
| `docs/current/DIAGNOSTIC_LOG_FETCH_PROMPT.md` | 随本次同步 | 不写自哈希（随证据同步） | 维护者提示词（本次收录第 6 个文件） |

上述三份产品脚本的哈希与 **19 轮（整套）**、**18 轮（`-SelfCheck` 自检）** 以及 **主审独立整套 021518** 的 `result.json` 内
`source_hashes` **逐字符一致**，即这两轮结果对应的正是本文冻结的源码
（均 `source_identity=STABLE`、退出码 0、`cleanup=CLEANED`）：

| 轮 | `result.json` | 字节 | SHA256 |
| --- | --- | --- | --- |
| 021518（**主审独立整套**，外部回执，§0.2） | `local\issue19-review-20261013-021518\result.json` | 58181 | `CA8F129422A4452C8709CB0F35EE2E92DCB47DDE5344FBF38F0B8F5D88EA10A2` |
| 19（**整套冻结轮**，§2.12 修正后） | `local\issue19-runner-20261013-19\result.json` | 57049 | `9BCF0D24EF05311108BE3CBF85AFD1579A2184BA17F6EE8BD435C659C7794A95` |
| 18（**自检冻结轮**，142/0 + 跳过 1） | `local\issue19-runner-20261013-18\result.json` | 57090 | `DD3B4C13EAE38308CE54F1080FE05FE0F3F27D33B821AD5291E88C76B56BE948` |
| 17（自检中间轮：跳过项仍计入 `passed`，**已改**；保留） | `local\issue19-runner-20261013-17\result.json` | 53444 | `40E8B473D08F95A186941CD4235A814E1482A604B92B6F1EC88490221A3400C1` |
| 15/16（上一冻结对，被 §2.12 修正取代，保留） | `local\issue19-runner-20261013-15/16\result.json` | 53382 | `49D52408…` / `6397128A…` |
| 11（定点修正前**红轮**，作废） | `local\issue19-runner-20261013-11\result.json` | 53069 | `3C8AA259EF6956F8FA1863166A1EA0A391B9415DA33066B037ABDF9C94EDDD91` |
| 12/13（更早冻结对，已被 §2.11 取代，保留） | `local\issue19-runner-20261013-12/13\result.json` | 53383 | `3F55A3A3…` / `4BF1CDE1…` |

## 0.1 临时冻结声明与主审复跑契约（2026-10-13）

**冻结窗口（历史时点，逐轮登记）**：本声明写入时，下列四个实现/测试文件对 DSH **只读**，
当时允许继续改动的**只有本文档**——这是**当时**的窗口，**不代表全程只有本文档被动过**：

- **C2（2026-10-13）**：该 Dispatch **明确授权 4 份文档**（本文档 ＋ `DIAGNOSTIC_LOG_FETCH_PROMPT.md`
  ＋ `PROJECT_STATUS.md` / `NEXT_GOAL.md` 的 #19 段）；四脚本保持冻结；
- **C3（本轮的文档精校）**：授权范围**收窄为 2 份文档**（本文档 ＋ `DIAGNOSTIC_LOG_FETCH_PROMPT.md`），
  两个公共 current（`PROJECT_STATUS.md` / `NEXT_GOAL.md`）**本轮不动**；
- 若主审在复跑中发现需要改代码的真问题，按“先红后绿”另开一轮：届时本表整体失效，
  必须**重取哈希并整轮重跑**，不允许“只改一行还宣称同一冻结身份”。

| 冻结文件 | 字节 | SHA256 | 最后写入（UTC） |
| --- | --- | --- | --- |
| `tools/fetch_diagnostic_log.ps1` | 1471 | `7185E5211048CBC451FCC2C3DC0A9C6EAE5576C4AB3647C8FCB3464F8292A715` | `2026-10-12T11:55:45.0049275Z` |
| `tools/diagnostic_log_core.ps1` | 32871 | `51156619B54817539065F4B0D78D1C94FF30CAA0697A1AD1B6E3A4E3E89CC0A2` | `2026-10-12T17:01:09.8059503Z` |
| `tools/diagnostic_log_transport.ps1` | 15393 | `64C2FFBE2CC78F86AB4D70D738E32D25053EFF2EE377ACF03E7F85A077AA6E4F` | `2026-10-12T16:10:37.3701292Z` |
| `tests/test_fetch_diagnostic_log.ps1` | 127367 | `64E0EBCFCBC44E018CDE8529C49B0253DB04547EB4CAAF7F1A7FF407B4F16A5C` | `2026-10-12T18:06:27.3820214Z` |

**本轮解冻记录**：§2.11 修正后主审又静态审出同类夹具作用域错（3b 写死全局阻塞数，§2.12），
故**只解冻 `tests/test_fetch_diagnostic_log.ps1` 一次**；三份产品脚本（entry/core/transport）自 §0.1 起**未动过**。

**复跑契约（双方用同一口径）**

- 主审用**全新输出目录**：不得复用 01–19 任何批次，也不得覆盖 0113、015009、021518。
- 结束时回报的是**整轮事实**：真实退出码、`source_identity.status`、`source_hashes`、
  `cleanup.status` / `deleted_bytes` / `after_bytes` / `leftovers`、`%TEMP%` 残留计数。
- **不以用例数量（143）替代整轮结论**：143/0 只是条件之一；源身份、清理、退出码任一不达标，整轮不成立。

**一轮「通过」的最低不变式（六条全中才算，缺一作废）**

| # | 不变式 | 判据字段 |
| --- | --- | --- |
| 1 | 用例全绿 | `passed=143`、`failed=0` |
| 2 | 源身份未变 | `source_identity.status=STABLE`，且 `source_hashes` 与本表**逐字符一致**（含 runner 自身） |
| 3 | 夹具清干净 | `cleanup.status=CLEANED`、`after_bytes=0`、`leftovers=[]`、`links_removed` 与磁盘实际一致 |
| 4 | 退出码 0 | 调子 `pwsh` 后**紧接着**一行 `$exit = $LASTEXITCODE` 即真实退出码；父包装进程要外传须**显式 `exit $exit`**（**管道不改 `$LASTEXITCODE`**：主审 2026-10-13 实测 `… | Out-String | Out-Null` 后仍为 7，见 §2.8） |
| 5 | 无新增残留 | `%TEMP%\etgm-diag-fetch-*` 不新增；唯一允许存在的是主审旧轮 `f226fae8…`（59 文件 / 11445 B） |
| 6 | local 只多一个结果 | `local/<新批次>/` 下只有 `result.json` |

**旧记录保持原样（不改写、不倒填、不声称已清理）**

- 主审 0113 轮：`local\issue19-review-20261013-0113\result.json` = 52307 B
  `67F54B7A0E7AAFCC28663E49AA19311F38AFC6D2F3FDB8FF198E262CFC81ECBA`，
  `passed=138 failed=0`、`cleanup=BLOCKED`、`reason=本轮仍有 1 个子进程存活`（见 §2.8 / §2.9）。
- 该轮夹具残留 `…\Temp\etgm-diag-fetch-f226fae8f116413bb111ea33968d1d02` = 59 文件 / 11445 B，
  **保留不删、不搬、不倒填新探测到的进程 PID**（§2.9 已声明那是事后探测，原轮只留下「1 个子进程」计数）。
- 因此 0113 轮**无法**、也**不得**被后来的进程证据“补齐”。

## 0.2 最新独立回执（主审第三轮整套复跑 021518）

主审在**冻结身份不变**的四脚本上独立跑完整套（不带 `-SelfCheck`），已登记 **Gitea #19 comment286**。

| 项 | 值 |
| --- | --- |
| 结果文件（只读引用，不改写、不移动） | `local\issue19-review-20261013-021518\result.json` |
| 字节 / SHA256 | **58181** / `CA8F129422A4452C8709CB0F35EE2E92DCB47DDE5344FBF38F0B8F5D88EA10A2` |
| 用例 | **143 / 0**，`skipped_cases=[]`、`skipped=[]` |
| 退出码 | **0** |
| 源身份 | `STABLE`；`at_bind` = `at_load` = `at_end`，四份哈希与 §0 冻结表**逐字符一致** |
| 夹具 / 清理 | 夹具根 `…\Temp\etgm-diag-fetch-dd14d3c4895e48b6855647a8c2855496`；65 文件 / **12587 B → 0**、`leftovers=0`、`links_removed=1` |
| 子进程门禁 | 基线 1 个（真实 `conhost.exe`，命令行不可读 0 个）；身份复核一致 1 个、**阻塞 0 个** |
| Temp 复查 | 该夹具根收尾后不存在；`%TEMP%\etgm-diag-fetch-*` 仅剩 0113 的 `f226fae8…`（保留证据） |

**本轮独立回执接受的覆盖层**：离线合成取回链路（gzip 单成员合同、UTF-8 上限、JSON 深度、错误码白名单、
`Dispose` 分类、撤回语义、输出根校验、runner 清理硬线、源身份三段绑定）。

**未接受、也不得据此宣称的**：真实飞书网络 / 真实 `Secret` / 真实凭据子进程 / 上传与撤回调用；
产品输出根「核验 → `CreateDirectory`/`File.Open`」的祖先 TOCTOU（§7）。**#19 与整体 Goal 均未关闭。**

冻结身份（供提交审查，详见 §0）：`tools/fetch_diagnostic_log.ps1` 1471 `7185E521…`、
`tools/diagnostic_log_core.ps1` 32871 `51156619…`、`tools/diagnostic_log_transport.ps1` 15393 `64C2FFBE…`、
`tests/test_fetch_diagnostic_log.ps1` 127367 `64E0EBCF…`。
## 1 范围与硬约束

- **只离线**：零真实飞书网络、零真实 Secret/凭据、零上传/撤回/轮换；`AllowNetwork` 不是本任务的授权。
- 不实施游戏 UI 入口、不动 `WireSession`/`run`/`epoch`/玩法、不部署、不启动 EtG、不动正式插件/存档/配置。
- 不 commit / 不 push / 不关闭 #19；不声称上传功能或整个 Goal 完成。
- 未改他人**仓库内**文件、未触碰他人独占的仓库范围（反射、Rooms、#14 清单、`src/` 下他人改动）。
  **但发生过一次 `%TEMP%` 手工越界删除**：按共享前缀 `etgm-*` 过滤时删掉 **#14 的 10 个
  `etgm-issue14-partial-<GUID>` 探针（各 24 B，共 240 B）**——详见 §6.1。
  **不得**据此写「完全没碰过别人的东西」；也不能拿主审 `143/0` 给这次删除背书。

## 2 十三项修正：按性质分三类（产品/行为缺口 5 · 测试与夹具错误 5 · 非红绿 3）

> **分类口径与 §9 视角① 一致**：本节只标注每项的**性质**，**不改写任何红/绿与失败记录**。
> 历史失败回执（0113 exit 1、015009 142/1、11 轮 140/3、04 轮源身份变更）一律保留、不清零。

| 分类 | 小节 | 性质 |
| --- | --- | --- |
| **① 产品/行为缺口 5** | §2.1–§2.5 | 修的是 `core.ps1` / `transport.ps1` 的**实际行为**，先红后绿 |
| **② 测试/runner 与夹具错误 5** | §2.8–§2.12 | 同样先红后绿，但**属测试工具与夹具，不是产品安全漏洞** |
| **③ 非红绿 3** | §2.6 / §2.7 / §2.13 | 注释纠正 2 ＋ 报告字段结构登记 1；无“红例 → 修 → 绿”闭环，产品行为未变 |

### 2.1 gzip「单成员」合同可被伪造 trailer 绕过（核心缺口）

- **缺口**：`Gunzip` 只检查 `FLG=0` 的 gzip 头并用包内 trailer 自行算 CRC32/ISIZE
  （`tools/diagnostic_log_core.ps1:181-214` 区段）。gzip trailer 是**明文、未经认证**的：
  拼接包的**首成员 trailer 就在包里可见**，把末成员 trailer 伪造成首成员内容的 CRC32/ISIZE 即可骗过校验。
- **红（实测）**：伪造 57B 双成员包被接受 —— `BYPASS => ACCEPTED out=12 text='REAL-PAYLOAD'`。
  两条红例在修复前必须失败：`gzip-forged-trailer-multi-member-rejected`
  （`tests/test_fetch_diagnostic_log.ps1:1101`）、`gzip-forged-trailer-no-recall`（`:1138`，端到端断言
  `stage='decode'` 且 `Recall` 调用次数为 0）。
  零成本前导成员：20B 空 gzip 成员 hex = `1F8B080000000000000303000000000000000000`。
- **修**：删除自写扫描器，改用**标准 `DeflateStream` + 逐字节受控输入流**：
  - `internal sealed class SegmentReader : Stream`（`core.ps1:108-143`）：每次 `Read` **最多交付 1 字节**，
    每 1024 次请求检查取消与 30s 超时（抛 `DIAG_DECODE_CANCELLED` / `DIAG_DECODE_TIMEOUT`）；
  - 判据 **(B)** `if (seg.Consumed != dataEnd-dataStart) throw DIAG_GZIP_INTEGRITY`（`:196`）——
    解压必须恰好消费完整个 deflate 段；
  - 判据 **(C)** `if (seg.EofReads != 0) throw DIAG_GZIP_INTEGRITY`（`:199`）——
    正常流不得读出 EOF（截断流会静默返回，实测抓过这个坑）。
- **绿**：`gzip-single-member-still-accepted`（`:1155`）正控仍成功且 `Recall='api-accepted'` 恰 1 次；
  伪造包端到端在 `decode` 阶段被拒、零撤回。相关红/绿例共 7 条（伪造 trailer×2、空首成员、多成员绕过、
  双非空成员、成员后多余字节、单成员正控）。

### 2.2 `body.content` 上限按 UTF-16 计数，放行量可达标称 3 倍

- **红**：`$msg.body['content'].Length -gt 16384` 用 UTF-16 code unit 计数；CJK 一个字符记 1 却占 3 字节。
  实测 6000 个 CJK：`.Length=6047 < 16384`，UTF-8 字节 `18047 > 16384` —— 与传输层按字节的语义不一致。
- **修**：`core.ps1:373` → `[Text.Encoding]::UTF8.GetByteCount([string]$msg.body['content']) -gt 16384`。
- **绿**：`body-content-limit-is-utf8-bytes-not-utf16-units` 断言失败阶段为 `message`
  （该校验早于 download/decode），错误码 `DIAG_BODY_CONTENT`。

### 2.3 JSON 深度：C# 32 / PS 24 的交叠区把错误分类搞错

- **红**：C# `JsonDocumentOptions.MaxDepth=32`、PS `ConvertFrom-Json -Depth 24` →
  深度 25–32 先过结构校验、再在 PS 抛错，被归成传输失败。
- **修**：`core.ps1:165` → `MaxDepth = trusted ? 24 : 16`（按**较严格**的 24 对齐，未放宽）；
  `tools/diagnostic_log_transport.ps1:190-192` 增加类型映射：
  `JsonException → DIAG_JSON_STRUCTURE_LIMIT`；`InvalidDataException` 且消息命中白名单 → 该码，否则 `DIAG_JSON_PARSE`。
- **绿**：`trusted-json-depth-aligned-strict-24`。实测深度 26 抛的是
  `System.Text.Json.JsonReaderException`，消息是英文 .NET 文本、**不含 `DIAG_` 前缀**，
  只按字符串匹配必然降级 —— 必须靠类型映射，实测映射到 `DIAG_JSON_STRUCTURE_LIMIT`。

### 2.4 错误码「伪白名单」：长得像 `DIAG_*` 就放行

- **红**：`core.ps1` 原用 `-cmatch '\ADIAG_[A-Z0-9_]+\z'` 判定稳定码 → 任意捏造码可直达调用者。
- **修**：改为对三份工具源码 `DIAG_[A-Z0-9_]+` 字面量的**穷举**集合，
  `HashSet[string]`（`StringComparer::Ordinal`）共 **52 个码**（`core.ps1:266-283`），
  未知内部异常一律泛化为 `DIAG_OPERATION_FAILED`。
- **绿**：`error-code-whitelist-is-exhaustive-not-pattern` —— 伪造
  `DIAG_TOTALLY_MADE_UP_BY_ATTACKER` 必须归 `DIAG_OPERATION_FAILED`。
  独立核对：`transport` 用到的 12 个码、`entry` 用到的 2 个码**全部**在 52 码白名单内，白名单外集合为空。

### 2.5 Dispose 并发被误报成「网络坏了」

- **红**：并发 `Dispose` 时 .NET 抛 `ObjectDisposedException`，其消息随资源类型而异；
  原实现只比字符串 `'DIAG_TRANSPORT_DISPOSED'` → 被降级成 `DIAG_TRANSPORT_FAILED`。
- **修**：`transport.ps1:179-183` 沿 `InnerException` 链按**类型**判定
  `if ($probe -is [ObjectDisposedException]) { throw 'DIAG_TRANSPORT_DISPOSED' }`；
  `:128` 释放后入口直接给稳定码，绝不泄露 .NET 原文。
- **绿**：`disposed-client-in-flight-maps-to-disposed-not-failed`、`repeated-dispose-idempotent`
  （重复 Dispose 幂等、取消进行中零副作用）。

### 2.6 Authenticate 缺 `Code`：纠正不实注释（本轮）

原注释称「缺 Code 时若放行会退化成把未认证当已认证」。**实测否证**：

| 步骤 | 实测结果 |
| --- | --- |
| (a) 现有显式检查 | 抛 `DIAG_TRANSPORT_RESPONSE`（稳定码） |
| (b) 去掉该行后访问 `$r.Code`（`Set-StrictMode -Version Latest`） | 抛 `System.Management.Automation.PropertyNotFoundException`：`在此对象上找不到属性“Code”。请验证该属性是否存在。` |
| (c) 该消息是否在 52 码白名单 | **否** |
| (d) 外层白名单映射结果 | `DIAG_OPERATION_FAILED`（泛化失败） |

结论：**不存在「缺 Code 就被当成已认证」的路径**，真实退化是泛化失败。
显式抛 `DIAG_TRANSPORT_RESPONSE` 的价值是保住稳定分类，注释已按此改写（`core.ps1:249-253`）。

### 2.7 `core.ps1` 结尾注释「local 当前 Apply 门禁关闭」已过时（本轮）

- **纠正**：`core.ps1:455-456` → 「本工具不自行删除任何文件：local 清理唯一入口是
  `tools/prune_local.ps1` 的 schema 3 两段式（PrepareManifest → ApplyPlan + ApprovePlanSha256 + ConfirmQuiescent）」。
- **依据**：`AGENTS.md` 存储清理规则 —— #20 执行边界经真实 NTFS 合成正负控及中断验证后，
  **已启用**独立 schema 3 两段式。

### 2.8 真 `finally` 读未初始化的 `$script:bodyException`：整轮作废（主审独立复跑发现）

- **红（主审 7.6.6 全新进程）**：`local\issue19-review-20261013-0113\result.json`
  （52307 B，`SHA256 67F54B7A0E7AAFCC28663E49AA19311F38AFC6D2F3FDB8FF198E262CFC81ECBA`，**不改写**，
  #19 comment275 已登记）记着 `passed=138 failed=0 source_identity=STABLE`，但进程**退出码 1**，stderr：
  `test_fetch_diagnostic_log.ps1: The variable '$script:bodyException' cannot be retrieved because it has not been set.`
- **根因**：`core.ps1` 打开 `Set-StrictMode -Version Latest`；收尾读 `$script:bodyException`（旧 `:1196`）时，
  该变量只在 `catch` 里赋过值，正常路径下**从未赋值** → 读变量本身抛错，把真实结论盖掉。
- **我此前的错误读法（已纠正，机理也一并纠正）**：01–06 轮报的「退出码 0」**不是**管道改写了
  `$LASTEXITCODE`——主审 2026-10-13 纯内存实测：`& pwsh7 -NoProfile -Command 'exit 7' | Out-String | Out-Null`
  之后 `$LASTEXITCODE` **仍是 7**，仓库输出 0 B；**管道不改这个变量**。
  真实原因是我**没有紧接调用读取它**、也没有把该值向外 `exit`，外层包装进程最后一条语句成功即返回 0。
  **正确契约**：`& $pwsh -NoProfile -File <脚本> <参数>` 之后**紧接着**一行 `$exit = $LASTEXITCODE`；
  父包装进程要把结论外传必须**显式 `exit $exit`**，阅读者才看得到真实退出码。
  07 轮红复现用这个契约得到 **exit=1** 与同一行报错。
- **绿**：`:253` 在 `try` 之前显式 `$script:bodyException=$null`；机器判据
  `strictmode-inflight-variable-initialized`：全新 `pwsh -NoProfile -File` 三脚本正负控——
  显式初始化 + `$ErrorActionPreference='Stop'` → **0**；未初始化 + `EAP=Stop` → **1**；
  未初始化 + 默认 EAP → **0**（该 StrictMode 错误默认只是非终止错误）。
  致命性来自 `EAP=Stop` 这一点被单独钉住，避免把机理讲错。

### 2.9 子进程门禁把基础控制台宿主当消费者：误 BLOCKED + 夹具残留（主审独立复跑发现）

- **红**：同一轮收尾 `cleanup.status=BLOCKED`、`reason=本轮仍有 1 个子进程存活`、
  `deleted_bytes=0`、`after_bytes=11445`、`leftovers=59`；
  Temp 残留 `…\Temp\etgm-diag-fetch-f226fae8f116413bb111ea33968d1d02`（11445 B / 59 文件，**本轮保留，不删不改**）。
  旧判据只数 `ParentProcessId=$PID` 的子进程数，**计数 ≠ 消费者**。
- **事实（主审只读证据，独立于该轮）**：本机新 exec 的 `pwsh` **自带**一个基础控制台子进程——
  `conhost.exe`，父进程开始 `17:14:15.3683137Z`、子进程创建 `01:14:15.379901+08`，
  `ExecutablePath C:\WINDOWS\system32\conhost.exe`，未运行测试、写文件 0 B。
  **该 PID 是事后单独探测所得，原失败轮没有记录子 PID，所以不倒填进原轮证据**（原轮只留下「1 个子进程」这个计数）。
- **绿**：改成**基线身份复核**（设计见 §4.5）：生成夹具**之前**采基线快照，收尾重新采一次逐条复核，
  只有基线身份完全一致且不引用夹具根的进程才放行；新增/身份不符/镜像不可复验/引用夹具根一律 BLOCKED，
  **不按进程名豁免**，记录里**不含命令行原文**。

### 2.10 未知的引用证据被降级成“安全”：门禁把没见过的情况当放行（主审点名，定点修正）

- **缺口（真实代码路径）**：`Get-DiagnosticChildGateVerdict` 里 `$refs` 初值 `$null`，
  只有 `$References` 里**确实存在**该 pid 才赋值；判据写成「`$refs -eq $true` 才阻塞，其余走 `else` 放行」。
  于是**引用表缺键、显式 `$null`、非布尔值**三种“未知”全部落进 `else`，
  还被写成理由“命令行不引用夹具根”——**未知被降级成安全**，与「新增/未知仍 BLOCKED」的边界冲突。
  收尾构造引用表时（现在 `:1525-1534`）也把「CIM 没给 `CommandLine`」显式写成 `$null`，正好喂给这个宽松分支。
- **红（11 轮，140/3，退出码 1）**：真实子进程 + 基线身份一致 + 引用表缺键 →
  实际被判 `baseline-identity-match`（放行）；合成控制里缺 `reference_evidence` 字段、源码钉子报
  “门禁源码不得只拒绝 `$true` 而把 `null`/缺键当安全”。
- **绿（12/13 轮，143/0）**：改为**显式证据**判据——
  只有「引用表命中该 pid + 值是布尔 `$false` + `CommandLine` 可读」三者同时成立才放行，理由里写明
  “命令行**已读且明确不引用**夹具根”；新增两个独立阻塞分类：
  - `commandline-reference-unknown`（缺键 / 显式 `$null` / 非布尔；记录 `reference_evidence`
    为 `unknown-missing-key` / `unknown-read-failed` / `unknown-non-boolean`）；
  - `commandline-unreadable`（`commandlineReadable` 不是 `$true`，含缺省 `$null`）。
  放行理由不再出现“不引用夹具根”这种**对未知的断言**；源码钉子禁止
  「只拒绝 `$true`、其余默认安全」的写法回来。
- **不按名字豁免**：新出现的同名 `conhost.exe` 仍 `new-since-baseline` 阻塞；
  系统进程命令行不可读时**阻塞而不是豁免**（主审机器上自己的 `conhost` 镜像/命令行可读，故 12/13 轮放行分支成立）。

### 2.11 真实子进程控制用“全局阻塞数”断言：被环境基线条数污染（主审 015009 轮发现，142/1）

- **红（主审独立复跑）**：`local\issue19-review-20261013-015009\result.json` =
  54553 B `591F55B7FA7E22C1F87F4AF620E9B9D42C5D2353EFE89C5B109B86A8A0AAEB41`、PS 7.6.6、
  **142/1**、退出码 1、`source_identity=STABLE`、`cleanup=CLEANED`（12587 → 0，`links_removed=1`），
  唯一失败 `process-gate-real-child-identity-and-blocking`：引用夹具根的子进程必须阻塞。
- **根因（测试夹具缺陷，不是产品缺口）**：该控制里真实快照含**两个**子进程——
  环境宿主 `conhost.exe`（该机基线 1 个，pid 13000，命令行可读）与自控 `pwsh`；
  而 `$refsTrue` 只给受控 `pwsh` 一项引用证据。严格未知门禁**正确地**把没有证据的 `conhost`
  也判为 `commandline-reference-unknown` 阻塞 → 全局 `blocking.Count=2`，与断言里写死的 `-eq 1` 冲突。
  **产品门禁是对的，错在断言数了全局。**
- **修法（只解冻 runner；`core`/`transport`/`entry` 一字未动）**：
  1. 受控进程断言改为**按 pid 核验**：受控 `pwsh` 必须是 `baseline-references-fixture-root` 且阻塞；
  2. 其余子进程逐个断言必须是 `commandline-reference-unknown` 且阻塞；
  3. 全局阻塞数改为 `1 + 未提供证据的子进程数`，并断言门禁不通过；
  4. 新增 3b 段**复现主审机器形态**：受控真实 `pwsh` + 一个合成“环境宿主”替身
     （本机 `conhost` 是继承不是子进程，故用替身补出该形态），只给受控 pid 引用证据时，
     环境宿主必须判未知阻塞、全局数必须为 2；
  5. 合成控制新增 (l) 项：两个基线一致子进程、只给一个引用证据 → 两条都阻塞、全局数 2。
- **绝不为凑全局 1 放宽产品门禁**：`Get-DiagnosticChildGateVerdict` 的严格未知判据一行未改；
  “未提供引用证据 / 命令行不可读”的进程仍然一律 BLOCKED。
- **产品侧正面证据（来自主审这台机器）**：`cleanup.child_processes.records` 里
  `pid=13000 class=baseline-identity-match evidence=explicit-false` —— 即“真有 `conhost` 子进程”的机器上，
  基线身份复核 + 命令行已读且明确不引用，端到端**放行成功**；夹具 12587 → 0 已清。

### 2.12 3b 又写死全局阻塞数：机器形态下是 3 不是 2（同类夹具作用域错，第二次；主审静态审源码发现）

- **红复现（不跑整套；用 runner 自己的判据函数 + 主审机器形态的合成输入）**：
  把 runner 第 17–97 行的 `ConvertFrom-DiagCimTime` / `Get-DiagnosticProcessImageIdentity` /
  `Get-DiagnosticChildSnapshot` / `Get-DiagnosticChildGateVerdict` **原样抽出**，喂
  `children = [环境宿主 conhost(pid 13000), 受控 pwsh(pid 4242)]`，再照抄旧 3b 的构造
  `snap.children + envHost(pid 999999)` → 实测 **children=3、blocking=3**
  （`ctl=baseline-references-fixture-root`、`envHost=commandline-reference-unknown`、
  `machineHost=commandline-reference-unknown`），旧断言 `-eq 2` **必然失败**。
  本会话实测输出：`children=3 blockade=3 … RED-REPRODUCED: 现行 3b 断言 (-eq 2) 会失败，实际 3`。
  可复跑命令见 §8 第 6 条（复现“机器形态 = 3”，不依赖旧代码文本）。
- **根因**：3b 沿用上一条的写法——**对着“这台机器真实还挂着几个子进程”做全局计数断言**。
  主审机器基线本就含 `conhost + 受控 pwsh` 两条，再加合成 `envHost` 就是 3 条：
  全局阻塞数取决于机器，不取决于被测判据。
- **修法（两种构造都不依赖“基线为空”，并逐目标 PID 核验）**：
  1. **(i) 二元素显式构造**：`children = [受控真实 pwsh 记录, 一个合成环境宿主]` ——
     全局阻塞数必须**恰为 2**，并分别断言受控 pid = 引用阻塞、合成宿主 = 未知阻塞；
  2. **(ii) 机器真实形态**：`children = 真实快照 children + 合成环境宿主` ——
     期望数按**真实条数**算：`2 + 快照里除受控 pid 外的其他子进程数`；
     其余子进程**逐个**断言 `commandline-reference-unknown` 且阻塞。
- **产品门禁 `Get-DiagnosticChildGateVerdict` 一行未改**：未知 / 命令行不可读仍然一律 BLOCKED，
  不按进程名豁免，也不为凑常数放宽判据。
- **顺带把这类错变成一条命令即可暴露**：新增 `-SelfCheck` 自检模式，跳过 30MiB/128MiB 重负载用例，
  **7.4 s** 跑完其余 142 项 + 源身份 + 清理全链；跳过项单列 `skipped_cases` 且**不计入 `passed`**，
  用自检冒充整套回归是不允许的（两种运行都留档，见 §5.1 第五组）。
- **诚实边界**：worker 的 15/16 两轮 143/0 只说明**本机基线 0 子进程**这一形态成立；
  主审机器形态从此由 (i)(ii) 两种构造覆盖。

### 2.13 报告字段 `self_check` 的真实序列化结构（已冻结，不在冻结窗口内改动）

- 实测结构（`result.json` 原文）：**`"self_check": { "IsPresent": true|false }`** ——
  `[switch]` 参数被原样序列化成含单一属性 `IsPresent` 的结构，**不是** JSON 布尔。
  - 18 轮（`-SelfCheck`）：`{"IsPresent": true}`、`skipped_cases=["gzip-large-input-and-expansion-budget"]`、`passed=142`；
  - 19 轮（整套）：`{"IsPresent": false}`、`skipped_cases=[]`、`passed=143`。
- **判定口径只看 `passed` / `failed` / `skipped_cases` 三个字段**；跳过项一律不计入 `passed`。
  不要把 `self_check` 当布尔读（读它会得到对象）。
- 这是**报告字段卫生问题**（应序列化为布尔），不影响任何判据；本轮处于冻结窗口，
  **冻结期内不改**，下次解冻按“先红后绿”单开一轮修，本文件先如实登记。

## 3 被否决的路线（负结果全部保留，不删不改）

1. **自写 `DeflateScanner`（已删除）**：`FindEnd`/`InflateBlock` 为无界循环、每块重建 `1<<15` 项 Huffman 表，
   可被大量极小碎块拉长 CPU，且**绕过外层 30s 限时与取消**；`hdist>30` 直接拒绝属拍脑袋
   （RFC 1951 HDIST 合法 1..32）。经用户否决后整体删除，产品侧零残留
   （`Select-String 'DeflateScanner|FindEnd|InflateBlock|BuildLookup'` 无命中），
   测试中「唯一正确防御是自解析」这类不实结论一并清除。
2. **A 方案负结果（探针实测，探针本身不入库）**：
   - `CountingReadStream` 记录的「底层被请求到的最大偏移」**恒等于调用方给的段长**
     （单成员 14/14、段尾 57→47），**不携带任何成员边界信息**——上一次拿它当证据是假验证；
     改为记录**实际非空读取字节数**与**是否读到过 EOF**。
   - `DeflateStream` 对段尾**无感知**：单成员包从 `segEnd=21` 起就返回 OK（21→10、22→11、23→12、24→12），
     多余字节既不读也不校验。
   - 空成员 + 正常成员直接被判 `unsupported compression method`。
   - 运行时（PS 7.6.5 / .NET 10.0.11）无 SharpZipLib / Ionic / ZLib / zlib.net；
     `System.IO.Compression.ZLibStream` 是 zlib 容器、同样不报告成员边界。
   → 零依赖且须在无游戏机器独立运行（R7）的约束下，唯一可行解就是**受控输入流 + 标准 `DeflateStream`**（即 A 方案）。
3. **128MiB 上限的历史失败保留**：曾出现的失败是**测试输入造错**
   （造了 128MiB+4KiB 却断言「恰好命中上限」），**未调整产品上限刷绿**；
   修正输入为恰好 `134217728` 后放行，超限仍拒。

## 4 runner 清理硬线（真 finally + 三道核验 + 本进程亲自删除）

### 4.1 两个根，职责分离

| 根 | 位置 | 内容 |
| --- | --- | --- |
| 夹具根 | 系统 Temp 下 `etgm-diag-fetch-<32位hex>`，**运行当场新建**（`:157`，与 `:1492-1497` 身份互证） | 全部合成夹具（日志、载荷快照、junction、大负载） |
| 台账根 | `local/<批次名>/`（`:134`） | 只放一个 `result.json` |

夹具**只新生成**：不搬移、不补录任何旧 local 内容。用例目录**建出来当场登记**
（`:198` 用例目录、`:248` 夹具根），收尾与磁盘实际清单对账（`:1461-1463`，登记项带 `created` 真伪）。

### 4.2 收尾顺序（`:1431-1606`）

```
in-flight 异常先记后原样重抛 (:1427-1429)  ← 绝不被收尾报错盖掉
finally (:1431)
  清单/字节 (:1435-1440)
  源码身份复验 (:1441-1453)
  台账对账 (:1454-1463)
  首写 result.json (:1484)
  三道核验 (:1487-1567)  →  本进程亲自删除 (:1568-1576)
  覆写 result.json (:1592-1593)
  响亮收尾 (:1600-1605)  ← 源码身份变了 / 清理没做成 / 有用例失败，都不以“全绿”收场


```

三道核验（任一不过即拒删并记 `BLOCKED`，附占用清单、残留相对路径与残留字节）：

| 核验 | 判据 | 行号 |
| --- | --- | --- |
| 绝对边界 | 与本次运行当场记下的绝对路径逐字符相等；必须是 Temp 直接子目录；目录名匹配 `^etgm-diag-fetch-[0-9a-f]{32}$` | `:1492-1497` |
| 祖先重解析点 | 从夹具根上溯到卷根，任一级为 ReparsePoint 即拒 | `:1499-1507` |
| 活跃依赖 3a | 夹具内**每个**文件都能以 `FileShare::None` 独占打开 | `:1510-1516` |
| 活跃依赖 3b | 本轮启动进程清单为空且无存活项；**子进程门禁**（基线身份复核 + 命令行“已读且明确不引用”，未知/不可读一律 BLOCKED，见 §4.5、§2.10） | `:1518-1543` |
| 活跃依赖 3c | 枚举活跃进程，命令行含夹具根绝对路径即拒；不可读进程**如实计数、不当作已核查**；**只落 pid/进程名/命中事实，绝不写命令行原文** | `:1545-1562` |

`checks.dependencies_scope`（`:1563`）如实写明**未覆盖**范围；删除由本进程亲自执行
（先摘链接本身并校验链接在夹具根内 `:1568-1575`，再 `[IO.Directory]::Delete(root,$true)` `:1575`，最后复查根不存在 `:1576`）。

### 4.3 测试源身份：三段绑定

| 阶段 | 时机 | 不变式 |
| --- | --- | --- |
| `at_bind` | dot-source 产品脚本**之前**（`:117`） | 与 `at_load` 逐字节相等，否则启动即中止（`:121-124` 复核 `at_bind`≠`at_load` 后抛错），不出结果 |
| `at_load` | 加载之后（`:120`） | 代表真正载入内存的源码；写入 `source_hashes` |
| `at_end` | `finally` 内（`:1442` 复算） | 必须等于 `at_load`；否则 `status='CHANGED_DURING_RUN'` 并抛错（`:1603`） |

绑定四份对象：entry / core / transport / **runner 自身**。

### 4.4 prune 回执：不虚报，不阻塞，不改 #20

`tools/prune_local_outputs.ps1` 只接受 `^[A-Za-z0-9_-][A-Za-z0-9_.-]*\.(cs|exe|log)$` 且路径须在仓库内。
本 runner 的可清理夹具全在 Temp，local 台账只留 `result.json`，因此**不存在可如实申报的生成物名**：

- 不申报 `result.json`（它是保留结果、扩展名也不被接受）；
- 不改成 `.log` 凑申报；不申报永远不会产生的名字凑「空生成」回执。

**Temp 夹具方案已明确允许，且仅用于新生成**（绝不搬移旧 local 产物来绕过拒绝）。
这不是等待上游扩展 prune API 的接口阻塞，**不改 #20**；真实生成物清单在
`result.json.fixture.ledger` 内逐条登记（143 条尝试记录 / 31 条实际建出）。

### 4.5 子进程门禁：基线身份复核，不按进程名豁免

**为什么不能只看名字**：本机新 exec 的 `pwsh` 自带 `conhost.exe` 基础控制台子进程（§2.9 证据），
它不消费夹具；但**同名的新 `conhost.exe` 一样可能是消费者**。所以判据必须是**身份**，不是名字。

- **采集时机**：`:98`（在 `:157` 生成夹具根、`:159` 记录夹具根创建时间**之前**），
  函数 `:17-38`（`ConvertFrom-DiagCimTime` / `Get-DiagnosticProcessImageIdentity` / `Get-DiagnosticChildSnapshot`）。
  每条基线记录：`pid`、进程名、创建时间、会话、镜像路径、镜像 `SHA256`、命令行可读性；**不收命令行原文**。
- **收尾复核**：`:1523` 重新采一次快照，`:1525-1534` 逐 pid 构造引用证据，`:1534-1535` 过
  `Get-DiagnosticChildGateVerdict`（`:40-97`）：

| 情形 | 分类 | 是否阻塞 |
| --- | --- | --- |
| pid 不在基线里（**包括新出现的同名 `conhost.exe`**） | `new-since-baseline` | **阻塞** |
| 同 pid 但创建时间不同（pid 复用） | `baseline-identity-mismatch` | **阻塞** |
| 镜像路径不同或不可读 | `baseline-identity-mismatch` | **阻塞** |
| 镜像 `SHA256` 两次取不到/不一致 | `baseline-image-unverified` | **阻塞** |
| 身份一致，但命令行含夹具根 | `baseline-references-fixture-root` | **阻塞** |
| 身份一致，但引用表缺键 / 值为 `$null` / 非布尔（**未知**） | `commandline-reference-unknown` | **阻塞** |
| 身份一致，但 `CommandLine` 不可读（含可读标志缺省） | `commandline-unreadable` | **阻塞** |
| 身份一致 + 引用表命中且**布尔 `$false`** + `CommandLine` 可读（且 3a 已证明无独占句柄） | `baseline-identity-match` | 放行（`image_verified=true`，理由写明“已读且明确不引用”） |

- **绝不结束进程**：代码里没有任何对基线/系统进程的终止调用；只允许结束**本 runner 自己启动**的用例子进程，
  且它们必须在收尾核验前退出（`:1279` 的 `finally` 只 `Kill` 自建子进程）。`spawnedProcessIds` 仍须为空。
- **机器判据**：`process-baseline-captured-before-fixture`（`:1163`，基线早于夹具根创建、字段完整）、
  `process-gate-real-child-identity-and-blocking`（`:1181`，真起 `pwsh` 子进程走真实取数：
  对真实基线判 `new-since-baseline` 阻塞 → **基线身份一致但引用表缺键判
  `commandline-reference-unknown` 阻塞** → 显式 `$false` 才放行 →
  引用夹具根时阻塞 → 记录不含命令行原文）、
  `process-gate-classification-controls`（`:1285`，合成控制 **12 项**：身份一致且明确不引用放行 /
  **同名新增阻塞** / pid 复用阻塞 / 镜像变更阻塞 / 镜像不可复验阻塞 / 引用夹具根阻塞 /
  **缺键未知阻塞** / **显式 `$null` 阻塞** / **非布尔阻塞** / **命令行不可读阻塞** /
  **可读标志缺省阻塞** / 记录无命令行原文）、
  `process-gate-unknown-evidence-source-pinned`（`:1363`，源码钉子：未知与不可读必须有独立阻塞分类，
  禁止「只拒绝 `$true`」的宽松写法，收尾必须对不可读显式计数）。

## 5 回归与性能实测

### 5.1 连续回归（每轮独立子 shell，`-NoProfile`）

**第一组（138 用例版本；07 轮是修复前的红复现）**

| 项 | 01 | 02 | 03 | 04（**负控**） | 05 | 06 | **07（红复现）** |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 结果 | 138/0 | 138/0 | 138/0 | 138/0 **作废** | 138/0 | 138/0 | 138/0 但**整轮作废** |
| 源身份 | — | — | `STABLE` | **`CHANGED_DURING_RUN`** | `STABLE` | `STABLE` | `STABLE` |
| `cleanup.status` | `CLEANED` | `CLEANED` | `CLEANED` | `CLEANED` | `CLEANED` | `CLEANED` | `CLEANED` |
| 删除 / 残留字节 | 11445/0 | 11445/0 | 11445/0 | 11445/0 | 11445/0 | 11445/0 | 11445/0 |
| `leftovers` | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| **退出码（改正后）** | **1** | **1** | **1** | **1** | **1** | **1** | **1** |

> **退出码更正（不许含糊）**：本表 01–06 原先记的是「0」，那是**读数错误**，不是「后来才变红」：
> 当时**没有紧接子进程调用读取 `$LASTEXITCODE`**、也没有把该值向外 `exit`，外层包装进程最后一条语句
> 成功即返回 0。**管道不改 `$LASTEXITCODE`**（主审 2026-10-13 纯内存实测：`& pwsh7 -NoProfile -Command 'exit 7'
> | Out-String | Out-Null` 之后该变量仍为 7，仓库输出 0 B，§2.8）。正确契约：子 `pwsh` 调用后**紧接着**
> 一行 `$exit = $LASTEXITCODE`，父包装进程要外传须**显式 `exit $exit`**。按同一代码路径，
> 正常路径下 `$script:bodyException` 从未赋值，`Set-StrictMode -Version Latest` 下读它必抛，
> 因此这六轮真实退出码都是 **1**；07 轮已用正确取法红复现同因（§2.8）。

**第二组（本轮修复后）**

| 项 | 08（中间失败，保留） | 09（**冻结轮**） | 10（**冻结代码重复轮**） |
| --- | --- | --- | --- |
| 结果 | 141/1 | **142/0** | **142/0** |
| 失败项 | `strictmode-inflight-variable-initialized`：负控未非零退出——我把 `$ErrorActionPreference='Stop'` 漏了，而那才是致命性来源 | — | — |
| 源身份 | `STABLE` | `STABLE` | `STABLE` |
| `cleanup.status` | `CLEANED`（12607/0） | `CLEANED`（12607/0，`links_removed=1`） | `CLEANED`（12607/0） |
| 退出码 | **1**（`report.failed` 抛出） | **0** | **0** |
| 新增判据 | — | 基线/门禁/StrictMode 四组新用例全绿（§4.5） | 重复一致（幂等，无抖动） |

**第三组（定点修正：未知引用证据）**

| 项 | 11（**红轮**） | 12（**冻结轮**） | 13（**冻结代码重复轮**） |
| --- | --- | --- | --- |
| 结果 | **140/3** | **143/0** | **143/0** |
| 失败项 | 真进程缺引用键被误判 `baseline-identity-match` / 合成控制缺 `reference_evidence` 字段 / 源码钉子报宽松写法 | — | — |
| 源身份 | `STABLE` | `STABLE` | `STABLE` |
| `cleanup.status` | `CLEANED`（12607/0） | `CLEANED`（12607/0，`links_removed=1`） | `CLEANED`（12607/0） |
| 退出码 | **1** | **0** | **0** |
| `result.json` | 53069 B `3C8AA259…` | 53383 B `3F55A3A3…` | 53383 B `4BF1CDE1…` |

- 12 轮核验记录：`boundary`/`ancestors`/`dependencies` 通过（12607 B 夹具全部可独占打开）、
  `processes` 通过（本轮启动进程 0 个存活、子进程 0 个）、
  `process_references` 通过（扫描 325 个活跃进程，**命令行可读 162 / 不可读 163，不可读如实计数**，
  无引用夹具根）。
- 12 轮门禁字段：`child_processes.policy` 写明放行需「引用表命中 + 布尔 `$false` + `CommandLine` 可读」；
  `dependencies_scope` 注明 3c 的不可读进程**不当作已核查**。

**第四组（夹具缺陷：主审形态 + 修正）**

| 项 | 主审 015009（外部复跑） | 14（中间轮） | 15（**冻结轮**） | 16（重复轮） |
| --- | --- | --- | --- | --- |
| 结果 | **142/1** | 143/0 | **143/0** | **143/0** |
| 失败项 | `process-gate-real-child-identity-and-blocking`（全局阻塞数被环境 `conhost` 污染，§2.11） | — | — | — |
| 源身份 | `STABLE` | `STABLE` | `STABLE` | `STABLE` |
| `cleanup.status` | `CLEANED` 12587→0 | `CLEANED` 12607→0 | `CLEANED` 12607→0 | `CLEANED` 12607→0 |
| 退出码 | **1** | **0** | **0** | **0** |
| `result.json` | 54553 B `591F55B7…` | 53382 B `1B50CF7D…` | 53382 B `49D52408…` | 53382 B `6397128A…` |

- 主审轮基线（该机真实形态）：`conhost.exe` 1 个、命令行可读，收尾身份复核一致、证据 `explicit-false`
  → **清理门禁在“真有 `conhost` 子进程”的机器上端到端通过**。
- 本机 14–16 轮基线 0 个子进程（`conhost` 是继承），故“环境宿主”形态由 3b 合成替身 + (l) 合成控制覆盖。

- **端到端负控（04 轮）**：运行中向 runner 追加一行注释 ——
  运行前 `A01DB1A3…` → 运行中改后 `09E113D1…`，`result.json` 记
  `at_load=A01DB1A3…` / `at_end=09E113D1…` / `status=CHANGED_DURING_RUN` / 退出码 1；
  还原后与运行前逐字符一致。**即便 138/0 全绿且夹具 `CLEANED`，该结果也不得当作通过。**
- 09 轮核验记录：`boundary` 通过、`ancestors` 通过、`dependencies` 通过（59 个文件全部可独占打开）、
  `processes` 通过（基线子进程 0 个——本机 `pwsh` 的 `conhost` 是继承而非子进程，见 §4.5 的边界说明）、
  `process_references` 通过（扫描 304 个活跃进程无引用）、退出码 0。
- 负控（内联执行，不落仓库文件）：junction 上溯命中；`FileShare::None` 占用被检出；
  真起 `pwsh Start-Sleep 30` 子进程 → 检出 1 个；让该子进程命令行带上夹具根 → 命中
  `pid=7308 name=pwsh.exe`；CIM 失败进入 BLOCKED；非法目录名/非 Temp 路径均被拒。
  诚实边界：这证明**判据本身会拦**，不是「runner 在真实坏环境下必然 BLOCKED」的端到端注入。

**第五组（§2.12 修正后：自检入口 + 整套冻结）**

| 项 | 17（自检中间版） | 18（**自检冻结轮**） | 19（**整套冻结轮**） |
| --- | --- | --- | --- |
| 模式 | `-SelfCheck` | `-SelfCheck` | 整套（无 SelfCheck） |
| 结果 | 143/0（跳过项仍计入 `passed`，**已改**） | **142/0 + 跳过 1** | **143/0** |
| 耗时 | 7.7 s | 7.4 s | 32.6 s |
| 源身份 | `STABLE` | `STABLE` | `STABLE` |
| `cleanup.status` | `CLEANED` 12607→0 | `CLEANED` 12607→0 | `CLEANED` 12607→0 |
| 退出码 | 0 | 0 | 0 |
| `result.json` | 53444 B `40E8B473…` | 57090 B `DD3B4C13…` | 57049 B `9BCF0D24…` |
| `source_hashes.runner` | `63138080…`（中间版） | `64E0EBCF…` | `64E0EBCF…` |

- 18/19 两轮绑定同一 runner 身份 `64E0EBCFCBC44E018CDE8529C49B0253DB04547EB4CAAF7F1A7FF407B4F16A5C`；
  17 轮是“跳过项会计修正”之前的中间版，保留但不作验收依据。
- 19 轮整轮 32.6 s：含 30MiB 两段式 12.85 s、128MiB 上限用例；143/0、`skipped_cases=[]`、`skipped=[]`。

**第六组（主审独立复跑：冻结身份下的整套验收）**

| 项 | 021518（**主审独立整套**，外部回执） |
| --- | --- |
| 模式 | 整套（无 `-SelfCheck`） |
| 结果 | **143/0**，`skipped_cases=[]` |
| 源身份 | `STABLE`（四份 `at_bind`/`at_load`/`at_end` 与 §0 冻结表逐字符一致） |
| `cleanup.status` | `CLEANED` 12587→0、`links_removed=1`、`leftovers=0` |
| 退出码 | **0** |
| `result.json` | 58181 B `CA8F1294…` |
| 子进程门禁 | 基线 1（真实 `conhost`）、阻塞 **0** |

- 该轮是**外部独立**产物：本 Task 不生成、不改写、不移动；与第五组的自测轮**分开计**。

### 5.2 性能与上限（受控流两段式）

| 项 | 实测 |
| --- | --- |
| 30MiB 随机载荷 | 包 30,942,455 B → 解出 30,932,992 B；生成+gzip 0.66 s |
| 30MiB 解码 | 两段式（正常分块有界解码记录末块起点 30,942,436 → 从末块逐字节精确证明）：消费 30,942,437 == 段长，EOF 读 1 次；全量逐字节会超 30 s 预算，故采用两段式 |
| 上限 128MiB | 恰好 134,217,728 B **放行**（4.4~5.1 s）；+4 KiB 拒 `DIAG_EXPANDED_LIMIT` |
| 上限常量 | `core.ps1:330` `MaxDownloadBytes=31457280`、`:331` `MaxExpandedBytes=134217728`；配置越界拒 `DIAG_LIMIT_CONFIGURATION` |
| 逐字节判据矩阵 | 正控小/大段：精确消费且 EOF=0；双成员：消费不足；截断：出现 EOF；段尾多 1 字节：消费不足 |

## 6 逐轮清理与残留

- **本 Task 十九轮夹具全部「测试前 0 → 测试后 0」**：夹具只在 Temp 夹具根内，收尾即删；
  `%TEMP%\etgm-diag-fetch-*` 除 §6 下述主审轮残留外为 **0 个**。local 每轮只新增 1 个 `result.json`
  （01–07：48651 / 48651 / 50862 / 50925 / 50862 / 50862 / 50862 B；08–10：52758 / 52696 / 52695 B；
  11–13：53069 / 53383 / 53383 B；14–16：53382 × 3；17–19：53444 / 57090 / 57049 B），
  **十九轮合计 997,388 字节 / 19 个文件**；每轮 `before_bytes` / `after_bytes` / `deleted_bytes` /
  `leftovers` / `links_removed` 都在各自 `result.json.cleanup` 内（17–19 均为 12607 → 0、`links_removed=1`）。
- **本 Task 台账清算（2026-10-13 快照；逐目录探源后更正归属）**：`local\issue19-*` 共 68 个目录 /
  2,524 个普通文件 / 2,388,024 字节。**不再按"目录名像不像我的"分类**，改按每个 `result.json` 的
  `test` / `utc` / `source_hashes` 逐目录核对：
  - **A. 本任务早期轮（33 个目录）**：`green*`(17) / `red*`(3) / `seg-*`(5) / `bound-*`(3) / `receipt-*`(5)
    = 1,948 文件 / 965,897 字节；全部 `test=issue19-fetch-offline`、`utc` 落在 **2026-10-12 16:02–16:42Z**，
    `source_hashes` 指向本任务的**历史 core 版本**（`49B91B93…` 基线 / `AC57DBB4…` R11 期 / `D455CED3…` /
    `2AA18AAF…` / `28E5C621…` / `A95A11A7…` 等）。**实例（主审点名）**：
    `local\issue19-red-20261013-01\result.json` = **124/2 的 gzip 红轮**、`utc=2026-10-12T16:02:44Z`、
    `core=49B91B93…`（本任务基线 core）——**是本任务产物**，不得用"续接回合"口径否认。
    其中 8 个（`bound-01..03`、`seg-01..05`）内部留有**旧软钩子**写的 `run-completed.json`
    （`status=RECEIPT_RECORDED`），那只是当轮少数申报名的回执，**不构成整目录处置授权**。
  - **B. 主审轮（3 个目录）**：`review-20261013-0113 / -015009 / -021518` = 3 文件 / 165,041 字节，
    只读引用、不改写、不移动。
  - **C. 接续前既有历史（11 个目录）**：`fetch-offline-20261012-r1..r11`，`cleanup=BLOCKED`、
    **无生成前来源回执**；**不是本次 C 产生**——主审实读 `r11-203939/result.json`：
    `utc=2026-10-12T12:39:42.5459722Z`、`96/0`、12164 B、
    `1F554E63BECBBBC8FFF82C80A303E02FC47CA247F14D24667132DCF80F857441`，
    而本次 C 的派发时刻是 **2026-10-12T15:50:31Z**（更晚）。它们属**接续前已有的 B 候选历史**，
    与上面 A 的 33 个「本次 C 派发后」目录**分开记录，不合并计算、不互相顶替**。
  - **D. 无法归属：0 个**（本轮探源未发现无从归属的目录）。
  - **处置（不变）**：A/B/C/D 一律**不碰、不删、不搬、不补录**；A、C 因缺生成前回执仍记 **BLOCKED**，
    不按 schema 3 重新裁决、不以扩展名或日期当删除许可。**冻结硬线后的 19 轮**（`runner-01..19`）
    才是「每轮只新增 1 个 `result.json`」的那批。
- **主审轮证据（外部，随其复跑增长）**：`review-20261013-0113`（52307 B）、`-015009`（54553 B）、
  `-021518`（58181 B）等属于主审证据，只读引用，不改写、不移动、不倒填。
- **Temp 非本 Task 残留**：除 0113 的 `etgm-diag-fetch-f226fae8f116413bb111ea33968d1d02`（59 文件 / 11445 B，
  保留不删）外，2026-10-13 快照曾出现 `etgm-diag-fetch-dd14d3c4895e48b6855647a8c2855496`
  （**非本 Task 任何一轮**，经主审第三轮回执确认即其 021518 轮夹具根）。主审该轮收尾后已消失：
  65 文件 / 12587 B → **0**、`links_removed=1`；2026-10-13 复查 `%TEMP%\etgm-diag-fetch-*` 仅剩上述 0113 残留。
  **不碰、不删、不计入我的清理结论**。
- **主审 015009 轮（外部复跑，夹具已清）**：`…\Temp\etgm-diag-fetch-2ffb4a1c84d6459e9e447f74c30e1576`
  = 12587 B → **0**、`leftovers=0`、`links_removed=1`；与本文件旧 0113 残留**不混算**
  （0113 = 59 文件 / 11445 B，仍保留不删）。
- **主审轮残留（BLOCKED，保留不删）**：`…\Temp\etgm-diag-fetch-f226fae8f116413bb111ea33968d1d02`
  —— 59 文件 / 11445 B，来自主审独立复跑那一轮的子进程门禁误判（§2.9）。
  它是**独立证据**：本轮**不删、不搬、不倒填 PID**，也不把它算进「已清理」。
- **BLOCKED（不宣称已清理）**：`local\issue19-*` 下 47 个**早前版本**留下的历史批次，
  2503 个文件、1,274,246 字节（`.json`×1269、`.log`×1198、无扩展名×36 = junction，未跟随）。
  它们由「夹具写进 local」的旧版 runner 产生，**没有生成前来源回执**。
  （该 **47 是逐目录探源前的旧分组口径**，与上面 A 33 ＋ C 11 ＋ 早期 `probe-disposed`/`probe2` 2
  存在重叠，**不得与 A/B/C/D 相加**；本文件不给未经逐目录核对的合计。）
  同类还有早期两轮误命名的夹具批次 `local\probe-disposed`、`local\probe2`
  （各 93 个文件 / 28,838 字节，内容同为 `result.json` + 嵌套 `diagnostic.log` / `payload.json`，
  是排查 `DeflateStream` 消耗行为那两轮的测试产物，**不是探针脚本目录**）：

  - **仍为 BLOCKED**，不补造回执、不现场拼接删除绕过统一入口；
  - **不得**把它们当作可按 schema 3 重新裁决的对象来「清理过关」；
  - 本轮不抢写公共状态与台账。

### 6.1 事故记录：一次 `%TEMP%` 手工越界删除（已删除、不可恢复）

- **时间**：2026-10-13 收尾清理步骤（本地时间；在 HEAD `3a23bb8` 于 `2026-10-13 02:27:09 +0800`
  提交之后）。**精确 UTC 时刻未记录 → UNKNOWN**，事后不推算、不补填。
- **执行命令（逐字，一次 `pwsh -NoProfile` 调用）**：

  ```powershell
  $mine=@(Get-ChildItem $env:TEMP -File -Filter 'etgm-*' -ErrorAction SilentlyContinue)
  "我的 Temp 文件："; $mine | ForEach-Object { "  $($_.Name) $($_.Length)B" }
  $mine | Remove-Item -Force
  ```

- **实际被删**：该过滤器命中 `%TEMP%` 下 **35 个普通文件**（我自己的脚本/日志 25 个 + 他人 10 个），
  同次输出末尾为 `删除后剩余 etgm-* 文件=0`。**属于他人的 10 个**——绝对路径
  `C:\Users\17559\AppData\Local\Temp\etgm-issue14-partial-<GUID>`，各 **24 B**、合计 **240 B**：
  `02464f288c4b4dc1b8177dcb9800a88d`、`05cb80b001984171b636c75a9534f2b1`、
  `1c81db19ff7c47779ea2ca3839f6a33d`、`22d95fe01b244248af9417ff973692a5`、
  `37e34b3eb4aa42399c69f1364b912f5e`、`7dcc899fa8ac48ea94eb081971b8c330`、
  `8bfc83718fb14150a9840befe3a322da`、`b06eacf0ed1849bfbd3fae8373694c65`、
  `bf7392e694364634b1888152eb99048d`、`c1c196239e974bd68bfcd06f315544b8`。
  **计数更正**：此前 worker_done 自报「11 个 / 264 B」**没有留存清单支持**；那次输出清单实为
  **10 个 / 240 B**，本段以清单为准（两个数字都写在这里，不抹掉原话）。
- **为何被错误选中**：过滤条件是**共享前缀 `etgm-*`**，我没有按所有者逐文件核对就整批
  `Remove-Item -Force`。该前缀属 **#14** 的审计测试：`tests/test_audit_player_visible_sync.ps1:62`
  `$script:TempPrefix = 'etgm-issue14-'`、`:1727` G8 负控
  `$g8 = Join-Path $guardRoot ($script:TempPrefix + 'partial-' + [Guid]::NewGuid()...)`——
  每轮以新 GUID 命名的一次性夹具。**这是手工越界删除，不是额度/工具故障，也不属于任何 schema 3 计划。**
- **不可恢复**：`Remove-Item -Force` **不进回收站**，删除前未备份、未取内容哈希或时间戳，事后无影子副本、
  无恢复回执 → **具体 10 个实例不可恢复**（该类夹具由脚本每轮重新生成，实例不可再生）。
- **原记录缺什么（一律 UNKNOWN，不猜补）**：① 精确删除时刻；② 这 10 个文件的 MTime 与内容哈希；
  ③ 是否被当时在跑的 #14 轮引用、其消失是否影响任何一轮；④ 除上述单次输出清单外的第二份证明。
- **不得据此声称**：「没有唯一证据」「不影响任何人」「24 B 无关紧要」——**均未验证**；
  主审本轮 `143/0` 只覆盖本轮 runner 行为，**不能**给这次手工删除背书。
- **本任务纪律**：此后**不做任何删除**——不清扫 `%TEMP%`、不重建已删探针、不改他人产物
  （只读盘点回执允许）。本段如实登记，**不改写**。

## 7 未做与明确边界（不得含糊）

- **真实凭据测试未做**：未调用真实 Credential Manager / GCM / 真实 Secret。
  窄注入接缝（`transport.ps1:26`、`:66` 的 `-GitExecutable` / `-CredentialTimeoutMs`）只验证
  启动信息构造与失败面（绝对路径 + `.exe` + 存在三项检查、`0` = 未指定沿用 10000 ms、1..60000 合法）；
  **没有任何一次真实取凭据子进程**。该参数是普通 PS 参数，不构成可信来源证明，生产入口无路径映射到它。
- **产品输出 TOCTOU 未覆盖**：输出根「核验 → `CreateDirectory`/`File.Open`」之间仍存在竞态窗口，
  未用稳定祖先句柄（目录句柄 + 相对打开）消除，也未做「检查后替换」的端到端注入负控。**按未覆盖记录，不得写"已解决"。**
- **子进程门禁的覆盖边界**：本机 `pwsh` 的 `conhost.exe` 是**继承**而非子进程（基线 0 个），
  因此「基线放行」这条分支在本机只有**用真实 `pwsh` 子进程 + 真实快照当基线**的正负控（`:1181`）
  与合成判据控制（`:1285`）覆盖。**主审机器「真有 `conhost` 子进程」的形态已端到端覆盖两次**：
  015009 轮（红，夹具断言缺陷，§2.11）与 **021518 轮（绿，§0.2）**——后者的门禁把 1 个基线 `conhost`
  判为身份复核一致 + 证据 `explicit-false` 并放行，夹具 **12587 → 0**、`links_removed=1`。
  当前冻结身份见 §0（`runner 64E0EBCF…`）：本机冻结对 **18（自检）/ 19（整套）**，
  主审独立回执 **021518（整套 143/0、0 skipped、退出码 0）**。
- **未知不等于安全**：引用表缺键 / 显式 `$null` / 非布尔 / `CommandLine` 不可读，
  四种情形都有独立阻塞分类与负控（§2.10）；未知**只可能阻塞**，不可能放行。
- 其他进程已打开句柄的内核级枚举未做；3c 只证明命令行层面无引用，
  且其不可读进程**如实计数、不当作已核查**（12 轮实测：325 个活跃进程中可读 162、不可读 163）。
- 未实施真实网络/上传/撤回/轮换；未改 `src/`、插件、存档、配置；未启动游戏。
- 未 commit / 未 push / 未关闭 #19；不声称上传功能或整个 Goal 完成。

## 8 复跑命令集（可直接抄）

```powershell
# 统一 shell（含子 shell 一律用此绝对路径 + -NoProfile）
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
Set-Location 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
# 本机 git 环境注入会破坏 git 命令（GIT_CONFIG_COUNT 缺 KEY）；跑 git 前先清
Remove-Item env:GIT_CONFIG_COUNT,env:GIT_CONFIG_VALUE_0,env:GIT_CONFIG_VALUE_1 -ErrorAction SilentlyContinue

# 1) 冻结身份（须与 §0 一致）
Get-FileHash tools\fetch_diagnostic_log.ps1,tools\diagnostic_log_core.ps1,
             tools\diagnostic_log_transport.ps1,tests\test_fetch_diagnostic_log.ps1 -Algorithm SHA256

# 2) 离线回归（**主审用全新批次名**；夹具只落在 Temp，收尾自动删除）
#    ★ 取退出码：子 pwsh 调用后紧接着读 $LASTEXITCODE；父包装进程要外传须显式 exit 该值（管道不改此变量）
& $pwsh -NoProfile -File .\tests\test_fetch_diagnostic_log.ps1 -OutputDirectory local\issue19-review-20261013-<新批次>
$exit = $LASTEXITCODE; $exit
#    子进程自己的控制台输出就会打印 Passed/Failed/Cleanup/SourceIdentity，无需落文件

# 3) 结果、门禁与源身份
$r = Get-Content .\local\issue19-review-20261013-<新批次>\result.json -Raw | ConvertFrom-Json
$exit; $r.passed; $r.failed; $r.source_identity.status; $r.cleanup.status
$r.cleanup.checks.processes; $r.cleanup.child_processes.records; $r.cleanup.leftovers.Count
$r.process_baseline            # 基线子进程身份（pid/创建时间/镜像 SHA256），本机可能为空数组

# 4) 夹具残留计数（见 §6：0113 的 f226fae8… 是保留证据；其他非本 Task 目录一律不碰）
@(Get-ChildItem "$env:TEMP" -Directory -Filter 'etgm-diag-fetch-*' -Force -ErrorAction SilentlyContinue) |
    Select-Object -ExpandProperty Name

# 5) 一条命令自检（夹具作用域 / 判据 / 清理全链，跳过 30MiB；约 7–8 s）
& $pwsh -NoProfile -File .\tests\test_fetch_diagnostic_log.ps1 -OutputDirectory local\issue19-selfcheck-<新批次> -SelfCheck
$sc = $LASTEXITCODE; $sc
# 期望：exit=0；Passed=142；Failed=0；Skipped=gzip-large-input-and-expansion-budget；
#       cleanup=CLEANED；source_identity=STABLE。跳过项不计入 passed（§2.13）

# 6) 复现“机器形态下全局阻塞数 = 3”（§2.12 红复现的可复跑版本；写死 2 的断言在此必失败）
$gate = (Get-Content .\tests\test_fetch_diagnostic_log.ps1 | Select-Object -Skip 16 -First 81) -join "`n"   # 第 17–97 行：判据函数原样
Invoke-Expression $gate   # 只在内存里定义函数，不在磁盘留脚本文件
$img   = [pscustomobject]@{path='C:\Windows\System32\conhost.exe'; bytes=1; sha256='AA11'}
$host1 = [pscustomobject]@{pid=13000; name='conhost.exe'; createdUtc='2026-10-13T00:00:00.0000000Z'; sessionId=3; executablePath='C:\Windows\System32\conhost.exe'; image=$img; commandlineReadable=$true}
$ctl   = [pscustomobject]@{pid=4242; name='pwsh.exe'; createdUtc='2026-10-13T00:00:00.0000000Z'; sessionId=3; executablePath='C:\Program Files\PowerShell\7\pwsh.exe'; image=$img; commandlineReadable=$true}
$envH  = [pscustomobject]@{pid=999999; name='conhost.exe'; createdUtc='2026-10-13T00:00:00.0000000Z'; sessionId=3; executablePath='C:\Windows\System32\conhost.exe'; image=[pscustomobject]@{path='C:\Windows\System32\conhost.exe'; bytes=1; sha256='ENVHOST-SYNTHETIC'}; commandlineReadable=$true}
$snap  = [pscustomobject]@{ok=$true; atUtc='2026-10-13T00:00:00.0000000Z'; children=@($host1,$ctl)+@($envH)}
$refs  = @{}; $refs[4242]=$true
$v = Get-DiagnosticChildGateVerdict -Baseline $snap -Current $snap -Root 'C:\Temp\etgm-diag-fetch-00000000000000000000000000000000' -References $refs
"blocking=$(@($v.blocking).Count)  ← 机器形态下为 3；所以断言只能按目标 PID 或按真实条数算，不能写死 2"
```

退出码约定：`status=STABLE` 且 `cleanup=CLEANED` 且 0 失败 → 0；源身份变动、清理未达 `CLEANED`、
子进程门禁未通过或任一用例失败 → 非 0。

## 9 多视角速览（群聊可抄；每个视角都自带证据入口）

### 视角 ① 一句话结论

取回链路 **6 个文件**（入口 / 核心 / 传输 / 离线 runner 四个脚本 ＋ 本证据文档 ＋ 维护者提示词文档）
完成独立安全核查与实现。**§2 十三项按性质分三类，不混算**：

- **① 产品/行为缺口 5 项（§2.1–§2.5）**：gzip 单成员合同、`body.content` 字节上限、JSON 深度对齐、
  错误码白名单、`Dispose` 分类——**先红后绿**，修的是 `core.ps1` / `transport.ps1` 的实际行为；
- **② 测试/runner 与夹具错误 5 项（§2.8–§2.12）**：真 `finally` 读未初始化变量、清理门禁误判基础宿主、
  未知引用证据被降级成安全、全局阻塞数断言被环境基线污染、3b 同类作用域错——同样**先红后绿**，
  但**属测试工具与夹具，不是产品安全漏洞**，不计入产品缺口数；
- **③ 非红绿 3 项（§2.6 / §2.7 / §2.13）**：两处注释纠正（§2.6 用实测否证原注释、§2.7 过时口径）
  ＋ 一处报告字段结构登记（§2.13）；均无「红例 → 修 → 绿」闭环，产品行为未变。
**原始失败一律不作成功**：0113（exit 1）、015009（142/1）、11 轮（140/3）、04 轮（源身份变更）等记录全部保留、不清零；
主审独立复跑发现三处真缺陷（§2.8 / §2.9 / §2.11），主审静态审源码发现同类夹具作用域错（§2.12）；
当前冻结身份（runner `64E0EBCF…`）下 **19 轮整套 143/0**、**18 轮自检 142/0 + 跳过 1**
（跳过不计通过，§2.13），两轮退出码 0、源身份 `STABLE`、夹具 `CLEANED`（12607 → 0，残留 0）。
**主审独立整套 021518：143/0、0 skipped、退出码 0、夹具 12587 → 0（§0.2）。**

### 视角 ② 攻击面 × 判据 × 机器用例

| # | 攻击面 / 风险 | 判据落点 | 机器用例（节选） |
| --- | --- | --- | --- |
| 1 | gzip 单成员合同被伪造 trailer / 拼接多成员绕过 | `SegmentReader` 逐字节受控流：消费必须等于段长、且全程 **0 次 EOF 读** | `gzip-forged-trailer-multi-member-rejected`、`gzip-forged-trailer-no-recall`、`gzip-empty-first-member-then-real-member-rejected`、`segment-reader-single-member-proof` |
| 2 | 解压炸弹 / 超限下载 | `MaxDownloadBytes=31457280`、`MaxExpandedBytes=134217728`，越界拒 | `gzip-large-input-and-expansion-budget`、`expanded-limit-bomb`、`download-limit` |
| 3 | `body.content` 上限按 UTF-16 记数（可放行 3 倍） | `UTF8.GetByteCount(...) > 16384` | `body-content-limit-is-utf8-bytes-not-utf16-units` |
| 4 | JSON 深度 C# 32 / PS 24 交叠，错误分类误导 | 两侧统一收紧到 **24** | `trusted-json-depth-aligned-strict-24`、`json-array-structure-limit` |
| 5 | 伪造 `DIAG_*` 错误码混过“伪白名单” | 52 码**穷举** `HashSet` 白名单，其余归 `DIAG_OPERATION_FAILED` | `error-code-whitelist-is-exhaustive-not-pattern` |
| 6 | 并发 `Dispose` 被误报成“网络坏了” | 沿 `InnerException` 判 `ObjectDisposedException` 类型 | `disposed-client-in-flight-maps-to-disposed-not-failed`、`repeated-dispose-idempotent` |
| 7 | 输出根别名 / UNC / ADS / 祖先重解析点 | `Assert-DiagnosticPath` 逐段 + 逐祖先验 | `output-root-alias-forms-rejected`、`ads-output-rejected`、`output-root-link-rejected`、`reparse-path` |
| 8 | 撤回语义：响应丢失 / 频控 / 取消 / 跨应用 | 零盲重试；丢响应只记 `outcome-unknown`；Keep 与前置失败**绝不撤回** | `recall-response-lost`、`recall-http-429-no-retry`、`cancel-after-local-success`、`cross-app-permission-rejected`、`keep-never-recalls` |
| 9 | 清理门禁：误杀基础宿主 / 把未知当安全 | 基线身份复核 + **显式证据**（引用表命中 + 布尔 `$false` + 命令行可读） | `process-baseline-captured-before-fixture`、`process-gate-real-child-identity-and-blocking`、`process-gate-classification-controls`、`process-gate-unknown-evidence-source-pinned` |
| 10 | 真 `finally` 读未初始化变量，整轮结果被盖掉 | 显式初始化 + **新进程**正负控 | `strictmode-inflight-variable-initialized` |

上表 **第 1–8 行是产品 `core.ps1` / `transport.ps1` 的判据**；**第 9、10 行是 runner / 夹具判据**
（对应 §2.8–§2.12），用来证明清理门禁与整轮结论可信，**不是产品安全漏洞**，不计入产品缺口数。

### 视角 ③ 红 → 绿时间线（最近三轮，冻结代码）

| 轮 | 性质 | 结果 | 退出码 | `result.json` |
| --- | --- | --- | --- | --- |
| 11 | **红轮**（新增未知引用负控后） | 140/3：真进程缺引用键被误判 `baseline-identity-match` | 1 | 53069 B `3C8AA259…` |
| 12/13 | 更早冻结对（定点修正后） | 143/0、`STABLE`、`CLEANED` 12607→0 | 0 | 53383 B `3F55A3A3…` / `4BF1CDE1…` |
| **015009** | **主审外部复跑（红）** | 142/1：夹具断言数了全局阻塞数，被环境 `conhost` 污染（§2.11） | 1 | 54553 B `591F55B7…` |
| **15/16** | 上一冻结对（§2.11 修正后） | 143/0、`STABLE`、`CLEANED` 12607→0 | 0 | 53382 B `49D52408…` / `6397128A…` |
| **§2.12 红复现** | 主审**静态审源码**发现同类错：3b 写死全局 2，机器形态实为 3 | 合成输入实测 `children=3 blocking=3` → 旧断言必失败 | — | 输出见 §2.12 / §8 第 6 条 |
| **17** | 自检中间轮（跳过项仍计入 `passed`，已改） | 143/0 + 跳过 1 | 0 | 53444 B `40E8B473…` |
| **18/19** | **当前冻结对**（18 自检 / 19 整套） | 18：**142/0 + 跳过 1**；19：**143/0**、`STABLE`、`CLEANED` 12607→0 | 0 | 57090 B `DD3B4C13…` / 57049 B `9BCF0D24…` |
| **021518** | **主审独立整套复跑（绿）** | **143/0、0 skipped**、`STABLE`、`CLEANED` 12587→0 | 0 | 58181 B `CA8F1294…` |

### 视角 ④ 复跑三件套（直接抄）

```powershell
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
Set-Location 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
Get-FileHash tools\fetch_diagnostic_log.ps1,tools\diagnostic_log_core.ps1,tools\diagnostic_log_transport.ps1,tests\test_fetch_diagnostic_log.ps1 -Algorithm SHA256
& $pwsh -NoProfile -File .\tests\test_fetch_diagnostic_log.ps1 -OutputDirectory local\issue19-review-20261013-<新批次>
"exit=$LASTEXITCODE"   # 子进程自己的输出就含 Passed/Failed/Cleanup/SourceIdentity
```

### 视角 ⑤ 禁区与未覆盖（一眼扫）

- **零**：真实飞书网络 / 真实 Secret / 上传 / 撤回 / 轮换；启动游戏；改动 `src/`、插件、存档、配置；commit / push；关闭 #19。
- **已发生的事故（不掩盖）**：一次 `%TEMP%` 手工越界删除——按共享前缀 `etgm-*` 删掉了 **#14 的 10 个
  `etgm-issue14-partial-<GUID>` 探针（各 24 B，共 240 B）**，具体时刻与哈希 **UNKNOWN**、不可恢复（§6.1）；
  本任务此后**零删除**，且主审 `143/0` **不为**这次删除背书。
- **未覆盖**：产品输出根「核验 → `CreateDirectory`/`File.Open`」的 TOCTOU；其他进程已打开句柄的内核级枚举
  （3c 只到命令行层，不可读进程如实计数、不当作已核查）；`conhost` 作为**子进程**的端到端已由主审
  015009 轮覆盖（真实基线含 `conhost`，身份复核一致后放行、夹具 12587 → 0）；本机 `conhost` 是继承、
  基线 0 个，故本机只有真实 `pwsh` 子进程正负控 + §2.12 的 (i)(ii) 两种构造。
- **自检 ≠ 整套**：`-SelfCheck` 跳过 30MiB/128MiB 用例（单列 `skipped_cases`、不计入 `passed`），
  只用于让夹具级错误在十几秒内暴露；验收仍以不带 `-SelfCheck` 的整套运行为准。

### 视角 ⑥ 回报模板（贴 Gitea / 群里用）

```text
Task C / #19 主审复跑回执
批次：local/issue19-review-20261013-<新批次>
退出码：<exit>
用例：<passed> / <failed>
源身份：<STABLE | CHANGED_DURING_RUN>（source_hashes.runner=<...>）
清理：<CLEANED | BLOCKED>  deleted=<bytes>  after=<bytes>  leftovers=<n>  links=<n>
子进程门禁：基线=<n> 身份一致=<n> 命令行不可读=<n> 阻塞=<n>
3c 引用扫描：扫描=<n> 可读=<n> 不可读=<n> 命中=<n>
Temp 新增残留：<n>（唯一允许：旧轮 f226fae8… 59 文件 / 11445 B）
Gitea 登记：#19 comment<N>（主审 021518 轮为 comment286）
结论：<通过 / 作废原因>
```

> 口径提醒：**143/0 不等于整轮通过**。六条不变式（§0.1）缺一即作废，
> 尤其是退出码、`source_hashes` 逐字符一致、`cleanup=CLEANED` 这三项。
**取退出码：子 `pwsh` 调用后紧接着读 `$LASTEXITCODE`；父包装进程要外传须显式 `exit $exit`——管道不改 `$LASTEXITCODE`（2026-10-13 实测纠正，§2.8）。**
