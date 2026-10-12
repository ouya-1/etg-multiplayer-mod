# Gitea #14 · D 任务独立审查包（2026-10-13）

本文件是 **Gitea #14** 本轮（下称「D 任务」）的**审查与交付证据汇总**，供独立复跑与集成前核对。
本文件**只是回执与说明**，不是验收通过声明：真实矩阵的机制验收结论仍是 `NON-PASS`。

- 受审源基线：`23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`（= 执行时 HEAD = origin/main）
- 分母：**未知**（未完成的全量语义分母未定；历史 83 项旧审核只是兼容性测试输入，各类旧观察计数不可相加）
- **分两个阶段记账**（勿混）：
  - **整理前阶段**：本文件首次落盘时（D 任务收尾、主审复跑之前），未提交、未推送、未关闭 #14，
    且**未改动**公共 `current` 状态文档与任何台账。
  - **现阶段**（用户授权文档集成准备之后）：已获授权并**实际改动**了
    `docs/current/PROJECT_STATUS.md`、`docs/current/NEXT_GOAL.md` 的必要段落与 `docs/README.md` 的导航行。
    **仍未提交、未推送、未关闭 #14**；未创建第二份实时总摘要；未因「工具离线通过」改动任何产品完成状态。

---

## 1. 冻结身份（三件套，**仅冻结本次独立复跑期间**）

**冻结范围要说准**：这三件套的 SHA256 是**本次复跑的对照基准**——复跑者只应读取、不应改动，
以免复跑对照失效。它**不是**「从此永久不可修改」的封条：后续若有正当返工（例如 §8 那条已知不精确注释），
可以在完成新一轮自检并**重新登记新身份**之后修改；任何修改都必须同步 `§1b` 与矩阵头部回执表。
**本次复跑期间**（2026-10-13）三件套 SHA 与 mtime 前后 STABLE。

| 产物 | 路径 | 字节 | SHA256 |
|---|---|---|---|
| 检查器 | `tools/audit_player_visible_sync.ps1` | 57,632 | `6E9D135467F6C62C4DE9F48AB12AC9ADF9AB051BBB21C95F83308640BB0FB05F` |
| runner（正负控自检） | `tests/test_audit_player_visible_sync.ps1` | 88,620 | `D45A5C63CF944937613BC4D9AF88E8CF744CD3E33688422806C8E38426D2B59E` |
| 矩阵 | `docs/current/issue14-sync-acceptance-matrix-20261012.md` | 62,101 | `6B14C2DCD991EE8482B3D1207D3BA4AD94BFAE3DA9B4DFE66155FC6841345B11` |
| 证据身份表（矩阵的输入，非交付件） | `local/issue14/identity.json` | 2,623 | `DDD75BCFCA26C0239E996C51C5734A34A86E27F7F6125CAD5D111A6CAC3F60A3` |

说明：

- 上表四个身份即**独立复跑的对照基准**。复跑者只应读取它们，不应改动。
- **后续身份以 §1c / §1d 为准**：runner 经有限解冻更新为 `76BFB565EB9B8D26105FE711C6C6CC130ECEA8467B10F742C00280512B690E39`（100,111 B）；
  矩阵身份表入库为 `tests/fixtures/issue14-audit-source-identity-20261013.json`（`11B561A772133F9B5CB956268857C9B1A6A2EC478570EE8B07DFA6F39D75639C`，2,934 B），
  本表第 4 行 `local/issue14/identity.json` 仅为当时的本地输入；§1d 是主审第二轮独立复跑回执。
- **上表是历史对照（首轮），不是当前结论**：当前工作区下真实矩阵判 `INVALID`（源位移 3 文件），见 §1d。
- 矩阵**不把自身 SHA256 写进自身**（自指会立刻失效）；其身份由本文件与矩阵头部回执表在矩阵之外登记。
- `identity.json` 只是矩阵各行 `evidence.sourceHash` 的实物哈希集合（23 个文件），改动它会连带影响矩阵证据绑定，**不是**交付产物。

---

## 1b. 主审独立复跑回执（2026-10-13，已收到）

主审在**新进程**（PowerShell 7.6.6）独立复跑，结论与本文件 §3–§5 逐项一致：

| 项 | 主审实测 | 与本文件 |
|---|---|---|
| 自检 | `51/0`、`exit 0` | 一致 |
| 真实矩阵 | 29 行 VALID / **NON-PASS** | 一致 |
| 合成证据合同 | 8 行 PASS | 一致 |
| 清理总账 | 40 项：CLEAN=38、BLOCKED=0、未创建=2 | 一致 |
| 容量 | 226,004 → 0，删除 226,004，39 次动作（体内 41 / finally 225,963） | 一致 |
| 三件套 | 检查器 `6E9D1354…`、runner `D45A5C63…`、矩阵 `6B14C2DC…` 的 SHA 与 mtime **前后 STABLE** | 一致 |

**边界（不得外推）**：该结果只证明**离线检查器与其正负控**通过，不构成产品机制验收。
**全目标、八组终局、全量机制分母仍未完成**；本轮无原生、Steam、四端或性能验收。

> **本节是历史回执，不改写。** 上表对应的是 runner `D45A5C63…` 那一轮的身份；
> 随后用户批准一次**有限解冻**（见 §1c），runner 身份已更新，但**本节的 51/0 记录与旧 SHA 原样保留**。

---

## 1c. 有限解冻（2026-10-13，**主审批准的范围**）：必要输入入库 + 注释更正

> 批准主体须说准：这是**主审批准的具体范围**（必要输入入库 + runner 默认身份路径 + 注释更正），
> 不是用户对每一项的逐项直接批准。

**允许范围**：① 新增随仓库入库的**受审身份快照**；② 只改 runner 的**默认身份输入路径**指向它；
③ 更正 `FileShare.None` 的过度注释。**检查器与矩阵内容不改**，不加自动重绑工具，不把旧 `local` 助手入库。

| 产物 | 路径 | 字节 | SHA256 | 状态 |
|---|---|---|---|---|
| runner（**新**身份） | `tests/test_audit_player_visible_sync.ps1` | 92,075 | `CFF3BA690209874C4EE0E66EF9A17E681FD6B06AD80EB3149592A24E2899819E` | 已更新 |
| **受审身份快照**（**入库新增**） | `tests/fixtures/issue14-audit-source-identity-20261013.json` | 2,934 | `11B561A772133F9B5CB956268857C9B1A6A2EC478570EE8B07DFA6F39D75639C` | 新增 |
| 检查器 | `tools/audit_player_visible_sync.ps1` | 57,632 | `6E9D135467F6C62C4DE9F48AB12AC9ADF9AB051BBB21C95F83308640BB0FB05F` | **未改** |
| 矩阵 | `docs/current/issue14-sync-acceptance-matrix-20261012.md` | 62,101 | `6B14C2DCD991EE8482B3D1207D3BA4AD94BFAE3DA9B4DFE66155FC6841345B11` | **未改** |

改动内容：

1. **必要轻量输入入库**：`tests/fixtures/issue14-audit-source-identity-20261013.json` 固定为受审基线
   `23dde1d…` 的 **23 文件**身份表（内容 = 审核通过的旧 `local/issue14/identity.json`），
   **不随其他 worker 的产品改动重算**。克隆拿到该 fixture 即可复算，不再依赖私有 `local/`。
2. **runner 默认身份输入**改为该 fixture（`$IdentityInRepo`），绿控 A 使用它。
3. **`FileShare.None` 注释更正**：函数 docblock 与行内注释不再写「证明任何进程都不持有任何句柄」，
   改为 §8 的准确表述（时点性、必要而不充分、非内核级穷举、存在 TOCTOU 窗口）。
4. **绿控 A 增加 SOURCE-MOVED 分支**（先分清事实再断言）：受审快照与现盘不一致时，
   断言「检查器必须判 `INVALID(3)` 且不得把陈旧绑定算绿」；一致时才回到原合同
   （`exit=1` + 结构 VALID + 机制验收 `NON-PASS`）。**两种情况都不回改旧哈希。**

**实测（本轮回归，`PASS=57 FAIL=0`、`exit 0`）**：

- **受审快照之后源已变**（并发 worker 改动）：`GREEN-OK 真实矩阵（受审快照之后源已变）：检查器正确判 INVALID，且结构失败**恰好**是已独立发现的位移`。
  本轮列出 **3** 个位移文件：
  `src/EtgMultiplayerCompanions.cs`（受审 `2610B0CCB303…` 现盘 `120A3CF78854…`）、
  `src/EtgMultiplayerGoop.cs`（受审 `BE3AD7B72257…` 现盘 `D879840172F3…`）、
  `src/NpcTradeLedger.cs`（受审 `32C54AC932AB…` 现盘 `8BE7C535EF41…`）。
  **这是源位移，不是检查器回归**；旧哈希**不**回改（回改即为刷绿）。
- **源位移判定已按主审意见收紧**（原本只认 `exit=3 + struct=false`，会把任意结构错误洗成绿）：
  新增 `Get-IdentityMovement`（独立逐文件实算）与 `Test-SourceMovedVerdict`（严格判定），
  放行条件为**全部**成立：输出非空可解析 → `exit=3` → `structurallyValid=false` →
  **结构失败集合恰好等于已独立发现的位移集合（一条不多一条不少）** → `rowCount=29` → 组数 8 → `acceptancePass=false`。
  受审文件缺失不再算「可放行的位移」，直接判无法核实。
- **新增 6 条控制**（全部 RED-OK）：
  `R22` 源位移 + 额外结构错误（损坏矩阵）**不得放行**｜`R23` 源位移 + 输出无法解析（`Json=$null`）**不得放行**｜
  `R23b` 源位移 + 输出为空**不得放行**｜`R24` 源位移 + 行数被改（29→28）**不得放行**｜
  `R25` 源位移 + 验收侧被刷成 PASS**不得放行**｜`R22b` 源位移且结构失败恰好等于位移 → **放行**（正控，证明该合同可满足）。
- **身份表齐备的干净分支**另行验证：把按**现盘**重算的表写到 `%TEMP%\issue14-cleanpath-check.json`，跑检查器得
  `VERDICT = NON-PASS`、`exit 1`、结构 VALID；随后 `Remove-Item -Force` 删除并复核该路径**已不存在**。
  **该临时文件未记录字节数，也不入库、不算交付**——原先「输出/清理」写得不精确，此处按实际可核实的范围改正。
- 合成证据合同绿控仍 `PASS`（8 行闭环）；守卫 `G8` 仍为环境性跳过；清理总账 40 项（CLEAN=38、BLOCKED=0、未创建=2），`226,006 → 0`。

## 1d. 主审第二轮独立复跑回执（2026-10-13，`76BFB565` 版，已收到）

主审在**新进程**独立复跑 runner 身份 `76BFB565…`，结论如下（**本次独立回执，不改写 §1b/§1c**）：

| 项 | 主审实测 |
|---|---|
| 自检 | `57/0`、`exit 0` |
| 守卫 | `G8` 仍 `SKIP`（环境性，不伪报） |
| 冻结件 | **4 个输入** SHA/mtime 前后 **STABLE** |
| 真实矩阵 | 明确 **SOURCE-MOVED 三文件**（`EtgMultiplayerCompanions.cs`、`EtgMultiplayerGoop.cs`、`NpcTradeLedger.cs`），判 `INVALID` **恰为身份漂移**；29 行 / 8 组的**机制仍未通过** |
| 合成证据合同 | 8 行 `PASS` |
| 临时目录 | 总账 40：`CLEAN=38`、`BLOCKED=0`、未创建 2；`226,006 → 0`；回收动作 39 次（测试体内 41 / `finally` 225,965） |

**当前状态必须说准（不许再写「引用绑定全绿」当实时结论）**：

> 真实矩阵在**当前工作区**下判 `INVALID` —— 因为受审快照的 23 个文件里有 3 个在审核之后被别的 worker 改动，
> **引用绑定此刻并非全绿**。这不是检查器回归，而是**源位移**；旧哈希不回改（回改即为刷绿）。
> 机制验收侧（29 行 / 8 组）**仍未通过**。若在受审基线 `23dde1d…` 的干净检出上复跑，绑定才是全绿的。

---

## 2. 命令（可原样复跑）

**A. 一条命令自检（正负控全量，退出码 0 = 全过）**

```
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -File tests/test_audit_player_visible_sync.ps1
```

**B. 只跑检查器（人类可读判定）**

```
pwsh -NoProfile -File tools/audit_player_visible_sync.ps1 `
  -MatrixPath docs/current/issue14-sync-acceptance-matrix-20261012.md `
  -RepoRoot <repo> `
  -WorkspaceIdentityPath tests/fixtures/issue14-audit-source-identity-20261013.json
```

**C. 只跑检查器（机读 JSON）**：在 B 上加 `-AsJson`。

**D. 冻结受审基线**（不做提交后回改自身 SHA 的无限追赶）：在 B/C 上加 `-ExpectedHead 23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`。不给该参数时，检查器退回 `git cat-file -e <声明提交>^{commit}` 核实该提交在仓库中真实存在，并记为「未冻结」。

**退出码语义**：`0` = PASS（结构有效 **且** 机制验收证据成立）｜`1` = NON-PASS（结构有效，但缺验收证据或证据与实物失配）｜`3` = INVALID（矩阵结构无效：缺字段、枚举非法、路径越界、身份自相矛盾）｜`2` = 用法错误。

> 复跑环境注意：本机环境变量存在 `GIT_CONFIG_COUNT=2` 但缺 `GIT_CONFIG_KEY_0/1`，任何继承该环境的 `git` 都会 `exit 128`。检查器内部用隔离环境子进程调 git，不受影响；**手工**跑 git 前需清掉这三个变量。

---

## 3. 红绿全清单（本轮实测，`PASS=57 FAIL=0`，退出码 0）

### 3.1 绿控（2 项）

- `GREEN-OK 真实矩阵：结构 VALID、引用绑定全绿、行机制验收 NON-PASS（29 行未闭环）` —— **仅当工作区仍在受审快照上**时走这一支；真实矩阵**预期 NON-PASS**：结构可 VALID，但 29/29 行没有真实行为证明，禁止靠塞源码 hash 刷成 PASS。
- `GREEN-OK 真实矩阵（受审快照之后源已变）：检查器正确判 INVALID，且结构失败**恰好**是已独立发现的位移` —— **当前工作区走的是这一支**（见 §1d）；两支都要求行机制验收不得为 PASS。
- `GREEN-OK 合成完整证据合同 PASS（8 行闭环；结构+绑定+行验收三档同时通过）` —— 证明「行验收证据充分」这个合同**是可满足的**，不是永远拒绝的弱门禁。此绿控只叫「证据合同自洽」，不代表真实机制已验收。

### 3.2 红控 R1–R21c（**29 项**，全部命中预期理由）

**计数核对（自检 57 项 = 2 + 29 + 20 + 6）**：绿控 2 项 + 本表红控 **29** 项 + 守卫通过 20 项
+ §1c 的**源位移分支控制 6 项**（R22/R22b/R23/R23b/R24/R25）= **57**；
守卫另 1 项 `G8` 为环境性跳过（不计入通过）。

| 用例 | 期望 | 命中理由 |
|---|---|---|
| R1 伪造合法格式 `candidatePluginSha256` | exit 1 | 候选实物 |
| R1b 缺 `candidatePluginPath` | exit 3 | candidatePluginPath |
| R1c 候选与部署指同一文件 | exit 1 | 不许互相顶替 |
| R2 伪造合法格式 `evidence.sourceHash` | exit 1 | 实物不符 |
| R3 `evidence.appliesTo` 错提交 | exit 1 | appliesTo |
| R4 指错源码（哈希对但文件错） | exit 1 | 实物不符 |
| R5 identity 表伪造 hash | exit 3 | 身份表与实物不符 |
| R6 `points=[unknown]` | exit 1 | 没有可验证的证据点 |
| R7 `input-retired` 标 `verified-native` | exit 1 | input-retired |
| R7b `verified-native` 缺原生证据字段 | exit 1 | nativePoint |
| R8 缺字段（StrictMode 不崩） | exit 3 | 缺字段 |
| R9 相对路径越界 | exit 3 | 越界 |
| R10 `evidence` 缺 `sourceHash` | exit 1 | sourceHash |
| R11 伪造 `headCommit`（不许自比） | exit 3 | headCommit |
| R11b 无任何权威源身份（不许自比） | exit 3 | 无法核实 |
| R12 `appliesTo` 与权威不一致 | exit 1 | appliesTo |
| R13 无 identity 时伪造 `nativeArtifactSha256` | exit 1 | native |
| R14 原生实物必须绑定本行声明 | exit 1 | nativeArtifactSha256 |
| R14b 原生实物一致 → PASS（正向） | exit 0 | — |
| R15 多证据点无 `primaryEvidencePath` | exit 1 | primaryEvidencePath |
| R16 `sourceHash` 全错但声明了 primary | exit 1 | sourceHash |
| R16b `primaryEvidencePath` 不在 points 内 | exit 1 | points |
| R17 `nativePoint` 写 `unknown` | exit 3 | nativePoint |
| R18 提交仅新增矩阵/测试后受审基线仍成立 | exit 0 | — |
| R19 真实源输入变更后证据哈希失配 | exit 1 | 实物不符 |
| R20 伪造受审基线（仓库不存在、未冻结） | exit 3 | 无法核实 |
| R21 `needs-investigation` 结构合法且 8/8 行未闭环 | exit 1 | 结构 VALID |
| R21b `unverified`+`needs-investigation` 不计入闭环 | exit 1 | closed=0 |
| R21c 自造 status | exit 3 | status 非法 |

### 3.3 删除守卫自证 G1–G11（21 项：**通过 20**，环境性跳过 1）

| 用例 | 结果 |
|---|---|
| G1 已登记范围内的目录必须删除且 after=0 | GUARD-OK |
| G2 前缀不符必须拒绝 | GUARD-OK |
| G3 前缀对但根越界必须拒绝 | GUARD-OK |
| G6 前缀/根都对但未登记必须拒绝 | GUARD-OK |
| G6b 未登记目标未被删除 | GUARD-OK |
| G6c 未许可负控生成物由收尾回收器收回（before=18） | GUARD-OK |
| G7 已登记根之下的嵌套路径必须拒绝（不放行嵌套） | GUARD-OK |
| G7b 已登记的根本身仍可删 | GUARD-OK |
| G4 reparse 点走根删除必须拒绝（不得穿透） | GUARD-OK |
| G4b reparse 目标未被穿透删除 | GUARD-OK |
| G4c 受控摘链必须成功且非递归 | GUARD-OK |
| G4d 摘链后目标完好、链接已去 | GUARD-OK |
| G9 未登记的链接必须拒绝摘链 | GUARD-OK |
| G9c 未许可链接由收尾回收器非递归摘除、目标完好 | GUARD-OK |
| G9b G9 目标收尾可删 | GUARD-OK |
| G5 已登记但不存在的目标视为无需删除 | GUARD-OK |
| **G8** 文件下建目录 | **GUARD-SKIP**（本环境允许在文件下建目录，条件不成立；跳过并明示，不伪报通过） |
| G5c 未登记且不存在的目标仍必须拒绝 | GUARD-OK |
| G10 收尾回收器对账外路径必须拒绝（不是无边界删除） | GUARD-OK |
| G10b 事前登记的输入由收尾回收器回收 | GUARD-OK |
| G11 祖先核验覆盖允许根自身及其上游（走查 7 层，CheckedRootSelf=True） | GUARD-OK |

---

## 4. 失败保留情况（不粉饰、不清零）

- **本轮 BLOCKED = 0**：总账 40 项全部交代（CLEAN=38、BLOCKED=0、无需动作=2）。
- **BLOCKED 语义**：删除守卫在拒绝、占用、删除失败、删除后残留四种情况下都返回 `Ok=false` 并带明确理由；`finally` 把它记为 `BLOCKED <绝对路径> before= after= 原因=`，**不静默当清完**，并计入非零退出。目标被占用时，原因是**删除前**核验得出的，不是删完再回填。
- **历史失败如实保留**：
  - 早先多次被管道/中断掐断的失败运行，其 `finally` 未跑完，遗留在 Temp 的目录**没有被写成「已清理」**；本轮单独清算并记账（见 §5）。
  - 检查器在真实矩阵上抓出的三个真实缺陷（坏引用 `src/EtgMultiplayerProjectileReflectionWire.cs:25`、29 行用错字段名 `sha256`、候选 DLL 只查单一位置）**已按事实修掉**；命名为「有透镜无权威」的 Goop 三行、以及 Phantom/复合特效/独立拥有者清单三行的**未查证否定结论已降级为待调查**，没有为凑 exit 0 改写结论。
  - 本轮另修两个真 bug（编码对齐、只读文件误判占用），均记录在案，见 §7。
- **矩阵可满足合同**：`$AcceptanceClosedStatuses = @('verified-native','verified-live')`；任何 `not-started`/`implemented-offline`/`needs-investigation`/`unknown` 都计入未闭环。`gapClass` 只是缺口分类标签，**不参与**「是否已验收」判定。

---

## 5. 清理全额

### 5.1 本轮（自检 runner 的 finally 总账）

```
-- 清理总量（本轮全额，含测试体内已回收项）：before=226004 after=0 deleted=226004；回收动作 39 次 --
--   其中测试体内（finally 之前）已完成：before=41 after=0 项=8；finally 本段：before=225963 after=0 --
--   总账 40 项交代情况：CLEAN=38 BLOCKED=0 无需动作=2 --
```

- 临时根：`C:\Users\17559\AppData\Local\Temp`；命名前缀：`etgm-issue14-`。
- 两套账**分离**：`Ledger` = 完整创建总账（先入账再创建，部分创建失败也留账）；`Permitted` = **被测删除器**许可集（只有显式许可才进）。未登记负控生成物「进总账、不进许可集」→ 被测删除器必须拒绝，收尾回收器仍能收回。**既不真漏账，也不存在无边界删除通道。**
- 在删除**之前**做活跃消费者核验：本轮同步子进程台账（PID 须已消失）+ 目标独占打开探测。

### 5.2 一次性清算（早先被中断的失败运行遗留，**不在**本轮总账内）

```
SWEEP candidates=70 reviewed=68 skipped=2
SWEEP deleted=68 before=593508 after=0 remains=2
```

- 68 个目录、**593,508 字节** → `after=0`。
- 余下 2 项经复核为**悬空链接**（指向的目标已被删、0 字节 0 条目），按同款边界/前缀/祖先核对后**非递归摘链**（未穿透目标）：`etgm-issue14-reparse-link-b21ed2b9…`、`etgm-issue14-unbooked-link-91f61d60…`。
- 清后扫描：`etgm-issue14-*` 残留 **`REMAIN=0`**。
- 一次性清算脚本：`local/issue14/sweep_stale_temp.ps1`（工作助手，非快照）。

---

## 6. 旧 `local` 残留的用途（逐类说明，非「留着好看」）

`local/issue14/` 共 **39 个文件 / 491,394 字节**（不随提交入库，属工作区）：

| 类别 | 文件 | 当前用途 |
|---|---|---|
| 证据身份表（**已被 §1c 取代**） | `identity.json`（2,623 B） | 与入库 fixture 内容相同的**工作区副本**。runner 默认输入已改为 `tests/fixtures/issue14-audit-source-identity-20261013.json`，本文件不再是运行依赖，仅作本地复算残留。**实测**：不给身份表时矩阵会多出 **9 项**「非主证据未在身份表 / 未逐点绑定实物」失败（判定仍为 `NON-PASS`，但证据绑定不再全绿）。 |
| Gitea 原始读取（**已消费**） | `issues-open-p1.json`(132,250)、`issue17-comments-p1.json`(125,208)、`issue4-comments-p1.json`(45,369)、`issue6-comments-p1.json`(30,828)、`commits-p1.json`(28,955)、`issue19.json`(23,346)、`issue21.json`(12,409)、`issue5.json`(8,686)、`issue18.json`(7,397)、`issue4.json`(5,245)、`issue15.json`(4,948)、`issue14.json`(4,708)、`issue6.json`(4,520)、`issue13.json`(4,487)、`issue9.json`(4,442)、`issue12.json`(4,420)、`issue10.json`(4,416)、`issue7.json`(4,290)、`issue8.json`(4,239)、`issue11.json`(4,230)、`releases-p1.json`(3,762)、`issue14-comments.json`(2,068)、`milestones.json`(1,523) | 本轮八组矩阵行的**议题出处**，**已被本轮消费完毕**。需要时用 `tools/gitea_api.ps1`（或 §6 的读取助手）**重读 Gitea** 即可 —— **不**以「出处会断 / 可能复算」作为永久保留理由。快照**不是**当前真相，Gitea 变化后必须重读。 |
| 读取/转换助手（**在用**） | `read_gitea.ps1`(746)、`show_issue.ps1`(375)、`show_comments.ps1`(723)、`show_one_comment.ps1`(359)、`batch_issues.ps1`(306)、`batch_show.ps1`(270)、`summarize.ps1`(1,374) | 逐页读 Issue/评论、按 id 去重并计数对账的入口；后续复核 Gitea 仍要走它们（不重建索引）。 |
| 矩阵维护助手（**一次性，已完成**） | `rebind_matrix_hashes.ps1`(3,528)、`build_identity.ps1`(1,606)、`bind_check.ps1`(2,462)、`hashes.ps1`(315) | 恢复 29 行 `sourceHash`/`primaryEvidencePath`、生成身份表。**已完成使命**；保留用于复算同一批哈希。 |
| 探针脚本（**已完成**） | `probe_fence.ps1`(1,480)、`diag_audit.ps1`(461)、`list_src.ps1`(400) | 围栏/行尾解析探针、检查器输出摘要、src 清单。一次性。 |
| 清算助手（**在用**） | `sweep_stale_temp.ps1`(2,620) | §5.2 的一次性清算；保留以备再次出现中断残留。 |

**诚实声明（当前不可执行 → `BLOCKED`）**：这批文件（Gitea JSON 快照 + 手写 `.ps1`）**不在 `tools/prune_local.ps1` schema 3 的可删单文件范围**内——
schema 3 只接受本仓库 `local/` 内**已审的可再生单文件**（`.exe` / `.log` / 工具生成的 `.cs`），且必须有**事前**来源回执；
而本类残留**没有事前来源回执**。因此它们**当前不可通过 schema 3 清理**，记为 **`BLOCKED`**：
**不补录回执、不改名、不搬移、不换方式、不绕过**，也不为清理而降低产品验收。
它们**不是**产品输入，**也不是**永久保留理由；需要出处时**重读 Gitea** 即可，快照存续与否不构成约束。

---

## 6b. 证据身份表（`local/issue14/identity.json`）能否随审查包入 Git？

> **本节结论已被 §1c 落地取代（保留原始分析）**：用户批准了必要输入入库，落点是
> `tests/fixtures/issue14-audit-source-identity-20261013.json`（受审快照，不随产品改动重算），
> runner 默认身份输入已指向它。**下面的「为什么不入库」分析针对的是 `local/identity.json` 这种
> 「随源码随时重算」的派生物**——那种东西确实不该入库；入库的是**固定受审快照**，性质不同。
> 未加自动重绑工具，旧 `local` 助手也没入库。

**结论：不建议入库；给复算入口即可。** 理由与可复算路径如下。

**为什么不入库**：

1. 它是**派生物**，不是证据本身：内容是 23 个 `src/*.cs` 的 SHA256 表，**值随产品源码变化**。
   当前工作区已有 6 个 `src` 文件处于未提交修改状态，任一被改，表立即过期。
2. 入库会让「证据绑定」**看起来长期有效**，实际指向陈旧字节——这正是本任务明令禁止的
   「用文件存在 / 陈旧绑定充当完成」。表格越权威，过期后误导性越强。
3. **没有为当前绿任意重绑定其它工人的新源码**：表中 23 项全部取自**受审基线** `23dde1d…`
   对应的文件内容；不存在「为了让检查器变绿而把哈希改指其它工人未验收新源码」的操作。

**可复算入口（明确）**：

```powershell
# 1) 重算：按矩阵各行 evidence.points 重算真实 SHA256，输出身份表
pwsh -NoProfile -File local/issue14/build_identity.ps1 `
  -MatrixPath docs/current/issue14-sync-acceptance-matrix-20261012.md `
  -RepoRoot <repo> -OutPath <out.json>

# 2) 校验：拿新表跑检查器（不给表时实测多出 9 项「非主证据未在身份表 / 未逐点绑定实物」失败）
pwsh -NoProfile -File tools/audit_player_visible_sync.ps1 `
  -MatrixPath docs/current/issue14-sync-acceptance-matrix-20261012.md `
  -RepoRoot <repo> -WorkspaceIdentityPath <out.json>
```

**如果主审坚持要入库**：可入，但必须同时满足两条——① 明确标注该表属于**受审基线** `23dde1d…`、
源码一变即失效（不是长期基线）；② 一并纳入 40 行的重算脚本，否则第三方无从复算。
**注意**：`build_identity.ps1` 当前位于 `local/issue14/`（工作区，未入库），
把它与身份表加入提交路径**超出本轮已授权路径集合**，需主审明确批准后我再动。

---

## 7. 本轮修掉的真实缺陷（都在冻结之前完成）

1. **Goop 三行定性错误**（矩阵正确性）：原写「实现缺失 / 有透镜无权威」，实读调用链后不成立——`src/EtgMultiplayerGoop.cs:505` `InstallGoopHooks` 装了 5 个原生原语 postfix（`:513-517`）、六个变换入口（`:523-540`）、`DoGoopEffect`/`DoTimelessGoopEffect` 前后缀（`:547-558`）、`ProcessGameActor` 前缀 + transpiler（`:559-563`）、`IgniteCell` postfix（`:566-571`）；`src/EtgMultiplayerGoopNativeAdapter.cs:287-308`/`:321`/`:471` 是真实恢复与批量写回路径。已改为「覆盖不全 / 缺原生证据」并同步优先级表。
2. **排他性断言不成立**：「唯一契约式 transpiler」被 12 个文件、40 余处 shape 抛错反证；「同伴音频/武器音频均无入口」被 6 处直接 `AkSoundEngine.PostEvent` 反证（并区分捕获入口与播放入口）。
3. **三行自相矛盾**：Phantom / 复合特效 / 独立拥有者清单的机读字段说「实现缺失」，同行正文却写「应降为待调查」。为此给检查器加了 `needs-investigation`（可满足、永不闭环），三行降为 `unverified` + `needs-investigation`。
4. **子进程输出编码**：pwsh 被重定向时按**系统 ANSI 代码页**（本机 CP936）输出，而父进程 `Console.OutputEncoding` 是 UTF-8 → 中文理由全变乱码，导致 **12 条负控「退出码对了但原因没命中」的假失败**。已显式对齐代码页。
5. **只读文件误判占用**：git 松散对象是只读的，`ReadWrite` 独占必被拒 → 假 BLOCKED。已加只读独占回退。
6. **空数组退化**：`return @(...)` 返回空数组时被 PowerShell 展开成 `$null`，StrictMode 下 `.Count` 直接抛错（守卫在真要拦东西时崩掉）。已改 `@(Get-ReparseChildren ...)`。

---

## 8. 严格性更正：`FileShare.None` 到底证明了什么（**抠死，不许说满**）

**此前表述（错误，已作废）**：「独占打开成功 ⇒ 证明了任何进程都不持有任何句柄。」

**准确表述（本文件与后续所有报告一律采用）**：

> 以 `FileShare.None` 打开成功，只证明**在该时点**该文件不存在与之共享冲突的打开句柄。
> 它是**时点性的、必要而不充分**的核验，**不是**内核级句柄穷举。它**不能**证明：
> ① 该时点之后（删除动作之前）不会出现新的占用——存在 TOCTOU 窗口；
> ② 目录层级（父目录重命名/删除）不存在竞争；
> ③ 只读回退分支下以只读独占打开所覆盖的范围之外的占用；
> ④ 未被枚举到的对象（本轮只枚举目标之下的文件，不含目录项与祖先链上的句柄）。

对照表：

| 检查 | 证明了 | **没有**证明 |
|---|---|---|
| 本轮同步子进程台账（PID 已消失） | 本进程启动过的子进程都已结束 | 系统内其它进程未持有目标 |
| `FileShare.None` 独占打开 | 该**时点**无共享冲突句柄 | 之后的占用、目录竞争、内核级穷举 |

**已知不精确点（历史记录，已在 §1c 更正）**：`tests/test_audit_player_visible_sync.ps1` 在身份 `D45A5C63…` 那一版里，`Test-TargetQuiescent` 的函数注释与行内注释写作「独占成功即证明当前进程与其它任何进程都没有持有该目标句柄」——属**过度断言**。该注释**已在 §1c 的有限解冻中按下面的准确表述替换完毕**；此处保留记录，不改写当时的事实。

```
# 以 FileShare.None 打开成功只证明**该时点**不存在共享冲突的打开句柄，
# 是必要而不充分的时点核验，不是内核级句柄穷举；不能证明随后（TOCTOU 窗口内）
# 出现的占用，也不覆盖目录层级的重命名/删除竞争。
```

---

## 9. 并发与助手核验（准话，不编）

**问：MATRIX-SMITH 到底真跑过没有？**

**答：跑过。** 准话如下：

| 项 | 值 |
|---|---|
| 我的别名 | MATRIX-SMITH（**这是我给的别名，不是它的注册名**） |
| 准确 ID | `8ad68c8a-3295-4472-be9b-a7414697f99c` |
| 注册标签 | 「矩阵新语义一致性核查」 |
| 类型 | `subagent`（**进程内子代理**，depth=1，父会话 = 我的会话 `f4312e9a-f3df-4668-bf94-de8ea0b5e450`） |
| 终态 | `inactive`（已结束，非运行中） |
| 产出 | 六节审计报告（矩阵结构普查、引用存在性、29 行 sourceHash 全量实算、行号越界、排他性断言反证等），已消费并据此修矩阵 |
| provider | **无法核实**——该工具未向我暴露 provider/model 字段，**我不编** |

**问：真实并发总数？**

- **累计创建 14 个 subagent，当前 0 个在运行**（全部 `inactive`，逐个核验于 `list_agents` 输出）。
- 14 个 ID 全表：`6aafa48b-065d-47b0-957c-00fdb50b8701`、`596bbc0b-dbdf-4df7-b6fe-ac200b3ffc2d`、`0f786688-fa42-4d4c-9d89-6c851ba94e99`、`75a21823-a965-4f9a-843f-604d3f0f9f98`、`b31b8b39-848b-42dc-beb1-519932c22311`、`6a0166c3-fb8f-4448-83e1-3cfe42ff8481`、`83b2e450-2978-4674-9b68-b2fc6192a5dd`、`79764d59-2d04-47d4-ba68-fd0a83f86e91`、`a28d1d3d-f7d4-47a1-a75e-5073c0076934`、`2808d958-4253-40d8-8da0-33c5ad3c632b`、`ad588746-e64b-43eb-b500-c35354e28ef9`、`3dd2f2e5-d59d-40ba-9e1f-8524b2fb4e6d`、`8ad68c8a-3295-4472-be9b-a7414697f99c`、`986303b6-63ad-424f-90d8-c620b22e92d0`。
- **峰值并发**：该工具**不记录**历史峰值并发数。可核实的是「累计 14 / 当前 0」；我不为峰值编数字。
- **计费归属与提供方：不可核实**。全部条目是我从 `list_agents` 读到的**进程内子代理**记录（`type=subagent`、`depth=1`），
  但该工具**不暴露** provider / model / 计费归属字段——因此**不得声称「不占 DSH 额度」**（同样不得声称占用多少），
  **计费、提供方、历史峰值三件均记为不可核实**，本表到此为止，不外推。
- **本表是 D 的自报，不是独立确认**：主审**没有**可直读我这侧内部 `list_agents` 的证据，
  因此上表只能作为 D 的声明记录，**不得**当作已被独立核实的并行事实。
- 本轮（用户下达「保持 D 本人实施」之后）**未再派任何 subagent / 新 Run / 其它 provider**，后续也不再派。

---

## 10. 边界与未决

- **未做**：未提交、未推送、未关闭 #14、未宣称全 Goal 完成。
- **已授权的文档集成准备**（2026-10-13）：本文件、`docs/current/PROJECT_STATUS.md` 与 `docs/current/NEXT_GOAL.md` 的必要段落、`docs/README.md` 的导航行，以及 §1c 的**必要输入入库**（`tests/fixtures/issue14-audit-source-identity-20261013.json`）与 runner 的有限解冻。**未**创建第二份实时总摘要；**未**因「工具离线通过」改动任何产品完成状态；其他公共台账未动。
- **未触及他人工作**：`git status` 中其它 worker 的改动（`src/EtgMultiplayerMod.cs`、`src/EtgMultiplayerProjectileReflection*`、`src/EtgMultiplayerRoom*`、`docs/current/DIAGNOSTIC_LOG_FETCH_PROMPT.md`、`docs/current/issue17/19/21-dsh-*-review-*.md` 等）一个未动；这些改动**均未获接受**，不得写成已接受。
- **并行事实（勿沿用旧说法）**：当前磁盘正式插件是未接受候选 `0305E2F2…696293`，**V47 仍是最近接受的原生检查点**；
  **顶层 DSH 共 10 个已派**，第 10 个是 **J**（任务 **#8**，见 comment 284）。
  **#19（C）以最新段为准**：**第三轮主审 `143/0`、0 跳过、`exit 0`、源身份 STABLE、新 Temp `12,587 → 0 B`**
  （#19 comment 286 已登记）；但这只是**离线层通过、并未被接受**——真实**飞书通道 / 凭据归属 / 产品输出祖先 TOCTOU**
  均**未验收**。更早的 **138 整轮失败**与 **142 失败**记录**保留**，不清零、不改写。
  B 诊断与 A 反射未获接受；新 E/F/G/H 在实施。
  **并发核验口径**：按 **Orca 任务句柄 + 实际 task-specific 工作**核验，**不得**用本机 pwsh 进程计数代替
  （一个 agent 可能对应多个 pwsh 进程，也可能一个 shell 都没有），也不把派单数当恒定并发值。
  内部 subagent 的历史按 §9 记为 **D 的自报、未获独立确认**，**不抹掉、也不当作已核实事实**。
  协调规则：主审只分配审查、DSH 实现，连续 12 次明确余额耗尽才由主审接手（当前 0）。
- **等用户审核后走 `sync_gitea`**：三件套以 `refs #14` 明确路径提交；提交信息**不使用**关闭关键词（#14 的验收条件未被满足，机制验收仍是 `NON-PASS`）。本文件与两份公共状态文档一并作为本轮集成路径。
