# Gitea #12 · D11 首层席位真实会话生命周期交叉验证（2026-10-13）

基线 `b23b663818a14e3a0ca98e343d09ff818cd50d40`（D10 已同步）。本轮把首层席位前提从「夹具人工改表」升级为**真实会话方法交叉路径**；产品源码零改动。

## 1. 由产品源码逐字抽取的真实方法（**锚点逐字切片 + Roslyn 语法树跨度实证**，非复制算法）

抽取动作本身是「锚点 + 花括号配对」的逐字切片；**完整性由 Roslyn 语法树证明**：每个切片必须逐字等于语法树里某个完整成员声明
（`node.ToString()` 相等），任何对不上都 `exit 6`。D12 实测 **51/51 通过**（`SPAN-PROOF members=51/51 verified-by=roslyn-syntax-tree`）。

| 文件:行 | 真实方法 | 作用 |
|---|---|---|
| `src/EtgMultiplayerSession.cs:849` | `DropConnection(PeerHandle, Peer, string)` | 超时/显式离开共用的连接死亡清理 |
| `src/EtgMultiplayerSession.cs:883` | `HandlePeerLeaveRequest(PeerHandle)` | 显式离开：摘连接 → DropConnection("left") → ReleaseDepartedSeat |
| `src/EtgMultiplayerSession.cs:1047` | `ReleaseDepartedSeat(Peer, string)` | 释放身份与按槽位权威读数 |
| `src/EtgMultiplayerSession.cs:775` | `DiscardConnectionWork(Peer)` | 每连接队列/账本与装载回执随连接作废 |
| `src/EtgMultiplayerFoyerLobby.cs:189` | `TryHoldLobbySeat(PeerHandle, Peer)` | 大厅阶段 30 秒席位保留（运行中会话直接返回 false） |
| `src/EtgMultiplayerFoyerLobby.cs:89` | `ConnectedLobbyMembers()` | 连通掩码（**不是**席位保留掩码） |
| `src/EtgMultiplayerIdentity.cs:510` | `ParticipantSlotReserved(int)` | 席位是否仍被参与者身份占着 |
| `src/EtgMultiplayerIdentity.cs:537` | `ResetParticipantRun()` | 新一局只从活连接重建身份表 |
| `src/EtgMultiplayerFloors.cs:913` | `LobbySeatReservationMask()` | 席位保留掩码 = 房主位 ∪ `participants` 座位 |
| `src/EtgMultiplayerFloors.cs:929` | `LobbySeatReadyBindingMatches(Peer)` | 回执绑定：身份 + 连接句柄（+ 非零 origin） |
| `src/EtgMultiplayerFloors.cs:943` | `LobbyAckSeatsStillBound()` | Begin 之后仍站得住的 ACK |
| `src/EtgMultiplayerFloors.cs:458` | `TickLobbyLoadBarrier()` | 首层出发屏障（收缩/放行/期限/重播） |
| `src/EtgMultiplayerFloors.cs:877` | `HandleFloorReady(byte[], PeerHandle)` | 就绪回执校验与 ACK 位 |

夹具只提供外围替身：Unity/场景/玩家服务、`PeerHandle` 发号、`originBinding` 命名空间、日志与远程玩家表现。
`TickPeerMaintenance` **未抽取**（其循环尾部还牵涉名册广播，替身面过大）；它调用超时清理的那一句语义由
**真实 `DropConnection(handle, old, "expired")`** 直接驱动，大厅保留分支由**真实 `TryHoldLobbySeat`** 直接驱动。

## 2. 四条必须区分的交叉路径（本轮新用例 `seat-lifecycle-cross-paths`）

| # | 路径 | 真实驱动 | 断言（PASS 标签） |
|---|---|---|---|
| 1 | **超时保身份** | `DropConnection(..., "expired")` | `real expired cleanup keeps the participant identity for reconnect`；`real expired cleanup drops the connection and its loaded-floor receipt`；`a retained seat still reserves its slot in a running session` |
| 2 | **显式退出释放** | `HandlePeerLeaveRequest` → `ReleaseDepartedSeat` | `real explicit leave releases the participant identity`；`real explicit leave runs the departed-seat release exactly once`；`real explicit leave removes the remote player and the connection` |
| 3 | **同槽新 participant** | 身份换人 + 真实 `LobbySeatReadyBindingMatches` | `a new identity on the same slot never inherits the previous ready report`（既有用例，现由真实判据驱动） |
| 4 | **同身份换端点/新连接** | `MigrateSeatEndpoint` + 真实绑定判据 | `same identity on a new endpoint cannot inherit the previous ready binding`；`the migrated endpoint must report readiness again before it counts`；`an unbound retained seat cannot keep its acknowledgement bit` |
| 5 | 大厅阶段保留 | 真实 `TryHoldLobbySeat` / `ConnectedLobbyMembers` | `lobby-phase timeout holds the seat through the real TryHoldLobbySeat`；`a held lobby seat keeps its identity while the connection handle is cleared`；`the real connected-members mask still counts a held seat`；`lobby-phase expired cleanup releases the identity because no running seat is reserved` |
| 6 | 新一局重置 | 真实 `ResetParticipantRun` | `run reset rebuilds identities from live connections only`；`run reset clears per-run floor receipts` |

屏障侧同时保留（同一夹具、真实 `TickLobbyLoadBarrier`/`HandleFloorReady`）：超时座位**不放行**、
离开座位**收缩**必需位、Begin 之后释放**不重锁**、从未 ACK 的座位离开后**停止 Begin 重播**、
屏障外座位**不能作证**。

## 3. 实测：绿控与红控

**绿控（产品原样）**：`FLOOR-READINESS checks=193 failures=0 protocol=132 actual-product-paths=true nativeUnityExecution=false`，
`compileExit=0 testExit=0 pass=true`。

**红控（编译期变异体，证明用例真的在检测语义，不是摆设）**：

| 变异体 | 逐字替换（只改抽取出的产品片段） | 结果 |
|---|---|---|
| `drop-identity-guard` | `DropConnection` 内 `if (!sessionStarted && old.participantId != Guid.Empty)` → 去掉 `!sessionStarted &&` | **10 条 FAIL**、`testExit=1` |
| `shrink-by-connected-mask` | `LobbySeatReservationMask` 内 `foreach (Peer occupant in participants.Values)` → `peers.Values`（即 D2 的错误口径） | **5 条 FAIL**、`testExit=1` |

红控逐条命中：超时座位提前放行、必需位丢失、重连身份不重新上报、Begin 之后保留语义被破坏、
以及本轮新增的保身份/换端点三条。**没有为了覆盖报告造假 bug**：产品源码一行未改，无最小修复。

## 4. 交付身份（当前磁盘）

| 文件 | 字节 | SHA256 |
|---|---|---|
| `tests/test_first_floor_seat_lifecycle.ps1` | 11,697 | `D96005132CB5438EA94847A8A685B4714B2C97F4D6E00E1577FCFAA69BA9027B` |
| `tests/FirstFloorSeatLifecycleTests.cs` | 80,012 | `CA9A1D9CFBAA9D5BF8D6DB686DDED8CB19A2B632547B3A8F26358BC0F234D8DD` |
| `local/issue12/dev_seat_lifecycle.ps1`（手写开发输入，不入 Git） | 2,597 | `E7302F43230F80C511602D61833A487F9EC4594EE7E38F7056CC39D37DB274CD` |
| 编译产物 `FirstFloorSeatLifecycleTests.exe`（绿控） | — | `614FAE49307D8BC520B59508410853F623D7FA6F1A0856AD884284E1D8168FDE` |

产品输入（本轮**未改**）：`EtgMultiplayerFloors.cs` `DCD8C4DE…`（I3 冻结保持）、
`EtgMultiplayerSession.cs` `D6ABF70C026503864F188E4A7BDFC649A83CF51AA26ABC3815122243EF39ADE2`、
`EtgMultiplayerIdentity.cs` `8CE8200CA60D246174E7CFE252AC85C7126ED048A0F245752A50E43BEB179CF0`、
`EtgMultiplayerFoyerLobby.cs` `294C56862D4DACB89C356D8F115785529F605203D31B257E9E1467EBF31CC053`。

## 5. 清理记账（每轮即清）

| 轮次 | 输出根（全新 GUID，均在 `%TEMP%`） | 字节 | 结果 |
|---|---|---|---|
| 绿控 | `etgm-issue12-d11-green-20a3ba4e` | 1,238,518 | 已删除 |
| 红控 `drop-identity-guard` | `etgm-issue12-d11-red-…-474b917a` | 1,240,006 | 已删除 |
| 红控 `shrink-by-connected-mask` | `etgm-issue12-d11-red-…-bae3a4ce` | 1,239,675 | 已删除 |
| 开发迭代（4 次） | `etgm-issue12-d11-dev-*` | 每次约 1.2 MB | 每次同轮删除 |

删除前逐项核对：绝对路径在 `%TEMP%` 之下、目标自身非重解析点、子树无重解析点；删除后
`etgm-issue12-*` 残留 **NONE**。`local/` 未新增任何生成物（开发脚本为手写输入）。

## 6. 边界（不许写满）

- 只有**普通 CLR + 原生替身**：transport/句柄发号/origin 命名空间、Unity 场景与玩家服务、日志与远程玩家表现都是替身；
  **不是**真网络、不是真游戏、不是原生、不是 Steam、不是真实四端、不是默认 D3D11 性能。
- `TickPeerMaintenance`、`UpdateLobbyHolds`、`HandleParticipantHello` 未逐字抽取（替身面过大），
  对应语义由它们**直接调用**的真实成员驱动，并在 §1 明示。
- 主审已接受的 `175/0 + SPANS 83` **未重做**；本轮是同一 I3 冻结产品身份上的新增交叉路径证据。
- `#12` 与 Goal 保持 open；未部署、未启游戏、未提交推送、未改公共 current 与台账。

## 7. D12：可复跑性返工（主审驱动，2026-10-13）

### 7.1 主审指出的真实缺陷（D11 runner `D9600513…`，历史保留不重写）

1. **180 余行没有 `finally`**：没有逐轮清理、没有原始输入结束 fence，准备阶段全在 `try` 之外。
2. `csc` 与测试 exe 用 `&` **无界等待**（没有超时/排空/终态确认）。
3. 报告里写「Roslyn」，实际 `Extract` 是**字符串 + 花括号计数**，名不副实。
4. 按文档给的命令独立执行会**留下整个 Temp 目录**。

### 7.2 修法（只改 runner / fixture / driver 白名单模式，产品零改动）

| 项 | D11 | D12 |
|---|---|---|
| 清理 | 无 finally，留整 Temp | `try/finally`；**`-Out` 未给出时自建全新 GUID Temp 根并自清**（`standaloneSelfClean=True`）；`-Out` 给出时目录归正式 driver 所有 |
| 子进程 | `&` 无界 | 唯一 `Invoke-Bounded`：`Start` 即登记 + 超时（1..600s）+ 双流有界排空 + 终态确认；超时/未确认 ⇒ `exit 7` |
| 输入身份 | 只有编译输入 | 18 项输入生成前/结束后 SHA256 逐项比对；漂移 ⇒ `exit 4` |
| 结果 | `Set-Content` 覆盖写 | `FileMode::CreateNew` + **回读校验**（类型/字段/值一致）；写或读失败 ⇒ `exit 5` |
| 跨度 | 自称 Roslyn | **Roslyn 语法树实证**：`Microsoft.CodeAnalysis(.CSharp).dll` 解析，逐字等于完整成员声明；51/51；失败 ⇒ `exit 6` |
| 边界 | 无预检 | 生成前查输出根上游逐级重解析点；有 junction/reparse ⇒ `exit 9`（不生成）；清理前再查目标与全部祖先 |

### 7.3 正式入口与三种模式（主审可直接调用）

```powershell
# 1) 原 floor 模式（行为未变，作为 driver 合同回归）
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d12-floor -VerifySpans

# 2) seat 交叉链正常绿控
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d12-seat -Mode seat-lifecycle

# 3) seat 变异体红控（两个白名单变异，各自独立一轮）
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d12-seat-m1 -Mode seat-lifecycle -Mutate drop-identity-guard -ExpectFailure
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d12-seat-m2 -Mode seat-lifecycle -Mutate shrink-by-connected-mask -ExpectFailure
```

driver 复用既有有界双流/真实 child/fence/Temp 清理，只多一个**白名单** `seat-lifecycle` 模式（未新增通用框架、未加第三套 helper）。

### 7.4 本轮实测

| 轮次 | 结果 | 清理 |
|---|---|---|
| floor 回归（`-VerifySpans`） | `checks=175 failures=0`、`SPANS members=83 exit=0`、`CONTRACT verdict=OK`、children=2 allConfirmed | 1,114,641 → 0 B，residual=none |
| seat 正常 | `checks=193 failures=0`、`testExit=0`、`spanProof=51/51`、`childExit=0` | 27,390,467 → 0 B |
| seat `drop-identity-guard` | `checks=193`、**10 FAIL**、`testExit=1`、`childExit=0`（预期红） | 27,391,654 → 0 B |
| seat `shrink-by-connected-mask` | `checks=193`、**5 FAIL**、`testExit=1`、`childExit=0`（预期红） | 27,391,182 → 0 B |
| runner 独立执行（无 `-Out`） | `checks=193 failures=0`、`exit 0`、**自清** | 27,390,438 → 0 B，`standaloneSelfClean=True` |

结束 fence 每轮都报 `inputs=18/21/17 OK`；TEMP 下 `etgm-issue12-*` 残留 **0**。
**193/0/10/5 是同一批交叉链的证据**：`193` 是整条 seat 套件的检查数，**不是**「193 条全是本轮新增覆盖」；
`10` 与 `5` 是既有红控在新驱动下的失败条数，**原历史保留**。

### 7.5 六条交叉路径：哪些是直接真实方法、哪些仍是替身

| 路径 | 直接驱动的真实方法 | 仍是替身的部分（不得当成完整网络重连） |
|---|---|---|
| 超时保身份 | `DropConnection(handle, old, "expired")` | `TickPeerMaintenance` 的循环本体未抽取（替身面过大）；它调用超时清理的那一句语义由真实 `DropConnection` 驱动 |
| 显式退出释放 | `HandlePeerLeaveRequest` → `ReleaseDepartedSeat` | 报文解析/传输层是替身 |
| 同槽新 participant | 身份换人 + 真实 `LobbySeatReadyBindingMatches` | `HandleParticipantHello` 未逐字抽取 |
| 同身份换端点 | 真实绑定判据 + `DiscardConnectionWork` | **`MigrateSeatEndpoint` 是夹具动作**：它只换连接句柄与 origin 命名空间，**不等于**真实网络重连、NAT 打洞、Steam 端点迁移 |
| 大厅阶段 30 秒保留 | `TryHoldLobbySeat`、`ConnectedLobbyMembers` | `UpdateLobbyHolds` 未逐字抽取（运行中会话直接 return 的分支由真实 `TryHoldLobbySeat` 覆盖） |
| 新一局重置 | `ResetParticipantRun` | 名册广播与 Steam 回调是替身 |

### 7.6 当前身份与最小清理回执

- `tests/test_first_floor_seat_lifecycle.ps1`：`tests/run_floor_readiness_review.ps1` 白名单模式；runner 身份见提交回执（文档不写自身 SHA 以免自指失效）。
- 回执（`local/issue12/`，未入库）：`review-d12-seat-28f5c0c0.json`、`review-d12-seat-drop-i-ca3a7335.json`、`review-d12-seat-shrink-48f9f108.json`、`review-d12-floor-regress-979f9670.json`（每轮 `CreateNew`，不覆盖）。
- 清理回执：四轮 Temp 全 0 残留；`local/` 无新增生成物；旧 Temp/local/build **一律未删**。
- 边界：仍是**普通 CLR + 替身**，不是真网络/真游戏/原生/Steam/四端/默认 D3D11；`#12` 与 Goal 保持 open，未提交推送。

## 8. D13：终态/清理一致性返工（主审驱动，2026-10-13）

### 8.1 主审的纯内存反例（真缺陷，不是退出码问题）

finally 里 `children` 含 `terminated=false / drained=false`、`Get-Process` 返回 null 时，
D12 版本仍会 `Directory.Delete`，`cleanupNote=deleted`、`mockCalls=1`——**PID 查询为空被当成了已退出**。

### 8.2 修法

| 缺陷 | D13 |
|---|---|
| 清理不看 child 终态 | 唯一清理门 `Invoke-OwnedRootCleanup`（主路径与合成安全控共用）：**逐个真实 child** 要求 `terminated=true && drained=true && 进程已消失`；记录说未知就是未知，**PID 为空不能覆盖**；不满足 ⇒ 拒删、`cleanupNote=BLOCKED`、`exit 3` |
| `New-Item` / 输入存在性 / 哈希在 try 外 | 建根、18 项输入存在性与身份、以及此后全部准备都在**受控 try/finally 内**；独立模式缺输入/哈希失败**不再漏新根** |
| `result.json` 在最终 fence 前就定 `passed` | 结果**移到 finally 里、结束 fence 与 child 终态门之后**构造：`testPassed`（测试本身）+ `passed`（整轮 = 退出码 0）+ `wholeRunStatus`；`CreateNew` 不覆盖；写/回读失败 ⇒ `exit 5` |
| driver 只知道自己启动的 runner/span | driver 的 seat 合同新增：runner 必须报告内部真实 child（`children` 数组，逐个 `pid/startedAt/terminated/drained/timedOut/exitCode`），缺报告或任一项未确认 ⇒ **契约失败**；driver 记录里加 `runnerChildren` 与 `startedAt` 透传；**不用「runner 已退」推断后代已退**，也不靠解析一句成功 stdout |
| 独立 runner 身份不全 | 独立模式的输入表含**实际 `csc` / 正在运行的 `pwsh` / 两个 Roslyn 程序集**与全部源、fixture、自身 |

### 8.3 窄合成安全控（先跑，全新 GUID Temp，真实文件）

`pwsh -NoProfile -File tests/test_first_floor_seat_lifecycle.ps1 -SafetySelfTest`

| 控制 | 构造 | 期望 | 实测 |
|---|---|---|---|
| 反例（主审反例的实物版） | 记录 `terminated=false/drained=false`，PID 已消失（`Get-Process` 为 null） | **拒删**、`exit 3`、目录仍在 | `refusedDelete=True exit=3 dirStillThere=True` |
| 正控 | 同一根，记录改为 `terminated=true/drained=true`（PID 已消失） | 可删、`exit 0` | `cleaned=True note=deleted exit=0` |

`SAFETY-CTL OK`；安全控自身残留 0（`TEMP etgm-issue12-* = 0`）。

### 8.4 实测（本轮，全部走正式 driver）

| 轮次 | 结果 | 清理 |
|---|---|---|
| seat 正常 | `checks=193 failures=0`、`testExit=0`、`spanProof=51/51`、`children=2 childrenAllConfirmed=True` | 30,269,452 → 0 B |
| `drop-identity-guard` | `checks=193`、**10 FAIL**、`testExit=1`、`mutationKilled`（预期红） | 30,270,498 → 0 B |
| `shrink-by-connected-mask` | `checks=193`、**5 FAIL**、`testExit=1`（预期红） | 30,270,026 → 0 B |
| floor 回归（`-VerifySpans`） | `175/0` + `SPANS members=83 exit=0` | 1,113,009 → 0 B |

四轮 `CONTRACT verdict=OK`、`FENCE inputs=17/21 OK`、`residual=none`、TEMP 残留 **0**。
**编译失败/超时/清理拒绝/来源错误都不算「变异被杀」**：`mutationKilled` 只在 `compileExit=0`、非超时、且测试真的转红时为真；
`10` 与 `5` 是既有红控条数，`193` 是整条套件检查数（不冒称全是本轮新增覆盖）。旧 D12 结果保留、未改。

### 8.5 命令与身份

```powershell
pwsh -NoProfile -File tests/test_first_floor_seat_lifecycle.ps1 -SafetySelfTest
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d13-seat -Mode seat-lifecycle
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d13-m1 -Mode seat-lifecycle -Mutate drop-identity-guard -ExpectFailure
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d13-m2 -Mode seat-lifecycle -Mutate shrink-by-connected-mask -ExpectFailure
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d13-floor -VerifySpans
```

轻量结果（`local/issue12/`，未入库）：`review-d13-seat-9a18ed37.json`、`review-d13-drop-i-9b3bd2bb.json`、
`review-d13-shrink-bc12c67f.json`、`review-d13-floor-*.json`（各自 `CreateNew`，不覆盖旧结果）。
文件身份见提交回执（文档不写自身 SHA，避免自指失效）。产品四文件与 `FirstFloorSeatLifecycleTests.cs` **冻结未动**；
`#12` 与 Goal 保持 open；未提交推送、未改公共 current/台账；旧产物一律未删。

## 9. D14：父驱动后代门禁最终返工（主审驱动，2026-10-13）

### 9.1 主审探针（真缺陷）

driver `2E8E36EC…`：outer（runner）已退出且排空，`result.children` 里 inner（csc/test）`terminated/drained=false`，
`contractFail=true`，但实际 cleanup 分支**仍调用删除**（计数 1、`blocked=false`）。
根因：契约检查只标 `contractFail`，而 `canDelete` 只用 `script:liveChildren`（外层 runner/span），
**遗漏了已经读出来的内部 csc/test**。

### 9.2 修法

| 缺陷 | D14 |
|---|---|
| 后代状态不进入拒删条件 | `canDelete` 增加 `descendantsOk`：seat 模式下**逐个严格验证** runner 报告的每个后代——`pid` 合法（用 `Test-IntField`，不写死 `-is [int]`）、`terminated`/`drained` 必须是**真布尔且为 true**、进程必须已消失；`childrenAllConfirmed` 必须是真布尔 true |
| 缺字段/伪造被默认放行 | `children` 缺失、为空、不可解析、无合法 pid、未结束、未排空 ⇒ **未知 ⇒ 拒删**（`BLOCKED`、`blocked=true`、真实 bytes/residual 保留）；不用宽松 cast、不给缺字段默认 true |
| 把产品红也当禁删 | 区分「测试红但所有进程终态已证」→ **允许回收**（两个变异体实测 `descendantsOk=True` 正常删除）与「进程未知」→ 拒删 |
| 清理顺序 | **清理先做、结果后写**：`result.json`（或独立回执）在结束 fence、child 终态门与清理之后构造，携带 `testPassed` 与最终 `passed`/`wholeRunStatus`/`cleanup{note,bytesBefore,bytesAfter,residual}`；清理被拒时保留的 JSON **不再可能**称整轮成功 |
| 独立自清后无凭据 | 独立模式自清根后写**轻量最终回执** `local/issue12/seat-standalone-<guid8>.json`（`CreateNew`，不覆盖旧结果），含 `selfCleanedRoot` |

### 9.3 正负控（父 + 独立两个入口，全部实测）

| 控制 | 入口 | 期望 | 实测 |
|---|---|---|---|
| CTL-1 未知后代 | standalone（`-InjectDescendantUnknown`） | 拒删、JSON 非成功、真实 bytes | `CLEANUP-BLOCKED … bytes=30250019`、`RESULT … passed=False status=exit-7 cleanup=BLOCKED`、`exit 7` |
| CTL-2 未知后代 | parent（driver 透传同一注入） | 拒删、根保留 | `DESCENDANTS ok=False reported=2`、`BLOCKED … bytesBefore=30272118 residualBytes=30272118`、`blocked=True` |
| CTL-3 缺 `children` 字段 | parent（`-InjectDescendantMissing`） | 拒删、根保留 | `DESCENDANTS ok=False reported=1`、`BLOCKED … 30271657`、`runnerChildren=0`、`blocked=True` |
| 正控（产品红 + 进程终态已证） | parent 两个变异体 | 允许回收 | `DESCENDANTS ok=True reported=2`、`CLEANUP … → 0 residual=none` |

**D14 自查发现的真 bug（如实记录）**：后代 `pid` 经 `ConvertFrom-Json` 是 `[long]`，我最初写死 `-is [int]`，
导致正常 seat 轮次被**误判为未知而拒删**（3 个根、90,817,183 B）。已改用既有 `Test-IntField`/`Get-IntField`；
误判轮次的根已按边界核对清理并记账，未把误判说成通过。

### 9.4 验收批（本轮，正式 driver）

| 轮次 | 结果 | 清理 |
|---|---|---|
| seat 正常 | `193/0`、`spanProof=51/51`、`descendantsOk=True` | 30,271,885 → 0 |
| `drop-identity-guard` | `193`、**10 FAIL**、`testExit=1` | 30,272,869 → 0 |
| `shrink-by-connected-mask` | `193`、**5 FAIL**、`testExit=1` | 30,272,461 → 0 |
| floor 回归（`-VerifySpans`） | `175/0` + `SPANS members=83` | 1,113,009 → 0 |
| 独立正常跑 | `193/0`、自清 + 回执 `seat-standalone-1fccfff1.json` | 30,250,019 → 0 |

全部 `CONTRACT verdict=OK`、`FENCE inputs=17/21 OK`、`residual=none`。
本轮自有 Temp 记账：误判拒删根 90,817,183 B + 负控保留根 90,815,548 B + 父负控保留根 60,543,775 B
= **242,176,506 B** 全部由本终端按边界/重解析核对清理；`TEMP etgm-issue12-*` 残留 **0**；旧 local/Temp/build 一律未删。

### 9.5 命令

```powershell
pwsh -NoProfile -File tests/test_first_floor_seat_lifecycle.ps1 -SafetySelfTest
pwsh -NoProfile -File tests/test_first_floor_seat_lifecycle.ps1 -InjectDescendantUnknown      # standalone 拒删负控
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d14-ctl -Mode seat-lifecycle -InjectDescendantUnknown
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d14-ctl2 -Mode seat-lifecycle -InjectDescendantMissing
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d14-seat -Mode seat-lifecycle
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d14-m1 -Mode seat-lifecycle -Mutate drop-identity-guard -ExpectFailure
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d14-floor -VerifySpans
```

边界不变：普通 CLR + 替身，原生/Steam/真实四端/默认 D3D11 未验；`#12` 与 Goal 保持 open；未提交推送。

## 10. D15：PID 选择拒删返工（主审 AST 反例，2026-10-13）

### 10.1 主审反例（真缺陷）

driver `7204E01F…` 里那一行：

```powershell
$kidPid = if (Test-IntField $kid 'pid' -and (Get-IntField $kid 'pid') -gt 0) { [int](Get-IntField $kid 'pid') } else { $null }
```

PowerShell 把 `-and` / `-gt` 当成 `Test-IntField` 的**额外参数**，布尔式**根本没执行**：
`long 12345 / 0 / -1` 都被选成合法 PID，非法值没有变成 UNKNOWN ⇒ 未知后代被误放行。
前面的 `contractFail` 不能代替 cleanup 拒删。

### 10.2 修法（一个严格验证，两处共用）

```powershell
function Get-ValidPid($obj, [string]$name) {
    if (-not (Test-IntField $obj $name)) { return $null }
    try { $v = [long]$obj.PSObject.Properties[$name].Value } catch { return $null }   # 越界值不许先转 [int]
    if ($v -le 0 -or $v -gt [int]::MaxValue) { return $null }
    return [int]$v
}
```

- **契约检查与清理门共用同一个** `Get-ValidPid`（不再两处各写一份、不再宽松 cast）。
- 严格口径：整数类型 + `1..int32 上限`；`0` / 负数 / 缺字段 / `null` / 字符串 / 越界 → **未知**。
- 自查发现并修掉的次生问题：第一次写 `[long](Get-IntField …)` 时，`Get-IntField` 内部的 `[int]` 转换对 `4294967296`
  **抛异常**，把「越界=未知」变成「RUN 失败」——改成直接读原值再转 `long` 后才得到正确的保守判定（如实记录，不算通过）。

### 10.3 从**外层 cleanup 入口**实测（不改 helper 自证）

`-InjectDescendantPid <形态>`：改写该轮 `result.json` 的 `children[0].pid`，之后仍走同一清理门。

| 形态 | 期望 | 实测 |
|---|---|---|
| `zero` / `negative` / `missing` / `null` / `string` / `overflow` | 未知 ⇒ 零删除 | `DESCENDANTS ok=False`、`BLOCKED … bytesBefore=residualBytes`（30267728 / 30267856 / 30267816 / 30267731 / 30267802 / 30267897 字节**未删**）、`CONTRACT … 缺合法 pid` |
| `valid-int` / `valid-long` | 允许回收 | `DESCENDANTS ok=True`、`CLEANUP 30267924 → 0` / `30267956 → 0`、`residual=none` |

回归：`-InjectDescendantUnknown`（terminated/drained=false）仍 `DESCENDANTS ok=False` 拒删；`-InjectDescendantMissing` 仍拒删。
**同形扫描**：对两个 runner 全量查「未括号函数调用混 `-and/-or/-gt/-eq`」——命中仅该一行；`test_first_floor_seat_lifecycle.ps1` 的布尔式全部已括号化（未做无关重构）。

### 10.4 验收批（本轮，正式 driver）

| 轮次 | 结果 | 清理 |
|---|---|---|
| seat 正常 | `193/0`、`spanProof=51/51`、`descendantsOk=True` | 30,271,886 → 0 |
| `drop-identity-guard` | `193`、**10 FAIL** | 30,272,933 → 0 |
| `shrink-by-connected-mask` | `193`、**5 FAIL** | 30,272,461 → 0 |
| floor 回归（`-VerifySpans`） | `175/0` + `SPANS members=83` | 1,113,213 → 0 |
| 未知后代回归 | 仍拒删（`blocked=True`） | 30,271,990 → 0（本轮自有，按边界核对回收） |

全部 `CONTRACT verdict=OK`、`FENCE inputs=17/21 OK`、`residual=none`。
本轮自有 Temp 记账：90,803,586 + 181,606,798 + 90,807,776 = **363,218,160 B** 全部按边界/重解析核对清理；
`TEMP etgm-issue12-*` 残留 **0**；旧 local/Temp/build 一律未删。旧 D14 的 193/10/5/175/83 与 PID 类型误判失败记录**原样保留**。

### 10.5 命令

```powershell
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d15-seat -Mode seat-lifecycle
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d15-m1 -Mode seat-lifecycle -Mutate drop-identity-guard -ExpectFailure
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d15-m2 -Mode seat-lifecycle -Mutate shrink-by-connected-mask -ExpectFailure
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d15-floor -VerifySpans
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d15-pid0 -Mode seat-lifecycle -InjectDescendantPid zero        # 非法 ⇒ 拒删
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d15-pidv -Mode seat-lifecycle -InjectDescendantPid valid-long   # 合法 ⇒ 回收
pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d15-unk -Mode seat-lifecycle -InjectDescendantUnknown
```

边界不变：普通 CLR + 替身；原生/Steam/真实四端/默认 D3D11 未验；`#12` 与 Goal 保持 open；未提交推送。

## 11. 主审独立验收（2026-10-13，针对 D15 冻结版；#12 comment 358）

**这是主审自己的独立复跑记录，不是本 worker 的自证。** 主审本轮只独立跑了「正常 + 两个变异」三轮。

### 11.1 三轮实测

| 轮次 | 外层退出 | 测试进程退出 | 结果 | 跨度 |
|---|---|---|---|---|
| 正常 | 0（CONTRACT OK） | 0 | `193/0` | 51/51 |
| `drop-identity-guard` | 0（CONTRACT OK） | 1（符合预期红） | `193/10` | 51/51 |
| `shrink-by-connected-mask` | 0（CONTRACT OK） | 1（符合预期红） | `193/5` | 51/51 |

三轮 `compile` 均 0；**21 个 parent 输入 / 20 个 child 输入均未漂移**；
每轮 `runner + csc + test` 的终态与管道排空**全部确认**，`descendantsOk=true`。

### 11.2 清理（主审侧）

| 轮次 | Temp 字节 | 结果 |
|---|---|---|
| 正常 | 30,272,110 | → 0，主审逐根回查**不存在** |
| `drop-identity-guard` | 30,273,347 | → 0，主审逐根回查**不存在** |
| `shrink-by-connected-mask` | 30,272,845 | → 0，主审逐根回查**不存在** |

未清任何旧产物。

### 11.3 三份主审轻量回执（本终端已按实物复核，字节与 SHA 与主审记录**逐项一致**）

| 回执 | 字节 | SHA256 |
|---|---|---|
| `local/issue12/review-main-d15-current-aca76851.json` | 7,604 | `EACB4F389B25912E9A4AEB3528921EDF83D8DF94D6F679BE72AFC25DD460A040` |
| `local/issue12/review-main-d15-identity-mutant-a92aca0c.json` | 8,495 | `3E0BB08249B0C71C79E11EA21B361C9C5A5225EFC12E365BAB40602E00C19A5A` |
| `local/issue12/review-main-d15-members-mutant-7de4d937.json` | 8,106 | `72D8E1B79BB581B7666C039E936F534EBA6B35E77347335547FAB4D3680CBBFE` |

### 11.4 关键当前哈希（主审复核时点）

`tests/run_floor_readiness_review.ps1` = `F15BD85B48354413DCBF4E514E6DF3F07396A2C31EA71D196FCCD2B4831EC40A`；
`tests/test_first_floor_seat_lifecycle.ps1` = `186165B39741A76DEB83A7B29C9DD8345E598F7F5F46F87C66AA2412F2C53F28`；
`tests/FirstFloorSeatLifecycleTests.cs` = `CA9A1D9CFBAA9D5BF8D6DB686DDED8CB19A2B632547B3A8F26358BC0F234D8DD`。

### 11.5 不许外推的边界（主审原话口径）

- `193` **包含原来的 175 项**与席位交叉路径，**不是** 193 个全新机制或全新断言。
- **无 Unity / native / 真实网络执行**；native 场景、协程、网络 handle、日志仍是**受控替身**。
- 本轮**只**独立证明「正常 + 这两个变异」；**无效 PID 等驱动负控仍是 worker 自报**，
  **不混称主审全控通过**。
- 工作区 `Protocol 132` / `Mod` 联合候选是**绑定输入**，本次**没有**改产品、**没有**升级协议；
  共享 `Mod`/`J`/`B` 的改动同样只是工作区输入，不是本轮的协议升级。
- 内层少数中文 stdout 乱码属控制台编码现象（数据 JSON 与判定不受影响），
  **不因此宣称数据损坏、也不用改源码去遮掩本轮输出**。
- `#12` 与完整 Goal 保持 **open**；后续限定在文档/台账同步准备。

## D17 当前提交范围（离线窄增量，供主审 sync）

- HEAD 基线 `c643c29abdbddafb74cb3105c8511984e9845fd5`；本提交范围共 7 路径：三冻结测试（身份见上）、本专属 doc、`tools/sync_implementation_progress.json`（floor-readiness 组新增独立键 `sessionSeatIntegrationEvidence`，`status`/`implemented`/`remaining` 两条原样保留、不挂序号）、`docs/current/PROJECT_STATUS.md` 与 `docs/current/NEXT_GOAL.md`（仅追加 #12 串联测试与来源/边界）。
- 另按主审 granted（msg_219cabf1eea5）只纠正上一任务同步事实标签：两个 current 的 #13 由"待本次同步"改为已同步 `c643c29abdbddafb74cb3105c8511984e9845fd5`（只离线）；ledger `owned-presentation.authoredAudioPlaybackRecovery` 的 state 去掉 `not-synced` 并加 `syncedCommit`。H 证据、remaining 与其它组一律未动。
- 台账结构校验：严格 `System.Text.Json` 解析通过；剥去本次新增 `sessionSeatIntegrationEvidence` 并复原上述 H 同步字段后与 HEAD 原文件逐字符相同（无其他组漂移）。本轮无测试、无删除、无源码改动、未 commit/push；#12 与完整 Goal 保持 open。

