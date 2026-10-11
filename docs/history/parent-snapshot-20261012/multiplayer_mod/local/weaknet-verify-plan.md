> 交付物目标路径：`local://weaknet-verify-plan.md`（= `multiplayer_mod/local/weaknet-verify-plan.md`）。本 subagent 工具集为 read/grep/glob/web_search/yield，**无写文件能力**，故全文如下，请主 agent 原样落盘。
>
> 全部参数名/字段名/文件名均现场 grep 复核（tests/run_four_player.ps1、tests/run_r1_dungeon.ps1、src/*.cs、tests/*.cs、build/four-player/<run>/），未使用 .codegraph/。行号以 2026-09-20 当日工作区为准；docs/execution-todo-2026-09-19.md 正被并发修改，引用前请复核行号。**不确定项一律标注「不确定」或 ⚙ 需裁定，未做推断性补全。**

---

# 弱网专项复验执行方案（P0-1 / P0-2 / P0-3 / P1-2）

## 0. 全局前置与红线

| 事实 | 出处（已核实） |
|---|---|
| 四开 runner **不可并发**：有 EtG 进程即 throw | `run_four_player.ps1:122`（Close existing game instances first.）、`run_r1_dungeon.ps1:66`（Existing EtG process detected.）|
| 弱网由 runner 自己起的 `UdpFaultProxy.exe` 注入，客户端走代理 | `run_four_player.ps1:266-268`；启动后打印 `NETWORK_PROXY PID=… oneWayLatencyMs=… jitterMs=… lossPercent=… duplicatePercent=…` |
| `-LatencyMs 80` 单独给时**自动**补 `jitter=20` ⇒「80±20ms」就是 `-LatencyMs 80 -JitterMs 20` | `run_four_player.ps1:265`（`$effectiveJitter = if ($JitterMs -gt 0) { $JitterMs } elseif ($LatencyMs -gt 0) { [int]($LatencyMs / 4) } else { 0 }`）|
| 注入身份落盘可核对 | `<run>/inputs/effective-fault.json`，实测形如 `{"id":"flags-80-20-3-0","latencyMs":80,"jitterMs":20,"lossPercent":3,…}`（build/four-player/r1-20260920-021933-837/inputs/effective-fault.json）|
| dungeon 入口要 Windows PowerShell 5.1 | `run_r1_dungeon.ps1:41-43`（PSEdition Core 直接 throw）|
| 输出目录必须落在 build/four-player 下且**不得同名已存在** | `run_r1_dungeon.ps1:72-74` |
| 每跑必做随机时刻四窗口截图 | `execution-todo:37-41`：`tests/capture_four_windows.ps1 -Count N -MinSeconds a -MaxSeconds b`，**必须在 game 启动后立刻开始**（晚了窗口已关 ⇒ `windows=0`）|
| 逐端原始行所在地 | `<role>/player.log`；周期诊断行前缀 `[diag] tag=<role>,`；帧计量行前缀 `PROFILE window=`（实测于 build/four-player/r1-20260920-021933-837/B/player.log:843 等）|

**串行顺序建议**（代价从低到高，先做能绿的）：`P0-3 离线门` → `P0-3 currency(干净)` → `P1-2 pickups(干净→弱网)` → `P0-1 dungeon T06-01(干净→弱网)` → `P0-2 stutter(80/20/3 → 150/50/10)`。

---

## 1. P0-1 Goop 修复：专项弱网复验待做

### 1.1 它到底在验什么 + 历史判据出处

**一句话**：弱网下客户端能否把主机发来的 goop 基线**收齐并装上**（`got==expected`、`installs>0`、`chunks>0`），并且「cut 停滞 → 反复要 baseline」**不会**把 install 队列推成单调增长。

历史断言原文：

- `docs/execution-todo-2026-09-19.md:152` ——「离线/夹具：构造"cut 停滞 → 重复 baseline announce"场景，断言**不会**出现 install 队列单调增长」
- `docs/execution-todo-2026-09-19.md:153` ——「四端：`environment` 场景，断言 `applied == verified`（或差距有界且收敛）」⚠️ **此条在 runner 里没有机械实现**（见 §1.7 ⚙④）
- 对应修复的合并判据：`docs/nonhost-lag-consolidated-2026-09-19.md:135`（「Goop 修复循环止血：repair 缺什么补什么、重试有上限、install 队列背压/限流；diag 增加 `applied vs verified`、`queued cells`、`unresolved`」）
- 遗留原文：`execution-todo:169` ①「未在**弱网/丢包**下复跑"cut 停滞 → 重复 baseline announce"专项反例（限流与背压的收益需弱网量化）」
- 修复落点（供对照）：`execution-todo:157-159`（`GoopFreshBaselineRepeatSeconds=2s` / `goopBaselineRequestedAt` / `GoopBaselineRepeatSeconds=1.5s` / 背压 `goopBaselineBackpressureRejects`）、`:190-194`（`TickGoopBaselineWatchdog` TTL 3s + `goopBaselineAssemblyTimeouts` + `:at`）
- 已发生的弱网实测：F.2（`execution-todo:2194-2208`，风暴未发生、`fbt0 / brs≤1`）与 F.12（`:2404-2408`，`got=387 installs=3`；修前 t≈101s 仍 `got=0 installs=0`）

### 1.2 精确命令（参数名均已 grep 到）

```powershell
# 主验收跑（与 F.2 / F.12 逐字一致的口径）
powershell -NoProfile -ExecutionPolicy Bypass -File multiplayer_mod\tests\run_r1_dungeon.ps1 `
  -Scenario dungeon -RoleCount 4 -CaseSet T06-01 -LaunchGame `
  -CandidateProfile build\candidates\r8-<当前build的sha12>-p64-<name>.json `
  -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3 `
  -TimeoutSeconds 600

# 干净链路回归（F.9 纪律：任何改动都必须干净+弱网双跑）
… 同上，去掉 -LatencyMs/-JitterMs/-PacketLossPercent
```

- 等价入口：`run_four_player.ps1 -Scenario dungeon -RoleCount 4 -CaseSet T06-01 -LaunchGame -CandidateProfile <json> -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3`（`:76-83` 原样转发这些名字）。直连 `run_r1_dungeon.ps1` 少一层转发。
- 参数名核实：`run_r1_dungeon.ps1:1-34` param 含 `-Scenario -RoleCount -CaseSet -TestLayout -FacilityCheck -Seed -FaultSeed -FaultScript -CandidateManifest -CandidateProfile -CaseManifest -WorkloadManifest -EffectiveCombatSeconds -ReconnectMode -LateJoinRole -LateJoinMarkerTimeoutSeconds -RoleCharacters -OutputDirectory -CompileOnly -LaunchGame -AllowDraftCases -HeartbeatTimeoutSeconds -LatencyMs -JitterMs -PacketLossPercent -DuplicatePercent -TimeoutSeconds -RoomSet`；`run_four_player.ps1:1-71` 有同名项（注意 `run_four_player` 的 `-PacketLossPercent` 上限 30，`run_r1_dungeon` 是 100）。
- **端数**：`-RoleCount 4`（默认即 4；主机=A，roles=`@('A','B','C','D')[0..($RoleCount-1)]`，`run_four_player.ps1:98`）。
- **`-CaseSet T06-01` 不可省**：`facility` 用例集按定义返回空选择（`execution-todo:1546`），会触发「零用例不得判 PASS」的 E1/E2 门（`:521-551`）。
- **`-LaunchGame` 必给**：否则 `run_r1_dungeon.ps1:39-40` throw `R1_LAUNCH_DISABLED`。
- **`-CandidateProfile` 实质必给**（硬前置，见 §1.6）：不给则要求 build 与 deployed 两个 DLL 都哈希等于冻结基线 `0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`（`:47,53,147-150`）。
- **时长**：默认 `-TimeoutSeconds 600`（清单里出现过 600 与 720 两种写法，默认值即 600）；弱网会触发夹具侧期限放大（`tests/ScenarioCoordinator.cs:78`：`if (plan.lossPercent > 0 || plan.latencyMs >= 50) scale = Mathf.Max(scale, 8f)`）。历史该用例弱网 t≈37s 出结果、整体 run 90–180s 量级（F.10/F.12）。

### 1.3 产物与读数（真实文件名）

逐端（`<run>/<role>/`）：
- `T06-01-1-observations.tsv` ← **主证据**
- `T06-01-1-result.tsv`、`case-trace-<role>.tsv`、`dungeon-<role>.tsv`
- `player.log`（`[diag]`/`PROFILE` 原始行）、`result.log`、`result.ok`、`dungeon-case-T06-01.ok`

顶层（`<run>/`）：`result.json`、`inputs/effective-fault.json`、`inputs/selected-cases.json`、`control/commands.tsv`、`fault/<client>-delivery.tsv`、`fault/<client>-packets.bin`、`EtgMultiplayerMod.dll`、`EtgFourPlayerScenario.dll`

判定字段（**逐字**）：

| 抓手 | 字段/格式 | 定义点 |
|---|---|---|
| 基线安装 | `baseline-check` 行：`expected=… got=… introNormalized=… mismatch=… installs=… cells=… resident=… residentEmpty=… keep=… chunks=… parts=… reports=…` | `tests/TestDungeonEffectsCases.cs:3977-3995` |
| 装上了什么 | 产品断言名 `client baseline install matches the host's native cells` | `TestDungeonEffectsCases.cs:3966` |
| 背压/限流 | `[diag]` 行 `g=`→`gb=` 段：`:pt<sent>/<received>`、`:rc`、`:ah`、`:mc`、`:pd`、`:bd`、`:lo<x>/<peak>f<n>`、`:rb`、`:rd<readFromSocket>-><handedToPacket>`、`:va<verified−applied>`、`:qc<install 队列深度>`、`:bp<背压拒收>`、`:at<装配超时>` | `src/EtgMultiplayerGoopBaseline.cs:1079-1120`（`:va/:qc/:bp/:at` 在 `:1114-1117`）|
| 限流器 | `g=` 段 `:fbt<goopFreshBaselineThrottled>`、`:brs<goopBaselineRequestsSuppressed>` | `src/EtgMultiplayerGoop.cs:946-948` |
| 事件行 | `Goop baseline <id> announced: N chunks`、`Goop baseline <id> verified: N chunks, M cells queued for install`、`Goop baseline <id> applied: …`、`Goop baseline <id> incomplete after 3s (chunks=x/y …)`、`Goop repair <n> (…): cut=… expected=… unresolved=… gaps=…`、`Goop repair gave up after 32 attempts: unresolved=…` | `EtgMultiplayerGoopBaseline.cs:854-858` 等；实测样例 build/four-player/r1-20260920-021933-837/B/player.log:1344,1347 |
| 帧耗 | `BURST-PLUGIN frame=<ms>ms plugin=<ms>ms … phases: …`、`PROFILE window=10.0s frames=… worst=…` | 实测于上述 player.log |
| 端到端门 | `R1-CASES selected=N executed=N facilitySelfCheck=…`（`:551`）、`R1_RESULT infra=… product=… protected=… run=…`（`:631`）、`RESULT role=… infra=… product=… checks=… failures=…`（`:634`）、`FOUR-PLAYER-PASS <run>`（`:756`）、退出码（`:757-759`：infra 非 PASS→2，product FAIL→1）|

### 1.4 通过 / 失败判据（机械可判）

1. **主判据（接收端 B，F.12 口径）**：`T06-01-1-observations.tsv` 中 `baseline-check` 行满足
   `got == expected`（历史值 387）**且** `installs > 0` **且** `chunks > 0`。
   - 修前观测（同档位）：`got=0 installs=0 chunks=0 parts=11..14`（`execution-todo:2358`、`:2391-2394`）。
2. **案级**：该端 `T06-01-1-result.tsv` 含 `PASS PASS`，`case-trace-<role>.tsv`/`dungeon-<role>.tsv` 记 `product-pass`。
3. **整跑**：stdout 出现 `R1_RESULT infra=… product=PASS` 且末尾 `FOUR-PLAYER-PASS <run>`。
4. **不回退（背压生效）**：跨 `[diag]` 采样，`:qc` 不得单调增长（允许 >0，但必须回落；具体阈值 ⚙③）；`:va` 不得持续正增长（`verified−applied` 差收敛）；`:mc`（missingChunks）不得持续增长。
5. **看门狗真的工作**：`:at` 允许 >0（弱网下装配超时是**预期**），但每次 `Goop baseline <id> incomplete after 3s` 之后必须能看到新的 `announced`/`verified` 行。
6. **诚实口径**：`infra=INVALID` 在弱网跑批里可能因协调阶段提前收尾出现（`execution-todo:2579-2581`）——**product=PASS 才是本项验收目标**，但报告里必须如实写明 infra 值。

### 1.5 反例（怎么证明判据真能红）

- **A（推荐，无需旧构建）**：同命令把丢包抬到 `-PacketLossPercent 10`（必要时 15）。机制：F.10/F.11 已证明「第 9 块分片全丢 ⇒ `parts=11..14 / chunks=0 / installs=0`」（`execution-todo:2358,2375-2377`）。跑完读 `:at`/`:mc`/`parts` vs `chunks` 的缺口。
- **B（清单原设计的抓手）**：`execution-todo:152` 的「cut 停滞 → 重复 baseline announce」用 `:fbt`/`:brs`/`:bp` 计数。⚠️ F.2 实测该档 **`fbt0 / brs≤1`**（`execution-todo:2207-2208`）⇒ **这一支在 80/20/3 下不会被点亮、收益不可量化**；要点红必须上更高丢包档或更长清场窗口（属 ⚙①）。
- **C（真·修前对照）**：`build/candidates/r8-e6ff33e14d89-p64-maint.json`（`E6FF33E1…`，P1-1 那版）是 P0-1/E6 修复**之前**的构建代 profile；但工作区**只有 profile（输入清单+哈希），没有对应 DLL**（`build/_counterexample_*` 只覆盖 R9–R10 的 5 个案例）⇒ 想跑修前必须重建那版源码，属 ⚙②。

### 1.6 前置条件与坑

- **必须 4 端**；`A` 是主机（客户端才走代理注入）。
- **产品哈希硬前置（最容易踩）**：`run_r1_dungeon.ps1:147-150` 要求 `multiplayer_mod/build/EtgMultiplayerMod.dll` **与** `BepInEx/plugins/EtgMultiplayerMod.dll` 的 SHA256 都等于 `$testedProduct`；`$testedProduct` 默认是冻结基线，只有传 `-CandidateProfile` 才会被 profile 的 `productSha256` 覆盖（`:52-60`）。给错 profile ⇒ `INVALID product for candidate <id>`。
- **源码必须与 profile 逐文件对齐**：给了 profile 后会逐个校验 `profile.inputs` 的 SHA256（`:163-170`），**跑之前不要动 `src/`**，否则 `Profile input differs`。candidate JSON 由 `build/_r8_make_profile.py` 生成（`execution-todo:169` 的遗留②已把这条流程理清）。
- **两种候选凭据别混**：四开 runner 的 `-CandidateManifest` 吃 **TSV 清单**（列 `Item/Path/Hash`），喂 JSON 会 throw `missing Item column`；JSON **profile** 是 dungeon 入口与契约门用的（`execution-todo:169`）。
- **特定楼层/房间/道具**：用例自带（T06 房间 + 主机原生 goop 源），**不需要**手工改存档或选房间；`-RoomSet` 保持默认 `all`（P5-24 的正解命令是 `-RoomSet all -CaseSet T06-01`，见 `execution-todo:2114`）。
- **接收端角色约定**：基线清空/安装/逐格比对全部在 **B** 上跑（`tests/TestDungeonEffectsCases.cs:3925-3931` 注释），主证据在 B。
- **不要与其它 runner 并发**；跑前 `Get-Process -Name EtG` 必须为空。
- 运行期**不得改 `src/`**（否则 profile 输入校验失败，见上）。

### 1.7 ⚙ 需要用户裁定

1. **反例用哪种**：(a) 当前构建 + 提高丢包档（10%/15%）；(b) 批准重建修前候选并部署（会改动 build/ 与 BepInEx/plugins/ 的冻结字节，与本轮验收的冻结纪律冲突）。
2. **要不要在跑完弱网后强制同命令干净回归**（F.9/F.12 纪律是「必须」；时间紧时是否可省）。
3. **`:qc` 的「不单调增长」阈值**：仓库里没有任何常量/门限，需指定（例如「末次 `:qc` 必须为 0」或「`:qc ≤ 192`」，192 = 每帧 install 预算量级）。
4. **清单 `:153` 的 `applied == verified` 判据缺实现**：`environment` 场景的 runner 门只校验 `environment.tsv` 的 `slot/layout/seed` 一致（`run_four_player.ps1:1634-1644`），而该 TSV 实际列为 `role slot character floor seed tileset layout rooms x y remotes ghosts nativeScene nativeNext`（实测 build/four-player/20260917-134226-128/A/environment.tsv），**不含** applied/verified ⇒ 请裁定：把该判据改挂到 `gb=` 的 `:va`（「弱网跑里 `:va` 有界且收敛」），还是新增 environment 侧断言（属行为/夹具变更）。

---

## 2. P0-2 内核缓冲补偿：弱网验收待做

### 2.1 它到底在验什么 + 历史判据出处

**一句话**：弱网 + 成批流量（burst）下，**应用层**不得发生可计数的丢弃（`pumpOverflow == 0` / `pumpOverflowBytes == 0`），且内核 `PendingBytes` **不持续贴近**实际回读的接收缓冲上限。

历史断言原文（逐字）：

- `docs/execution-todo-2026-09-19.md:187` ——「**验收**：弱网（80±20ms/3%、150±50ms/10%）下断言 `pumpOverflow == 0` 或 burst 后 5s 回稳；`PendingBytes` 不持续贴近上限」
- 措辞红线（`:182`）：**不得**把 `kernelPendingBytesMax=4MiB` 写成「内核已经丢包」；要证明溢出须组合 `ReceiveBufferBytes` 回读值 + `PendingBytes` 长期贴近上限 + `pumpHardStop`/`pumpLeftoverPeak` + `goopChunkReadFromSocket → goopChunkHandedToPacket` 缺口
- 对应修复判据：`nonhost-lag-consolidated-2026-09-19.md:136`（「内核缓冲溢出补偿与重同步（M10 加码）：溢出计数告警 + 关键有序流（goop baseline/descriptor）丢包后主动重拉」）
- 已做的弱网验收（80/20/3）：F.3（`execution-todo:2216-2238`）；**150±50ms/10% 档明确未跑**（`:189`「（150±50ms/10% 档未跑）」）
- 字段落点（现场核实为 `src/EtgMultiplayerProfiler.cs:1217-1226`；清单里的行号 `execution-todo:191-192` 是当时的行号，已漂移）

### 2.2 精确命令

```powershell
# 档 1：与 F.3 逐字一致（80±20ms / 3%）
multiplayer_mod\tests\run_four_player.ps1 -Scenario stutter `
  -StutterSeconds 25 -StutterEnemies 60 -StutterVariant churn `
  -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3

# 档 2：清单要求但从未跑过的档（150±50ms / 10%）—— 换注入参数，其余逐字不变
multiplayer_mod\tests\run_four_player.ps1 -Scenario stutter `
  -StutterSeconds 25 -StutterEnemies 60 -StutterVariant churn `
  -LatencyMs 150 -JitterMs 50 -PacketLossPercent 10

# 对照（同负载、不注入）：去掉三个注入参数即可（F.3 的对照实验口径）
```

- 参数名核实：`run_four_player.ps1:10-20` 有 `-StutterSeconds`、`-StutterEnemies`、`-StutterVariant`（ValidateSet('churn','resident')）、`-StutterBBasis`、`-StutterFire`、`-StutterFps`、`-Gameplay`、`-StutterHeavy`、`-StutterFlood`、`-StutterFloodIds`、`-StutterOutage`；`:2-6` 有 `-TimeoutSeconds/-LatencyMs/-JitterMs/-PacketLossPercent/-DuplicatePercent`。
- **不需要 `-LaunchGame`**：`-Scenario stutter` 不走 dungeon 转发分支，runner 自己 `Start-Process EtG.exe`（`:431`）。
- **`-RoleCount`**：默认 4，**用默认值**。
- 时长：`-TimeoutSeconds` 会被自动抬高到 `StutterSeconds + 240`（`:103-106`）⇒ 25s 负载 → 265s 上限。
- 注意：这是**合成搅动负载**档（`-StutterEnemies 60` churn），不是真实玩法档。

### 2.3 产物与读数

逐端：`<role>/result.log`、`<role>/result.ok`、`<role>/player.log`、`<role>/stutter-workload.tsv`、`<role>/save/`
顶层：`stutter-summary.csv`、`result.json`、`proxy-statistics.tsv`、`proxy-ready.ok`、`fault-results.json`、`inputs/effective-fault.json`、`inputs/effective-workload.json`

判定字段（逐字）：
- **PROFILE 行**（每 10s，`src/EtgMultiplayerProfiler.cs:1213-1226`）：
  `kernelPendingBytesAvg=` / `kernelPendingBytesP95=` / `kernelPendingBytesMax=` / `pumpOverflow=` / `pumpOverflowBytes=` / `pumpHardStop=` / `pumpLeftoverPeak=` / `recvBufferBytes=`
  实测样例（F.4 弱网 B 端）：`kernelPendingBytesMax=1676 pumpOverflow=0 pumpOverflowBytes=0 pumpHardStop=7 pumpLeftoverPeak=2820 recvBufferBytes=4194304`
- **STUTTER 行**（每端 `result.log` 最后一条 `^STUTTER `）：runner 强制要求的键 —— `frames`、`frameP50`、`frameP95`、`frameP99`、`pluginP95`、`pluginP99`、`rxP95`、`rxP99`、`stalls50`、`netStalls`（`run_four_player.ps1:2380-2389`）
- **负载窗口行**：`<role>/player.log` 里 `STUTTER-WORKLOAD-WINDOW w<n> sec=… enemies=x/y room=… floor=… bullets=… shots=… spawned=… killed=… pkt=<n>/<bytes> goop=x/y pickups=… pickupsGone=…`（实测样例末尾含 `CLEARED` 标记）
- **注入身份**：`NETWORK_PROXY …` stdout 行 + `inputs/effective-fault.json`
- **端到端门**：`FOUR-PLAYER-PASS <run>` / `FOUR-PLAYER-PRODUCT-SUMMARY checks=… failures=…`（`:2698,2704`）

### 2.4 通过 / 失败判据

1. **主判据**：每个角色每一段 `PROFILE` 行都满足 `pumpOverflow == 0` 且 `pumpOverflowBytes == 0`（应用层零丢弃）。历史读数：F.3 四端全 0（`execution-todo:2221-2227` 表）。
2. **不贴上限**：`kernelPendingBytesMax` 必须远小于同行的 `recvBufferBytes`（历史：峰值 3.3–12.6 KB vs 4,194,304）。`recvBufferBytes` 是**回读值**，可直接读（不要用请求值 4MiB 当实测）。
3. **停泵是另一族**：`pumpHardStop` / `pumpLeftoverPeak` 允许 >0（F.3：A 3/B 38/C 24/D 24，leftover 峰值 2040–12124），它们**只证明「本帧没处理完」**，不得写成丢包。
4. **burst 后回稳（5s）**：在负载窗口结束（`STUTTER-WORKLOAD-WINDOW … CLEARED`）之后，后续 `PROFILE` 行的 `pumpOverflowBytes` 增量必须为 0，且 `kernelPendingBytesMax` 回到该跑前段的量级带（带宽具体数值 ⚙②）。
5. **连接公平性/帧计提**：runner 强制 `frames >= 预期`（`StutterSeconds*20`，overload 档 `*5`）、`netStalls == 0`（`:2391-2400`）。

### 2.5 反例（怎么证明判据真能红）

- **A（阈值可红性）**：`pumpOverflow>0` 需要 deferred 队列真的到 1024 包 / 2 MiB（`execution-todo:180`，落点当时写 `EtgMultiplayerMod.cs:3464-3480`；**该落点的当前行号本次未复核**）。逼红手段：`-StutterFlood <n>`（配 `-StutterFloodIds`）或 `-StutterHeavy <n>`、`-StutterOutage <seconds>`，同一 `-Scenario stutter`；这些是**真实参数名**（`:16-20`）。属 ⚙①。
- **B（对照）**：同命令不注入（F.3 已做过 `build/four-player/20260920-013131-*`）——用于证明「主机掉帧由合成负载本身主导」而非弱网。
- **C（族间区分）**：`pumpHardStop>0` 在所有已跑档位都出现（F.3/F.4），而 `pumpOverflow==0`——这正是本项要守的「pending vs dropped 不混写」；若报告里出现「内核已丢包」的措辞即视为判据被误用。
- ⚠️ **已知坑（不要当成失败）**：F.3 里 **A 端**唯一失败是场景内发布门的帧耗时门 `FAIL release gate: >50ms frames 17 > allowance 4`（`execution-todo:2228-2237`，frameP50=26.0 p95=36.0 p99=63.0 max=246.6 stalls50=17），对照实验证明是 `-StutterEnemies 60` 这个合成负载本身导致，与弱网无关。跑之前先决定：接受该已知红并把验收面限定在 PROFILE 字段，还是调低 `-StutterEnemies`（⚙③，会改变与 F.3 的可比性）。

### 2.6 前置条件与坑

- 4 端；主机 A 不进代理（客户端才注入）。
- **150±50/10% 档必须显式写 `-JitterMs 50`**：只给 `-LatencyMs 150` 会被自动折算成 jitter 37（`int` 截断，`:265`），那不是清单档位。
- 与其它 runner 互斥；跑前必须无 `EtG` 进程。
- 该场景是 soak 类长跑（含帧时采样门槛），单跑 4–10 分钟量级；与本轮验收不可并发。
- **不要用本项判 goop/拾取的功能正确性**：它只有合成负载（`STUTTER-WORKLOAD-WINDOW` 行里的 `goop=x/y`、`pickups` 只是旁证，不是 T06-01 的逐格比对）。

### 2.7 ⚙ 需要用户裁定

1. **要不要为「逼红 `pumpOverflow`」专门跑 flood/heavy/outage 档**（显著拉长跑批；overload 档被 runner 显式豁免分位门）。
2. **「burst 后 5s 回稳」的可机械判阈值**：`kernelPendingBytesMax` 回到什么带宽算「回稳」（仓库无常量）。
3. **A 端已知的发布门红是否接受**（把验收面限定为 PROFILE 字段），还是降低 `-StutterEnemies` 让整跑全绿。

---

## 3. P0-3 金币 claimId：冲突专项反例待补

### 3.1 它到底在验什么 + 历史判据出处

**一句话**：两台客户端的 `claimId` **不可能同号**（命名空间已按 slot 分区），并且真的收到「答案指向另一枚币」时事务**立即终止**（`Mismatched` 终态）而不是无限重试；四端领取成功率达标。

历史断言原文：

- `docs/execution-todo-2026-09-19.md:219` ——「**验收**：离线夹具构造"两客户端同 claimId"场景，断言不冲突；四端 `currency` 场景断言领取成功率（**这不是性能问题，即使不考虑卡顿也必须修**）」
- 对应修复判据：`nonhost-lag-consolidated-2026-09-19.md:137`（「金币 claimId 空间分区（slot 前缀/哈希）或主机键改 `(slot, claimId)`；"answer coin 不符"的事务立即终止而非无限重试」，依据「31/8447 成功率=功能失效」）
- 现象（C 级，原始日志未归档）：`nonhost-lag-consolidated-2026-09-19.md:83-95`（§3.3：主机 8426 次 duplicate、两端共 31/8447 成功、单对重复 472 次、`answer ignored: answer coin=31 txn coin=42`；`:9-10` 明确原始日志目录不在工作区）
- 出口标准：`docs/4p-sync-and-rulings-master-2026-09-19.md:1523`（「金币领取成功率 >99%」）、`:594`（E-1 条目）
- 遗留原文与已补反例：`execution-todo:232`（① 未构造"两客户端同 claimId"离线夹具反例 → **已补**：纯逻辑夹具 `R3-C15 claim-id-namespace`，`tests/R3ContractTests.cs:515-600`）；`:221`（四端 `currency` A 62/B 59/C 59/D 56、failures=0）

### 3.2 精确命令

```powershell
# (1) 冲突专项反例（离线，无宿主/套接字/游戏；PowerShell 5.1）
powershell -NoProfile -ExecutionPolicy Bypass -File multiplayer_mod\tests\test_r3_contracts.ps1 `
  -CandidateManifest build\candidates\r8-<当前build的sha12>-p64-<name>.json
#   （-CandidateManifest 可省；省则走 legacy 冻结基线校验）

# (2) 四端 currency（干净链路，功能性主验收）
multiplayer_mod\tests\run_four_player.ps1 -Scenario currency

# (3) 弱网下的领取链（历史上用 meta 场景做丢包兜底，F.31/F.32 口径）
multiplayer_mod\tests\run_four_player.ps1 -Scenario meta -LatencyMs 80 -JitterMs 20 -PacketLossPercent 5
```

- `test_r3_contracts.ps1:1` 的 param 只有 `-OutputDirectory` 与 `-CandidateManifest`（**注意**：这里叫 `CandidateManifest` 但内容是 **JSON profile**；与四开 runner 的 TSV 清单不是一回事，见 `execution-todo:169`）。输出目录必须落在 `build/next-round` 下（`:12-13`）。
- `currency`/`meta` 都在 `run_four_player.ps1:7` 的 ValidateSet 内；两者都不需要 `-LaunchGame`（runner 自己起游戏）；`-RoleCount` 用默认 4。
- 弱网档位与 F.31/F.32 一致：`-Scenario meta -PacketLossPercent 5 -LatencyMs 80 -JitterMs 20`（`execution-todo:1872`），20% 那档是反例档（`:1873`）。

### 3.3 产物与读数

**离线门**：`build/next-round/r3-contracts-<ts>/` 下 `contracts.tsv`（逐用例）、`result.json`、`registry-drift.csv`；stdout 收尾行 `R3_CONTRACTS <candidateId> protocol=<p> recovery=<r> failures=<N> <out>`
- `result.json` 字段（逐字，`test_r3_contracts.ps1:283-289`）：`schema/batch/candidateId/protocol/recovery/productSha256/deployedSha256/provenance/infraResult/productResult('NOT_RUN')/gameLaunched(false)/failures/registryDrift/wiringGaps/announceLayerFailures/output`
- C15 用例行断言文本（`tests/R3ContractTests.cs:599-609`）：
  `slots=5 counters=4096 distinct=<bool> roundTrip=<bool> sameCounterDistinct=<bool> zeroNeverIssued=<bool> (<N> ids); mismatch refused=<bool> state=<State> latched=<bool> retryRefused=<bool>; foreign answer ignored=<bool>`
  以及旧行为模型的期望（必须红）：`collision=<bool> (answer meant for one client delivered to the other, which retries forever=<bool>)`

**四端 currency**：`<role>/currency-<role>.tsv`，表头 `slot\twalletDelta\tcoinRejects\tobservedDelta`（`tests/FourPlayerCurrencyScenario.cs:201-206`）
**四端弱网 meta**：`<role>/player.log` 内 `[diag] … r3c=` 段（计数器文本 `src/EtgMultiplayerCurrency.cs:2538-2556`）与夹具日志行

判定字段（逐字）：
- `r3c=` 段里 `/cl<coinClaimRetries>:dup<coinClaimDuplicatesAnswered>:rj<coinClaimRejects>:st<coinClaimStarved>` —— ⚠️ **这个 `:st` 才是 coinClaimStarved**；同一行后半 `coinAnnounce*` 组里还有第二个 `:st`（那是 `coinAnnounceStarved`），别读错。
- mismatch 终止的证据行：`Coin claim <id> answer mismatched (answer coin=<cid> txn coin=<cid>): transaction terminated, not retried`（`src/EtgMultiplayerCurrency.cs:844-848`）。
- starved 证据行：`Coin claim <id> still unanswered after <CoinClaimAttemptBudget> attempts (coin <cid> stays held; recovery required)`（`:2190-2194`）。
- runner 端：`VERIFIED currency: one real enemy death reward of 10 credited all four wallets by exactly +10 each`（`run_four_player.ps1:1660`）。

### 3.4 通过 / 失败判据

**离线反例（机械）**：`result.json` 的 `failures == 0` **且** `registryDrift == 0` **且** `wiringGaps == 0` **且** `infraResult == 'PASS'`；stdout `R3_CONTRACTS … failures=0`（脚本 `:292`，非 0 则 `exit 1`）。C15 必须在 `contracts.tsv` 里出现且为 PASS。

**四端 currency（机械）**（`run_four_player.ps1:1651-1660`）：
1. 四端 TSV 齐全（缺一个即 throw `A currency participant did not report a result.`）；
2. `slot` 四端互异；
3. 每行 `walletDelta == 10`（`-ne 10` 即 throw）；
4. 每行 `coinRejects == 0`（`-ne 0` 即 throw）；
5. stdout 出现 `VERIFIED currency: …`。

**弱网 meta（机械）**：
- 每端 `r3c=` 的 `:st`（coinClaimStarved）**跑完必须为 0**；
- `player.log` 中不得出现 `FAIL timeout: the meta pickup disappears on this process`（F.31/F.32 修前失败原文，`execution-todo:1874`）；
- 不得出现 `answer ignored: answer coin=<a> txn coin=<b>`（修前冲突应答原文，§3.3）。

### 3.5 反例（怎么证明判据真能红）

- **A（已有反例，最优）**：`R3-C15` 本身就是 FAIL-as-expected 设计——旧模型（无 slot 前缀、每进程独立数 1,2,3…）**必须**同时满足 `legacyCollides && legacyRefused && legacyStillOpen && legacyRetriesForever`（`tests/R3ContractTests.cs:599-604`）。也就是说：把 `NextCoinClaimId` 的 slot 分区去掉，这一行就会从「旧模型红/新模型绿」翻成失败 ⇒ 判据有区分力，且**离线可跑、零成本**（不启动游戏）。
- **B（四端侧反例）**：`-Scenario meta -LatencyMs 80 -JitterMs 20 -PacketLossPercent 20`。历史实测：修前「B 捡到、A/C/D 三方全部超时」（B 报 `FAIL timeout: every process saw the entity disappear`；A/C/D 各报 `FAIL timeout: the meta pickup disappears on this process`，`execution-todo:1873-1874`）；修后 20% 连跑 3 次全 `FOUR-PLAYER-PASS`、5% 两次全 PASS（`:1871`）。⇒ 该档能把「claim 丢包兜底」判据点红/点绿。
- **C（冲突专项的四端反例）**：清单原本设想的「两客户端同 claimId」**在当前生成端已不可能构造成**（slot 分区后同号不可达，`execution-todo:232`），所以四端层面**没有**直接反例；等价物是 `txn` 场景（`-Scenario txn`，显式 txn=4242 跨层复用）——那属于 P2 组，不是本项。

### 3.6 前置条件与坑

- 离线门**不需要**游戏、不需要 4 端，可立刻跑（且不干扰任何 runner）——但它会**反射加载** `build/EtgMultiplayerMod.dll` 做作用域漂移检查（`:245-283`），所以要求「构建==部署」；legacy 分支在不匹配时 throw（`:39-40`）。
- currency 场景需要**真实击杀掉币 + 指定收集者走过去**，由夹具自己完成；不需要手工道具。四端都会动钱包 ⇒ 与其它跑批**不可并发**。
- `-Scenario meta` 的弱网档历史上曾因**期限太紧**整跑超时（F.31 之前），现在期限已按注入口径放大；若看到整跑超时先确认 `inputs/effective-fault.json` 与预期一致。
- `coinClaimMismatched` 计数**不在 `r3c=` 里**（现场核实 `DescribeIncomeCounters` 无该字段），只能靠 `answer mismatched … terminated, not retried` 日志行判读 —— 是否应在 diag 里补该计数属 ⚙③。

### 3.7 ⚙ 需要用户裁定

1. **「冲突专项反例」是否就以 R3-C15 为交付**（离线门，判据 `failures=0`），不再要求四端层面的同号冲突反例（生成端已消灭同号，四端构造成本高、语义弱）。
2. **是否要跑弱网档 `-Scenario meta -PacketLossPercent 5/20`** 作为第二证据（会多两次四开跑）；或只跑干净 `-Scenario currency`。
3. 是否把 `coinClaimMismatched` 纳入 `r3c=` 周期 diag（**改产品代码**，属行为/输出变更，需批准）。

---

## 4. P1-2 拾取/Goop 移出收包泵：弱网 RECV-SLOW 对比待做

### 4.1 它到底在验什么 + 历史判据出处

**一句话**：清场时成批到达的 `0x53 MsgPickupRemove` 不再在收包泵里同步跑原生 `Pickup()`/销毁，因此 handler 耗时不再出现 40–50ms 级尖峰，`RECV-SLOW` 的次数与分布不随弱网恶化。

历史断言原文：

- `docs/execution-todo-2026-09-19.md:268` ——「**验收**：弱网清场场景，断言 `RECV-SLOW` 显著下降」
- 对应修复判据：`nonhost-lag-consolidated-2026-09-19.md:139`（「`HandlePickupRemove` 与 Goop 安装移出收包泵，走 tick 限额重放」，依据「537 次 RECV-SLOW」）；机制描述见同档 §3.5（`:107-110`）
- 现象原文（C 级，`execution-todo:265`）：`RECV-SLOW` 分布 pid13460 `0x53 MsgPickupRemove = 537 次`、`0x4F = 225`、`0x4E = 9`；`HandlePickupRemove`（`EtgMultiplayerPickups.cs:773`）在泵内同步执行赢家 `Pickup()`/销毁 ⇒ 40–50ms 尖峰
- ⚠️ 旧档 `PROFILE type=0x53 n=212 total=3693ms max=1ms` **自相矛盾**，**不宜作实锤**（`execution-todo:266`；P6-3 `:1726-1748`）⇒ 本项可靠证据是 RECV-SLOW 采样与**新的** `pkc=` 计数器
- 已做的一半：F.4（`execution-todo:2239-2256`，弱网 pickups 四端全绿、次数与 p50 不随弱网变化，仅主机一次 61.27ms 尖峰；并诚实记明「修复前构建的 pre/post 未做」）
- 遗留原文：`execution-todo:283` ①「**弱网 `RECV-SLOW` 前后对比未做**（验收要求的量化收益）——需 `-LatencyMs 80 -JitterMs 20 -PacketLossPercent 3` 清场场景跑」；② 每帧预算 2 未做调优对比；③ Goop End 组装仍在泵内
- ⚠️ **清单自相矛盾**：同为 `:270` 的状态行既写「弱网 `RECV-SLOW` 对比待做」又写「对比**已做**（见 F.4）」⇒ 需裁定剩余口径（§4.7 ⚙①）

### 4.2 精确命令

```powershell
# 弱网清场档（F.4 逐字口径）
multiplayer_mod\tests\run_four_player.ps1 -Scenario pickups `
  -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3

# 干净链路对照（同构建、不注入；本仓库唯一可用的可比对基准）
multiplayer_mod\tests\run_four_player.ps1 -Scenario pickups
```

- 参数名核实：`-Scenario pickups` 在 `run_four_player.ps1:7` 的 ValidateSet 内；注入参数 `:3-6`；**不需要** `-LaunchGame`；`-RoleCount` 默认 4。
- 若要更硬的 burst：`-PacketLossPercent 20`（同场景，不改其它参数）。

### 4.3 产物与读数

逐端：`<role>/player.log`（RECV-SLOW 与 `pkc=`）、`<role>/result.log`、`<role>/result.ok`、`<role>/ordinary-reward.tsv`、`<role>/personal-equipment.tsv`、`<role>/pickups-complete.ok`、各 `*-share-private.tsv`、`<role>/equipment-*.png`
顶层：`proxy-statistics.tsv`、`result.json`、`fault/<client>-delivery.tsv`、`inputs/effective-fault.json`

判定字段（**逐字**）：

| 抓手 | 格式 | 定义点 |
|---|---|---|
| RECV-SLOW 采样 | `RECV-SLOW handler ms@type <ms>@0x<type> len=<len>`；触发 `handleMs > 2.0`，**每次 flush 最多 8 条**，逐帧 flush | 收集 `src/EtgMultiplayerMod.cs:4040-4042`；输出 `:1255` + `src/EtgMultiplayerBlanks.cs:1149-1155` |
| 病态单包 | `SLOW PACKET outer=0x<..> inner=0x<..> len=<n> ms=<ms>`；条件 `handleMs > 20.0` 且 1s 一次 | `EtgMultiplayerMod.cs:4043-4052` |
| 延迟化现场证据 | `[diag] … pkc=` 段：`unreg<…>:<scanned>:<avoided> … :pd<pickupOutcomesDeferred>:pk<pickupOutcomeDeferPeak>:pq<当前队列长度>` | `src/EtgMultiplayerPickups.cs:127-142`（`:pd/:pk/:pq` 在 `:140-141`）|
| 拾取移除类型号 | `MsgPickupRemove = 0x53` | `src/EtgMultiplayerPickups.cs:17` |
| runner 门 | `VERIFIED pickups: private drops become visible only after the nearby owner presses F; sharing preserves one entity and its native state`（`:1623`）等 | `run_four_player.ps1:1584-1633`（读 `ordinary-reward.tsv` 等）|

**历史对照表（F.4，`execution-todo:2244-2249`，可直接作基线比较）**：RECV-SLOW 次数（干净 → 弱网）：A 9→9、B 20→18、C 16→17、D 17→17；**只有主机一次 61.27ms 尖峰（基线 8.48）**。

### 4.4 通过 / 失败判据

1. **功能面（必绿）**：四端 `pickups` 场景 `FOUR-PLAYER-PASS`，`result.json` 的 `productResult=PASS`、`failures=0`（F.4 实测 A 205/205、B 170/170、C 162/162、D 163/163）。
2. **延迟化真的发生（必绿）**：客户端 B/C/D 的 `pkc=` 段 `:pd >= 1`（有拾取移除被移出泵），`:pq` 在跑完时回落到 0（C 端历史末帧剩 1 条为可接受，`execution-todo:2252-2253`）。
3. **无病态 handler（必绿）**：整跑各端 `SLOW PACKET … inner=0x53` 计数 == 0（>20ms 门）。
4. **不算病态但必须记账**：`RECV-SLOW … @0x53` 的**峰值毫秒**必须远低于修前的 40–50ms 尖峰带（当前构建实测 4.43–9.03ms，build/four-player/20260920-013250-879/B/player.log）。
5. **量化收益**：把弱网跑与同构建干净跑的 `n`/`max`/合计逐端做表（F.4 口径），判「次数与 p50 不随弱网显著上升」。⚠️ **具体阈值（例如 `max < 20ms`、「n 增幅 ≤ 20%」）仓库里没有** ⇒ ⚙②。

### 4.5 反例（怎么证明判据真能红）

- **A（修前指纹，C 级）**：`0x53 = 537 次 RECV-SLOW` + 40–50ms 尖峰（`nonhost-lag-consolidated:139`、§3.5）。但**原始日志目录 `真实联机日志输出/` 不在工作区**（同档 `:9-10` 明写「当前工作区没有找到」）⇒ **不能复算**。
- **B（真·pre/post，缺二进制）**：P1-2 修复前的构建代是 `productSha256 = E6FF33E14D895634954EAEBB5677E8D5051202B1D1F37644DC441E5CB207A18C`（P1-1 那版），profile 在 `build/candidates/r8-e6ff33e14d89-p64-maint.json`；**工作区没有该版 DLL**（`build/_counterexample_*` 只到 R9–R10）⇒ 要真 pre/post 必须重建。这是 F.4 自己在 `:2254-2256` 记的「诚实口径」。
- **C（自证判据确实能红，且不需要旧构建）**：`RECV-SLOW` 的发射门是 `handleMs > 2.0`（`EtgMultiplayerMod.cs:4040`），而当前构建**仍在**产生 `@0x53` 采样 ⇒ 说明「计数」这一维本来就非 0，**真正有区分力的判据是峰值毫秒与是否越过 20ms 门**（`SLOW PACKET … inner=0x53`）。⇒ 反例设计应瞄准这两维：把 `:pd` 压回 0（关掉延迟化，即修前行为）就会看到 40–50ms 级样本与 `inner=0x53` 病态包。**当前工作区无法做到「关掉延迟化」而不改代码**（⚙③）。
- **D（半反例，可跑）**：`-PacketLossPercent 20` 同场景——用来证明「清场洪峰更大时判据仍不越线」；它**不能**证明反方向（判据不会红）。

### 4.6 前置条件与坑

- 4 端；客户端走代理；与其它 runner **不可并发**。
- **RECV-SLOW 是逐帧 flush 的日志**，且**每次最多 8 条**（`EtgMultiplayerMod.cs:4040` 的 `slowHandlerSamples.Count < 8`）⇒ 大洪峰时会**采样截断**，`n` 只是下界，不能当精确计数（F.83/F.94 有「打点上限造成假象」的前车之鉴）。判读优先用 `:pd/:pk/:pq` 与 `SLOW PACKET`。
- **不要用 `PROFILE type=0x53 … total=`** 作耗时证据：P6-3 已证其口径有问题（inline 路径把排队等待算进 handler），`total` 不宜当「handler 纯耗时」（`execution-todo:1726-1748`，尤其 `:1747` 明确建议 P1-2 的收益量化**改用 `n`/`max` 与相位行**）。
- `pickups` 场景包含跨层（`crossfloor-*`）与迟加入路径，单跑比 `currency` 长（历史 162–205 checks/端，数分钟量级）。
- 每跑必做四窗口截图（`execution-todo:37-41`）；注意 `<role>/equipment-*.png` 是夹具自带产物，**不等于**四窗口截图。

### 4.7 ⚙ 需要用户裁定

1. **本项到底还欠什么**：清单 `:270` 自相矛盾（「对比待做」vs「对比已做（F.4）」）。请裁定是「以 F.4 的干净 vs 弱网对比 + `:pd/:pk/:pq` 现场证据收口」，还是必须补真 pre/post。
2. **量化阈值**：`RECV-SLOW` 的 `n`/`max` 与 `@0x53` 峰值给什么门限才算「显著下降」（仓库无基线常量）。
3. **是否批准一次「关掉延迟化」的反例构建**（临时把 `DeferredPickupOutcomesPerFrame` 置 0 或让 `HandlePickupRemove` 同步执行），跑完回退——这是唯一能证明判据可红的路径，但属行为变更 + 冻结纪律冲突。

---

## 5. 另 3 组（一句话）

- **P2-1 / P2-2 / P2-3 跨层四端验证**：**同一套命令即可覆盖** —— `run_four_player.ps1 -Scenario txn`（客户端用产品自己的哈希算真实 `MinorBreakable` 网络 id、显式 txn=4242 旧层被受理后**换层再用同 txn**；已通：`build/four-player/20260920-001921-964` FOUR-PLAYER-PASS，`execution-todo:319,329`）与 `run_r1_dungeon.ps1 -Scenario dungeon -RoleCount 4 -CaseSet T06-03 -LaunchGame -CandidateProfile <json>`（环境事务 exactly-once：A122/B120/C127/D119、failures=0，`:326`）；**额外前置 = 需要真换层**（两场景自带电梯换层），无需弱网注入、无需新参数。
- **P3-1 死亡描述符**：**同一套命令即可覆盖** —— `-Scenario dungeon -CaseSet T06-01 -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3`（F.21/F.22 口径，`:2545-2546,2566-2578`），判据读 `[diag]` 的 `dedx=sent<n>:ns<n>:res<n>:rdef<n>:edr<n>:app<n>:miss<n>:lgc<n>:dir<n>:ang<n>:pend<n>`（`src/EtgMultiplayerMod.cs:5369-5384`）与 `poison-death` 观测行 `statusPoisoned=… deathsReceived=… victimLast=none`（`execution-todo:2417`）；**额外前置 = 无**（弱网遗留已收口）；仅「三类完整度（方向/冻结/碎裂）逐类断言」仍未做。
- **P3-2 蓄力/光束弹丸**：**不能同一套命令覆盖** —— 仍用 `-Scenario shots`（门在 `run_four_player.ps1:919-931`，产物 `<role>/shot-<slot>.tsv`），但**必须先给夹具补上弓 / 弩 / 蓄力炮 / 光束四把武器**：现有 shots 夹具没有这四类武器、`tiled` 路径实测未被驱动（`execution-todo:534-541`），新计数器 `shots=…:nrdy/:unr/:tiled`（`src/EtgMultiplayerMod.cs:5422-5428`）全为 0；**额外前置 = 夹具武器集改造 + 「BeamController 走已有 mesh 通道 0x79 还是新通道」的判断**（`execution-todo:508-520`）。

---

## 6. 需裁定项汇总（13 条）

**P0-1**：① 反例用手法（提高丢包档 / 重建修前候选）；② 是否强制干净回归；③ `:qc` 不单调增长的阈值；④ `applied == verified` 判据缺实现，改挂 `:va` 还是新增 environment 断言。
**P0-2**：① 是否为逼红 `pumpOverflow` 跑 flood/heavy/outage；② 「burst 后 5s 回稳」的 `kernelPendingBytesMax` 带宽；③ A 端发布门已知红是否接受。
**P0-3**：① 反例是否就以 R3-C15 交付；② 是否跑弱网 meta 5%/20%；③ 是否把 `coinClaimMismatched` 纳入 diag。
**P1-2**：① 口径以 F.4 收口还是必须真 pre/post；② `n`/`max`/`@0x53` 峰值的门限；③ 是否批准「关掉延迟化」的反例构建。

## 7. 不确定项（明确未核实，不要当事实用）

1. `build/four-player/20260920-013131-*`（F.3 的对照实验目录）**未逐字核实**（清单 `:2230` 用通配写法），同批我只确认了 `20260920-013006-327` 存在。
2. P0-2 的 `pumpOverflow` 丢弃点**当前行号未复核**（清单写 `EtgMultiplayerMod.cs:3464-3480`，行号已随并发修改漂移；判据字段本身已核实）。
3. `run_four_player.ps1` 的 `-Isolated` / `-WorkloadManifest` / `-EffectiveCombatSeconds` 在本次四条复验里是否需要未追（本方案未用到）。
4. 各跑的具体钟点耗时只从历史 run 目录推断（未跑，无法实测），属估计。
5. `-Scenario currency` 的弱网跑历史未确认；我找到的是 meta 场景的弱网证据（F.31/F.32）与 R14 时代的 `_r14_currency_*.log`。