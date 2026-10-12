# #7 恢复命名空间与生命周期：换层后已完成恢复回执的续期缺口 + 新玩家采纳缺口（DSH 实施工作者的离线证据）

- 日期：2026-10-13
- 工作者：Orca 派发工作者 I（同一 DSH 终端 `term_89399f5a-79f3-4561-9d50-27a76360d7f1`，本人实施、无内部助手/子代理）
  - 第 1 轮（已结算）：`task_6b10e6cc02a0` / dispatch `ctx_2ac66db9b3e9`
  - 第 2 轮（本轮，主审返工）：`task_d407a4ffdc48` / dispatch `ctx_a5ebb4bce58e`
- 基线区分（本轮更正）：
  - 第 1 轮起点：`origin/main` = 本地 HEAD = `23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`
  - 第 2 轮起点（当前 HEAD，`git log -1`）：`3a23bb8ac665c24ba10a716bcbce076402eddac6`（`3a23bb8 test: 增加源绑定同步验收矩阵与离线审计 refs #14`）
  - 第 1 轮的 66 行产品改动与全部历史失败**原样保留在工作区**（未提交），本轮在其上继续
- 写权范围（严格限定，未越界）：`src/EtgMultiplayerRecovery*.cs`、`tests/Recovery*.cs`、`tests/test_recovery*.ps1`、本文件。**未改动** `src/EtgMultiplayerFloors.cs`（D2 的公共 Floors 产品文件）、未改 Mod/Session/World/协议/Income/共享 helper、未改他人文件、未 commit/push、未关闭 #7
- 运行方式：离线普通 CLR 私有编译夹具（`csc.exe` + 逐字节冻结输入副本），未执行 Unity/native/Wwise 方法体，未启动 EtG，未部署，未触碰 `build/EtgMultiplayerMod.dll`、父 `BepInEx/plugins`、游戏资源/存档/配置

## 1. 本轮结论摘要

1. **主审质疑已核实并修正（第 1 轮正控不足）**：第 1 轮的正控只移动 `currentFloorDescriptor/myFloor/clientLoadingFloor`，没有换 `Dungeon`/`data`，而 `NativeFloorReady` 是夹具恒真桩 —— 不足以证明「真实换层可续期」。本轮把**真实** `AcceptFloorDescriptor`/`BuildFloorDescriptor`（只读抽取，字节原样）纳入夹具，经真实入口接收描述符；`Dungeon`+`data` 换成新对象；native 加载完成被显式建模；加载门禁改为**受控**（`EquipmentNative.FloorReady`，不再恒真），并用两阶段用例证明它是「门」而不是永久拒绝。
2. **本轮新确证的真实缺口（有玩家影响）**：一条**已完成**的恢复回执会被**新玩家实例**（`GameManager.Instance.PrimaryPlayer` 被替换）静默采纳，并把全部 native 安装**重放**一遍 —— 红例实测 `Mounts 1→2`、`Commands 18→31`、`receiptFloor 1→2`，即同一席位在同一局内被重复安装库存/escrow/NPC 记录。修复：事务守卫在「新玩家不是字典键」时，若**别的存活玩家**仍持有同一稿件对象的**已完成且未失败**回执，则拒绝采纳（`"A completed recovery attempt cannot be adopted by another player."`）；**失败尝试仍可由新玩家重试**（既有合法路径 `post-fresh-player-after-partial-failure` 保持绿）。
3. **红/绿（同一夹具字节，唯一变量是产品 `EtgMultiplayerRecoveryCommit.cs`）**：
   - 修复前 blob `C94CE9CA…`：`checks=10 failures=1`（`floor-receipt-rejects-changed-player` 红）
   - 修复后 blob `1671C78D…`：`checks=10 failures=0`、`STATUS=PASS`
   - 回归：`RECOVERY-POST-INVENTORY checks=96 failures=0`、base `SUMMARY checks=65 failures=0`

## 2. 真实接收 → 准备 → 提交 → 完成/拒绝/重试/清理 生命周期核对（本轮）

1. **真实楼层接收**：`src/EtgMultiplayerFloors.cs:242-331 AcceptFloorDescriptor(byte[])` 由夹具经真实入口执行（观测到 `TraceFloorTransition` 2 次、`BeginClientFloorWait` 1 次、`myFloor` 真实前进），锚点移动与第 1 轮记录一致：`:282 clientLoadingFloor = null`、`:312 currentFloorDescriptor = floor`（**新对象，由包解码产生**）、`:322 myFloor = floor.generation`；只有 `resume` 分支（`:299-304`）清恢复状态。
2. **回执三态（修复后 `src/EtgMultiplayerRecoveryCommit.cs`）**：
   - `:196 ClientJournalRestoreIdentified`：身份/会话/主机/连接代次/稿件编码字节；**不含任何世界引用**（注释即写明「一次已完成尝试必须活过楼层描述符，真实换层还要活过 Dungeon 与 data」）。
   - `:225 ClientJournalRestoreOwned` = `Identified && gm.Dungeon != null && ReferenceEquals(gm.Dungeon, restore.dungeon) && ReferenceEquals(gm.Dungeon.data, restore.data)`（旧世界引用严格相等，仅用于「同一世界」判定）。
   - `:232 ClientJournalRestoreCurrent` = `Owned && descriptor/loading/followedFloor/floor` 四项严格相等（`Committed` 与 ACK 门用它）。
   - `:259 ClientJournalRestoreRenewable`：只对 `completed && !failed` 的同一条事务、且世界**合法前进**（`myFloor > restore.floor`、新描述符对象、`clientLoadingFloor == null && lastFollowedFloor == myFloor`、`NativeFloorReady(currentFloorDescriptor)`）成立；事务装上的可观察效果仍在位（income 标志、wallet/vitals 对象、未消失的已发布 drop/escrow 未被替换）。
   - `:293 RenewClientJournalRestore`：`CaptureClientJournalRestore` 重新锚定 → `RequireRecovery(ClientJournalRestoreCurrent(renewed))` 自校验 → 覆盖字典；**零 native 回调**。
3. **换层闭环**：`src/EtgMultiplayerReconnect.cs:592-597` 用 live player 判 `Committed` → 失败即 `clientRecoveryApplied = false` 并 `SetRecoveryError`；下一 tick `:576-588` 重入 `RestoreClientJournal` → 守卫 → 续期 → `:598-603` 恢复 ACK（0.3s 心跳）；`RecoveryHandshakeOwnerReady()`（`:76-89`，ACK 门 `:87-88`）旋即恢复为真。
4. **加载门禁的真实归属**：`NativeFloorReady` 是产品方法（`src/EtgMultiplayerFloors.cs:356`），离线不可执行。夹具用 `EquipmentNative.FloorReady` 受控桩表示它，正控 `floor-receipt-holds-then-renews-on-load-gate` 先断言「门关：不续期、不 ACK、回执对象不变」，再开门断言「同一世界同一尝试恢复续期」（`handshakes 1→2`、native 计数不变）。

## 3. 源绑定：本轮新缺口（已完成回执被新玩家采纳）

`src/EtgMultiplayerRecoveryCommit.cs:411 RestoreClientJournalTransaction`：

1. `:423-433` 同玩家命中已有回执 → 要求 `completed && !failed && 同一 journal`；`Current` 命中直接返回；否则 `Renewable` → 续期返回；否则抛 `"This native recovery attempt cannot be replayed."`。
2. `:434-437` 清理 Unity-null owner（**销毁**的玩家不阻塞新玩家）。
3. `:438-446`（本轮新增）逐项检查字典：若**别的存活玩家**持有 `completed && !failed && ReferenceEquals(entry.journal, journal)` 的回执 → `RequireRecovery(!..., "A completed recovery attempt cannot be adopted by another player.")`。失败尝试被跳过（保持可重试），`clientJournalRestores.Count < 8` 容量检查不变。
4. 缺口触发链（修复前）：`TickClientRecovery:592` 的 `Committed` 以 **live player** 查询字典 → 新玩家 miss → `applied=false` → `:576-588` 重入 `RestoreClientJournal` → 守卫 `TryGetValue(player)` 同样 miss → `:439 CaptureClientJournalRestore`（新 PlayerController 的 inventory/carriedConsumables/healthHaver 非空时通过）→ `:440-445 PrepareClientJournalCommit` + 注册 → `ApplyRecoveryInventory`/`StageClientRecoveryDrops` 全部**重放** → 同一 run 重复安装。
5. 红例观测（修复前，夹具字节相同）：`floor-receipt-rejects-changed-player :: ... applied=True handshakes=2 mounts=2 commands=31 dropAttempts=1 pendingDrops=1 grants=[77] completed=True failed=False settled=True forward=False income=True/True walletRef=True vitalsRef=True receiptFloor=2 myFloor=2 loading=False nativeReady=True`。

## 4. 真实楼层消费者接入与建模边界（不夸大）

- **真实执行的是接收消费者**：`$members` 显式抽取 `AcceptFloorDescriptor`、`BuildFloorDescriptor`（`tools/extract_product_members.ps1` 从冻结副本按成员名取恰一个 `MemberDeclarationSyntax`，父类必须为 `EtgMultiplayerPlugin`，输出到 `inputs/JournalProductMembers.cs`）；`tests/RecoveryFloorReceiptTests.cs:FloorAccept` 用**真实入口** `p.AcceptFloorDescriptor(BuildFloorDescriptor(floor))` 接收，并对**包解码出的**新描述符断言 `generation/epoch/scene/seed` 与 `myFloor` 前进（不是对象同一）。
- 卫星成员/常量（`src/EtgMultiplayerFloors.cs` 未改，均为夹具侧声明）：`TraceFloorTransition`、`BeginBlankFloorNamespace`、`ReleaseClientCheckpoint`、`ResetRemotePoseState`、`ResetCombatSession`、`ResetFloorDescriptors`、`ClearEnemies`、`HoldLobbyLoadInput`、`InvalidateRemoteFloorPosition`、`BeginFloorTransitionTrace`、`BeginClientFloorWait`、`FloorDestinationAvailable`、`BossRushRoutes.ValidDestination`、`FoyerLobbyRules.Count`；常量 `Magic = 0x4D475445`（产品原值见 `src/EtgMultiplayerMod.cs:49`）、`MsgFloorDescriptor = 0x0B`（`src/EtgMultiplayerFloors.cs:12`）；`GameManager.dungeonFloors` 以「已填充的楼层表」建模，使 `:465` 的目的地门被执行而不是跳过。
- **未执行的**：Unity native 加载协程（离线不可运行）。`FloorWorldLoaded(p, ready)` 显式建模其完成效果：换新 `Dungeon` + 新 `Dungeon.data`，并把 `lastFollowedFloor` 置为已接受代次（对应 `src/EtgMultiplayerFloors.cs:697 lastFollowedFloor = clientLoadingFloor.generation`、`src/EtgMultiplayerMod.cs:3028 lastFollowedFloor = myFloor`）；加载门禁由 `EquipmentNative.FloorReady` 控制。**不声明**这是 Unity/真机端到端证据。
- 该接入不需要修改公共 Floors/Mod/Session/World —— 只是把只读源码取进**我自己的**编译集（第 1 轮 §7-1 所列的「需要公共接线授权」在抽取方式下已不成立，特此更正）。

## 5. 本轮最小修复与限定 diff（工作区未提交）

产品（仅 `src/EtgMultiplayerRecoveryCommit.cs`，无新框架、无公共接口变化；累计相对 HEAD `+84 / -9`，其中第 1 轮 `+66`）：

- 第 1 轮：拆出 `Identified`（身份、无世界锚点）/`Owned`（+Dungeon/data）/`Current`（+四锚点），新增 `Renewable`/`Renew`，守卫改为「失败永不重放 → 同一世界直接返回 → 合法前进则续期（零 native 回调）」。
- 本轮：新增「已完成回执不得被别的存活玩家采纳」拒绝（§3-3），并把 `Renewable` 的世界前进条件收紧为「严格前进 + 新描述符对象 + 已稳定（`clientLoadingFloor == null && lastFollowedFloor == myFloor`）+ `NativeFloorReady(currentFloorDescriptor)`」。

测试/夹具（全部在本人可写范围内）：

| 路径 | 状态 | 说明 |
| --- | --- | --- |
| `tests/RecoveryFloorReceiptTests.cs` | 新增（302 行，未跟踪） | 真实楼层接收 + 真实回执消费者，10 个用例（2 正控 / 8 负控） |
| `tests/test_recovery_floor_receipt.ps1` | 新增（187 行，未跟踪） | 专属 runner：GUID Temp 直接根、`-SourceDirectory`（红例可指向修复前输入）、冻结输入逐项 SHA、try/finally 身份前后核对 + 同 pwsh 清理、轻量结果写 `local/issue7-floor-receipt-20261013/` |
| `src/EtgMultiplayerRecoveryCommit.cs` | 修改（`+84 / -9`，含第 1 轮 66 行） | 见上 |
| `tests/RecoveryPostInventoryTests.cs` | 修改（`+147 / -1`） | 第 1 轮 6 个换层用例 + 诊断串（本轮未再改） |
| `tests/RecoveryJournalIncomeTests.cs` | 修改（`+12 / -1`） | 夹具 `FloorDescriptor` 类型与 `currentFloorDescriptor` 初始值（各编译集共用） |
| `tests/RecoveryInventoryFailureTests.cs` | 修改（`+6 / -1`） | `EquipmentNative.FloorReady` 标志 + `NativeFloorReady` 受控桩（**不再恒真**） |
| `tests/RecoveryCommitFixture.cs` | 修改（`+6`） | `#if RECOVERY_COMMIT && !RECOVERY_EQUIPMENT` 下的门禁桩：base 编译集既无 Floors 源也无 equipment 桩，而产品续期路径会读该门（`CS0103` 实测，见 §8-R14） |

## 6. 红/绿命令与真实结果

固定 pwsh：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`

```powershell
# 绿例：工作区产品（修复后）+ 本轮夹具
pwsh -NoProfile -File tests/test_recovery_floor_receipt.ps1 -OutputRoot <GUID-Temp>
# 红例：同一夹具字节，产品换成修复前 blob（由 -SourceDirectory 指向已冻结的输入目录）
pwsh -NoProfile -File tests/test_recovery_floor_receipt.ps1 -SourceDirectory <pre-fix-inputs> -OutputRoot <GUID-Temp>
# 回归：主审既有 PostInventory（96 例）与 base（65 例）
pwsh -NoProfile -File tests/test_recovery_journal_income.ps1 -PostInventory -Label i2rework -OutputRoot <GUID-Temp>
pwsh -NoProfile -File tests/test_recovery_journal_income.ps1 -Label i2base2 -OutputRoot <GUID-Temp>
```

**绿例**（`result.json`: `status=PASS compileExit=0 testExit=0`）：

```
PASS floor-receipt-real-accept-renews-completed-receipt
PASS floor-receipt-holds-then-renews-on-load-gate
PASS floor-receipt-rejects-descriptor-swap-without-generation
PASS floor-receipt-rejects-rollback-to-older-generation
PASS floor-receipt-rejects-changed-admitted-identity
PASS floor-receipt-rejects-changed-origin-binding
PASS floor-receipt-rejects-changed-player
PASS floor-receipt-rejects-new-session-epoch
PASS floor-receipt-keeps-failed-attempt-refused
PASS floor-receipt-ignores-same-generation-packet
RECOVERY-FLOOR-RECEIPT checks=10 failures=0 native=fixture unity=0 floors=product dropWire=fixture
```

**红例**（同一夹具字节，产品 = 修复前 `C94CE9CA…`）：

```
FAIL floor-receipt-rejects-changed-player :: InvalidOperationException: A receipt was renewed onto a fresh player instance. applied=True handshakes=2 mounts=2 commands=31 dropAttempts=1 pendingDrops=1 grants=[77] completed=True failed=False settled=True forward=False income=True/True walletRef=True vitalsRef=True receiptFloor=2 myFloor=2 loading=False nativeReady=True
RECOVERY-FLOOR-RECEIPT checks=10 failures=1 native=fixture unity=0 floors=product dropWire=fixture
```

正控断言（零 native 重放）：换层续期前后 `Mounts/Commands/DropAttempts` 与 `pendingDrops/grants` 完全不变，`handshakes 1→2`，回执对象被替换且 `receipt.floor == myFloor`；再 tick 保持提交；二次前进 → `handshakes=3` 且计数仍不变。门禁负控先「关门不续期」再「开门续期」。其余负控（同代描述符替换、回退、旧代、变更已接纳身份、变更 origin binding、变更玩家、新 epoch、失败尝试、同代重复包）全部 `PASS` 且不产生新握手/native 工作。

**回归**：`RECOVERY-POST-INVENTORY checks=96 failures=0`（含第 1 轮 6 个换层用例与 quarantine 组）；base `SUMMARY checks=65 failures=0`。

## 7. 身份（SHA256）

| 对象 | SHA256 |
| --- | --- |
| `tests/RecoveryFloorReceiptTests.cs`（红绿共用字节） | `989121C1A0A17DAC1FF0323BA46984E2D90BA3D255BAA3942BBE1DB975FF249F` |
| `src/EtgMultiplayerRecoveryCommit.cs`（修复前 blob，红例输入） | `C94CE9CA35CC9B52E56C3034EB6DCABB7A243083B72B4F598B1246752FF7226A`（31,747 字节，已保留于 `local/issue7-floor-receipt-20261013/red-prefix-input/`） |
| `src/EtgMultiplayerRecoveryCommit.cs`（本轮修复后） | `1671C78D545059711C9CC44714E98D0B473868189885BBE99DEC1158B4F0E623`（32,570 字节 / 470 行） |
| `tests/test_recovery_floor_receipt.ps1`（未跟踪新增） | `69F314EFEBDB256CCD6C8680D4BC1D56328311A0AEB3F2BCF1BB02814E5F40A7` |
| `tests/RecoveryCommitFixture.cs` | `260BC14D636D6CB557B41F1D54910A66E4BC5CED260C5AF743A483A11514342C` |
| `tests/RecoveryPostInventoryTests.cs` | `B2A3390473BA2282EB89EEE0B6775F84E43C7A6B545FBAD66EB16CBC28E1BECD` |
| `tests/RecoveryInventoryFailureTests.cs` | `2641F2DA599AFD18EC9D166EB88BDF26D727453E660BABF6ED2893287D9E7EF9` |
| `tests/RecoveryJournalIncomeTests.cs` | `96C7E66D8A4C1749D1D072DF83F5ABE317EEBFB39B97549F83AF48CA6B88751B` |
| `csc.exe`（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`） | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` |
| `tools/extract_product_members.ps1` | `19B871C33448336EBBE1D05AE3DEE399A7214452DBA4ADC85EB9688520872A16` |

红绿两侧夹具字节、`csc`、抽取器 SHA 完全相同（每轮 `result.json` 的 `inputs` / `compiler` / `extractor` 段记录），唯一变量是产品 blob；`inputBytes` 红例 1,193,816、绿例 1,194,639。

## 8. 过程与失败记录（不掩盖）

| 轮次 | 内容 | 结果 |
| --- | --- | --- |
| R1 | 第 1 轮：修复前产品 + 初版用例 | `checks=95 failures=2`：续期正控红；另一条负控断言写错 |
| R2 | 第 1 轮：第一版修复 + 诊断串 | 正控仍红，诊断显示续期判定把随游戏推进的量当不变式 → 收敛判定集合 |
| R3 | 第 1 轮：红例第 2 次尝试 | **编译失败**（探针引用了修复后才存在的方法）→ 探针改为只用修复前成员 |
| R4 | 第 1 轮：第二版修复 | `96/1`，仅二次换层 `vitalsRef=False` → 判定改为 `vitals == null ? vitalsOwner : vitals` |
| R5/R6/R7 | 第 1 轮：最终红 / 最终绿 / 回归 | `96/1`（`7404302A…`）/ `96/0`（`0A11FCD4…`）/ base `65/0`、equipment `PASS` |
| R8 | 本轮：新 runner 首次编译 | **编译失败**：`CS0246 PreparedNpcTradeRestore`（缺 `-define:RECOVERY_COMMIT`，该桩在 `RecoveryCommitFixture.cs:44` 的 `#if` 内）+ `CS0111 Main`（插件部分类已由 `RecoveryPluginTests.cs:144` 定义夹具 `Main`）→ 加 define，入口移到命名空间级类 `RecoveryFloorReceiptTests` |
| R9 | 本轮：第 2 次编译 | **编译失败**：`TickHostContinuation` 依赖的 checkpoint native 集群未抽取（`CS0246/CS0103`），另有 `gm.dungeonFloors`、`Magic`、`MsgFloorDescriptor` 缺失 → member 表补齐条件集群；夹具声明常量与 `GameManager.dungeonFloors` |
| R10 | 本轮：第 3 次编译 | **编译失败**：`GameManager.Dungeon` 的夹具类型在全局命名空间（`new Dungeon()`，非 `new Dungeonator.Dungeon()`）+ 10 处 `cases.Add(new KeyValuePair<...>(...))` 少一个右括号（`CS1026`）→ 修正 |
| R11 | 本轮：首次运行 | `checks=10 failures=8`：`FloorAccept` 误用**对象同一**断言（真实消费者由包解码产生新对象）+ `FloorWorldLoaded` 未建模加载完成（`lastFollowedFloor != myFloor` → tick 提前返回）→ 改为解码字段断言 + 显式建模加载完成 |
| R12 | 本轮：第 2 次运行 | `checks=10 failures=5` → 门禁用例改为两阶段（关门拒绝/开门续期）；负控断言改用「回执对象未被替换」观察 |
| R13 | 本轮：第 3 次运行 | `checks=10 failures=1`，仅 `floor-receipt-rejects-changed-player` 红 → **确证新缺口**（§3） |
| R14 | 本轮：产品加采纳拒绝 | 绿 `10/0`；随后 base 回归**编译失败** `CS0103 NativeFloorReady`（base 编译集无 Floors 源与 equipment 桩）→ `RecoveryCommitFixture.cs` 增加 `#if RECOVERY_COMMIT && !RECOVERY_EQUIPMENT` 门禁桩 → base `65/0` |

## 9. 未覆盖边界（诚实声明）

1. **不是 Unity/真机端到端证据**：真实执行的是接收消费者（`AcceptFloorDescriptor`/`BuildFloorDescriptor` 抽取件）与真实回执消费者（`TickClientRecovery` 抽取件 + 整文件 `EtgMultiplayerRecoveryCommit.cs`）；Unity native 加载协程不可离线运行，只以 `FloorWorldLoaded` 建模其完成效果，门禁用受控桩。未启动游戏、未联机、未部署。
2. `floor-receipt-rejects-changed-player` 断言的是「不采纳、不重放、无新 ACK」；产品在拒绝后每 tick 会重复同一失败并保持 fail-closed（不消耗尝试、不改旧回执状态）。是否应在此场景改为「要求整体重新恢复」属于产品语义决策，本轮按主审要求做拒绝，未扩权。
3. 整体替换主机身份（`fixtureHost` 换新 GUID）的场景在产品更外层已被拒绝：`clientRecoveryApplied` 可能保持 `true`，但 ACK 门 `ClientJournalRestoreCommitted` 仍为假，不会误放行；本轮**未修改**该既有行为（第 1 轮 §4-表记录为边界）。
4. 门禁桩只覆盖 `NativeFloorReady` 的**返回值**语义；`src/EtgMultiplayerFloors.cs` 中真实 native 加载的时序、房间生成与 `Dungeon.data` 内容不参与验证。
5. 主机恢复仍是**楼层续局**：不宣称任意崩溃房间原样还原；本文件不改变该结论。
6. 重复/幂等只覆盖到「同一已完成尝试在合法前进后续期」与「失败尝试不得续期」；跨进程崩溃恢复、磁盘持久化后的重放仍以既有 `Recovery*.cs` 结论为准，本轮未新增。
7. 未做真机/联机验证、未改 Gitea Issue 状态、未关闭 #7、未 commit/push；不自称「全工作区构建通过」——只声明上述两个夹具编译集（PostInventory 96、base 65、floor-receipt 10）的结果。

## 10. 清理

- **本轮**（GUID Temp，全部在本人独占根内，同 pwsh 清理并逐项核验解析后的绝对路径、`%TEMP%\issue7-` 前缀守卫、完整祖先链无重解析点、无活跃 `pwsh/csc/RecoveryFloorReceiptTests/RecoveryJournalIncomeTests` 进程引用）：
  - `%TEMP%\issue7-floor-receipt-891d5a68f83e497d9008463633b1f506`：`10,708,140` 字节 / `203` 文件（含 R8-R13 各轮 `inputs` 冻结副本、`compile.log`、`run.log`、测试 exe）→ 0 / 0
  - `%TEMP%\issue7-i2-postinventory-1afa30d8e3114eec9192dd1657b1a5ce`：`1,498,731` 字节 / `27` 文件 → 0 / 0
  - `%TEMP%\issue7-i2-base-465b257eb8cb4c888539a363a767102a`：`1,112,089` 字节 / `23` 文件（编译失败轮，仅留证于本文件与 `local` 结果）→ 0 / 0
  - `%TEMP%\issue7-i2-base2-a47a5bb927464708b5383271726e007c`：`1,260,301` 字节 / `24` 文件 → 0 / 0
  - 合计 `14,579,261` 字节 / `277` 文件 → `0`，`%TEMP%` 下无 `issue7-*` 残留
- **保留物（local，轻量，本次未删除任何 local 文件，因此不涉及 schema-3 计划、未补录旧回执、未搬移旧拒绝文件）**：`local/issue7-floor-receipt-20261013/` 内 `result-*.json` 7 份（每轮 `result.json` 原件，20,459-22,391 字节，含输入/编译器/抽取器 SHA 与 `status`）、`inputs.identity.json`（5,752 字节）、`red-prefix-input/EtgMultiplayerRecoveryCommit.cs`（31,747 字节，`C94CE9CA…`；红例唯一变量，保留以便复跑红例）。`local/issue14/issue7.json` 属他人，未触碰。
- 第 1 轮清理实况（历史）：三个夹具根合计 `20,830,734` 字节 / `550` 文件 → 0，当时未在 `local/` 产生文件。
- 未清理项与用途：无。未删除 `.codegraph`、正式插件、游戏资源/存档/配置；未改清理工具，未用扩展名/日期/历史失败作为删除许可。

## 11. 下一步（交主审）

1. 主审独立验收：限定 diff 见 §5，红/绿命令与真实输出见 §6，身份见 §7；`#7` 未关闭。
2. 本轮不新增公共接线需求：Floors 消费者以**只读抽取**方式进夹具，`src/EtgMultiplayerFloors.cs` 未被修改（第 1 轮 §7-1 的「需公共接线授权」已在本轮 §4 更正）。
3. 若主审要求「换层端到端（含悬停/取消/中断）」或「拒绝后是否改为整体重新恢复」，需新的明确范围授权。
4. 提交时仅提交 §5 表内路径（提交信息带 `refs #7`，不使用关闭关键词）；正式磁盘产物 `0305E2F2…` 仍是未接受候选，V47 仍是最近原生接受检查点。

## 12. I3 轮增补（2026-10-13，仅测试侧）：新 runner 的归属/清理安全固化与有界正负控

> 本轮**冻结**产品与 C# 夹具：`src/EtgMultiplayerRecoveryCommit.cs` = `1671C78D…`（32,570 字节，与 §7 同）、`tests/RecoveryFloorReceiptTests.cs` = `989121C1…`（与 §7 同）、`tests/RecoveryCommitFixture.cs` = `260BC14D…`。本轮唯一改动的可执行文件是 `tests/test_recovery_floor_receipt.ps1`。§1-§11 的产品结论不因本轮改变，但**不能当作新 runner 已通过**；新 runner 的真实结果见 §12.4/§12.5。

### 12.1 P1（真实缺陷）：已存在 `OutputRoot` 被接受却又删整根

- 旧 runner（`69F314EF…`，§7）在 `-OutputRoot` 指向**已存在**目录时，只在其下新建 `<时间戳>` 子目录，最终却删除整个 `OutputRoot`。路径前缀（`Temp`/`issue7-floor-receipt-`）不是归属许可：任何传入既有目录（含他人/别轮内容）都会被连带删除。
- 新 runner 的负控：`OutputRoot` 已存在即 `throw`（`New-OwnedRoot`）→ `BLOCKED` 退出 2，目录与哨兵文件逐字节保留（§12.3 控制 1：真实 `childExit=2 sentinelSurvived=True`）。
- 归属模型：每次调用创建全新 GUID 根（`%TEMP%\issue7-floor-receipt-<32hex>`），根内写 `round-owner.json`（schema `issue7-floor-receipt-root-v1`：runId/pid/createdUtc/resolved）。删除前逐项复验：nonce 内容逐字节一致 → `Resolve-Path` 绝对路径未变 → 父目录 == 本轮 temp 根 → 祖先链无重解析点 → 子树无重解析点（有则**拒绝**且不跟随）→ `Win32_Process` **全量枚举**（不做 3 进程名白名单），任一存活引用即拒绝。
- 结果记录：`bytesBefore/filesBefore/bytesAfter/filesAfter/residualPaths/blockedReason/ownerNonceVerified/ancestorReparse/subtreeReparse/liveUsers/processScan`；只有 `removed=True` 才 exit 0，否则 `BLOCKED` exit 2（真实阻塞样例见 §12.5-D3）。

### 12.2 其它缺口的逐条处置

| 缺口（主审） | 处置 | 证据 |
| --- | --- | --- |
| identitiesAfter 只记 drift 却仍 PASS | 结束 fence 复算 live+frozen；任一不可读/变化 → `fenceDrift`/`fenceErrors` 非空 → 强制 `FAIL` | §12.3 控制 7/8：`drift=1` → `status=FAIL`、`childExit=1` |
| csc/抽取器只有末尾 hash、调用 live 抽取器、Roslyn 未绑定 | 编译前把 live 抽取器 + 2 个 `Microsoft.CodeAnalysis*.dll` 冻结进 `out/frozen/`，实际调用**冻结副本**；三者 SHA 事前/事后绑定并在结束 fence 逐项复算 | `result.json`.`extractor.invoked == frozen`、`roslyn[]`、`compiler.sha256 == sha256Before`（§12.6） |
| finally 内哈希异常跳过 cleanup/结果 | finally 每步独立 `try/catch`；异常写入 `fenceErrors`/`resultWriteErrors` 后**继续**清理与写结果 | 控制 8（`fenceErrors=1`）仍 `cleanupRemoved=True` |
| compiler/extractor/runLog 未初始化时早失败二次错 | 全部 `if ($x -and (Test-Path …))` 守卫；追加 `run.log` 前判空 | root 拒绝轮仍产出 `result-*.json`（`status=BLOCKED stage=root-refused`） |
| cleanup 只 stdout、不入保留结果、拒删仍 exit 0 | `cleanup` 段写入每份 `result-*.json`；`removed=False` → `BLOCKED` → exit 2 | §12.4/§12.5 |
| `local` 固定 `inputs.identity.json` 每轮覆盖 | 改为每轮独立 `inputs-<stamp>.json`；旧固定名文件不再覆写（I2 遗留，保留不动） | `local/issue7-floor-receipt-20261013/` 现有 4 份每轮输入身份 + 旧 `inputs.identity.json` |
| 结果写入与删除的次序 | 根内副本先写（随根删除，**绝不复活根**）；durable 副本在清理**之后**写（带真实 cleanup 记录） | §12.5-D1/D2 |

### 12.3 有界正负控（`-SafetySelfTest`，8 项，全部 PASS）

```
pwsh -NoProfile -File tests/test_recovery_floor_receipt.ps1 -SafetySelfTest
PASS safety-existing-output-root-refused :: childExit=2 sentinelSurvived=True
PASS safety-foreign-dir-not-owned :: removed=False blocked=round-owner nonce missing or changed keepSurvived=True
PASS safety-reparse-in-subtree-refused :: junctionCreated=True removed=False blocked=reparse point inside subtree targetSurvived=True
PASS safety-junction-root-removable-after-control :: linkRemoved=True removed=True blocked= targetSurvived=True
PASS safety-cleanup-blocked-records-residual :: removed=False blocked=delete left the root in place (locked or in use) residual=<…>\guard-locked bytesBefore=65828 bytesAfter=65828
PASS safety-blocked-root-removable-after-release :: removed=True blocked=
PASS safety-injected-source-drift-fails-with-cleanup :: childExit=1 status=FAIL drift=1 fenceErrors=0 cleanupRemoved=True childRootGone=True
PASS safety-injected-hash-unreadable-fails-with-cleanup :: childExit=1 status=FAIL drift=1 fenceErrors=1 cleanupRemoved=True childRootGone=True
SAFETY-SELFTEST checks=8 failures=0
STATUS=PASS STAGE=safety-selftest
CLEANUP removed=True attempted=True bytesBefore=92802 filesBefore=14 bytesAfter=0
EXIT 0
```

- 全部控制都在**全新 GUID Temp 根**内、由受控故障注入（`-FaultInject`，仅当 `ETGM_FLOOR_RECEIPT_GUARD=1` 时生效）驱动；未触碰任何旧 `local/` 或旧 Temp 目录，未补录/搬移/改名绕过 schema-3。
- 控制 3/4 的子进程 junction 只用 `rmdir`（不带 `/s`）解链，目标目录保持原样（`targetSurvived=True`）。
- 注入的 drift/unreadable 是**受控 fault**：证明「漂移或不可读 ⇒ 不得 PASS 且仍执行清理」，不证明真实仓库并发写入场景。

### 12.4 主路径绿例（同一 runner，无注入）

```
pwsh -NoProfile -File tests/test_recovery_floor_receipt.ps1
… PASS floor-receipt-* ×10 …
RECOVERY-FLOOR-RECEIPT checks=10 failures=0 native=fixture unity=0 floors=product dropWire=fixture
STATUS=PASS STAGE=fence COMPILE_EXIT=0 TEST_EXIT=0
FENCE drift=0 errors=0 clean=True
CLEANUP removed=True attempted=True bytesBefore=27776789 filesBefore=33 bytesAfter=0
RESULT-FILES <local>/result-20261013-033345-078.json
EXIT 0
```

### 12.5 固化过程中发现并修复的真实缺陷（含残留证据）

| 编号 | 现象（真实证据） | 根因 | 处置 |
| --- | --- | --- | --- |
| D1 | 清理报 `removed=True` 但根内仍留 1 个约 30 KB 文件；自检 7/8 报 `childRootGone=False`，残留根 `7f36bcfa…`/`760035f6…`/`f62133f0…` 各 1 文件 | 结果写在清理**之后** → 重建 `<stamp>/result.json` | 根内副本先写、durable 后写（§12.2 末行） |
| D2 | 首次主路径运行 `STATUS=PASS` 但 stdout 无 10 条用例行 | 用例行从 `run.log` 读取，而 `run.log` 已被清理删除 | 用例行在清理**之前**读取，并把 `fixtureCases` 写入 `result.json` |
| D3 | 修复 D1/D2 后 `STATUS=BLOCKED … blocked=round-owner nonce missing or changed`，残留根 `f617b27e…`（30,250 字节 / 1 文件） | finally 里**残留旧清理块** → 清理执行两次（第二次见不到 nonce） | 删除旧块，`Remove-OwnedRoot $owner` 调用点唯一 |
| D4 | 自检首次运行父根清理 `BLOCKED`，根 `ce905829…` 残留 15 文件 / 90,954 字节 | 控制 3 的 junction 留在守卫根内 → 父清理按设计拒绝跟随重解析点 | 控制后 `rmdir` 解链，并新增「解链后根可删」控制（§12.3 第 4 项） |

### 12.6 身份（本轮）

| 对象 | SHA256 |
| --- | --- |
| `tests/test_recovery_floor_receipt.ps1`（本轮唯一改动，35,637 字节 / 528 行） | `B031D497ABB1FE3A94CB21256660C5C220E94923115AA6A81028B6408CAE0B8C` |
| `src/EtgMultiplayerRecoveryCommit.cs`（未改，= §7） | `1671C78D545059711C9CC44714E98D0B473868189885BBE99DEC1158B4F0E623` |
| `tests/RecoveryFloorReceiptTests.cs`（未改，= §7） | `989121C1A0A17DAC1FF0323BA46984E2D90BA3D255BAA3942BBE1DB975FF249F` |
| `csc.exe`（事前=事后） | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` |
| `tools/extract_product_members.ps1`（事前；实际调用冻结副本） | `19B871C33448336EBBE1D05AE3DEE399A7214452DBA4ADC85EB9688520872A16` |
| `Microsoft.CodeAnalysis.dll`（冻结副本） | `A273EDFFB1D5F02CCE14BE1B52804F532E25B2BDD80F90BA78D6E2BBD29599C8` |
| `Microsoft.CodeAnalysis.CSharp.dll`（冻结副本） | `CEE45314CD9FE049F6B5D7E9B7C601B1A22F53186A05930A52E4B7FAA0ACE50B` |

23 份冻结输入（`inputs`，`inputBytes=1,258,174`）；`runner.self.ps1` 的冻结 SHA == 本轮 runner SHA（首版曾把「复制前哈希」记成空，已改为复制后重记，`hashError=null`）。durable 副本的 `extractor.sha256After` 为空是**设计使然**（冻结副本随根删除）；结束 fence 的 `fenceAfter[]` 保存并核验了清理前的逐项 SHA（`drift=0`）。

### 12.7 清理

- runner 自清（本轮两次验证运行）：`27,776,789` 字节 / 33 文件 → 0（主路径）；`92,802` 字节 / 14 文件 → 0（自检）。
- 手工清理历史残留根（同 pwsh，逐项核验：位于 `%TEMP%` 内 + 严格名正则 + 祖先/子树重解析点 + `Win32_Process` 全量扫描无活跃引用；junction 先 `rmdir` 解链）：`{760035f6…, 7f36bcfa…}` 由首次清理尝试移除（61,187 字节）；其余 4 根 `{ce905829…, d62133f0…, e2acb2bb…, f617b27e…}` = `27,921,859` 字节 / 50 文件 → 0。清理后 `%TEMP%` 下 `issue7-floor-receipt-*` 根 `0` 个 / `0` 字节。
- 保留物（local，`local/issue7-floor-receipt-20261013/` = 19 文件 / 357,718 字节）：本轮与 I2 的 `result-*.json`（含 `fixtureCases`/`selfTest`/`cleanup`/身份/fence 段）、每轮 `inputs-<stamp>.json`、I2 遗留 `inputs.identity.json` 与 `red-prefix-input/`。未删除任何 local 文件（故本轮不涉及 schema-3 计划，未补录旧回执、未搬移旧拒绝文件、未改清理工具）。

### 12.8 未覆盖边界（本轮）

1. 产品与 C# 夹具**冻结未改**；§1-§11 的 `10/0`、`96/0`、`65/0` 仍是 I2 结果，不能当作新 runner 的通过证据。
2. 自检的 drift/unreadable 是受控注入，不是外部真实并发写入；`Win32_Process` 全量枚举是**观察**，不等于内核级排他句柄保证（句柄级复验只存在于 `tools/prune_local.ps1` 的 schema-3 执行路径）。
3. 本轮只跑 floor-receipt 主路径与自检；未重跑 base / equipment / hostContinuation 三个 label（其夹具字节未变）。
4. 未执行 Unity/native/Wwise 方法体、未启动游戏、未部署、未覆盖正式 DLL；未 commit/push；未关闭 #7。
5. `local/` 中他人目录（`issue14`、`issue17-*`、`prune-*` 等）只读枚举，未触碰。

### 12.9 下一步

1. 主审独立复跑：`-SafetySelfTest` 与不带参数的主路径（命令见 §12.3/§12.4），比对 `STATUS/EXIT/CLEANUP/FENCE` 与 `local` 内 `result-*.json` 的 `cleanup`/`fenceDrift` 段。
2. 产品侧结论仍以 §5-§11（I2）为准；若主审要求把新 runner 用于 base/equipment/hostContinuation 三个 label 复跑，需要明确范围（夹具字节未变，属于额外验证而非本轮要求）。

---

## 13. I4 轮：runner 端到端删除与结果写入安全返工（2026-10-13）

### 13.1 范围与冻结身份

- 只改 `tests/test_recovery_floor_receipt.ps1`：`B031D497ABB1FE3A94CB21256660C5C220E94923115AA6A81028B6408CAE0B8C`（755 行）→ `6B2F9C55046DE4F0728438FA28A45FA6B3534CBAA8B7743453B689CE2ACB236B`（766 行），并追加本节。
- 产品 `src/EtgMultiplayerRecoveryCommit.cs` `1671C78D545059711C9CC44714E98D0B473868189885BBE99DEC1158B4F0E623` 与 C# 夹具 `tests/RecoveryFloorReceiptTests.cs` `989121C1A0A17DAC1FF0323BA46984E2D90BA3D255BAA3942BBE1DB975FF249F` **本轮冻结未改**；本节不改变 §5-§11 的 I2 产品结论。
- HEAD 由派发基线 `2918355e9f88dc6aef10a6b336eba63c05481192` 前进到 `5acebfb8624139c151de01612154e43ca62c906c`（非本终端提交）；本终端未 commit/push。

### 13.2 三处返工与历史如实记录

1. **同 shell 解链**。I3 runner 在 `:286-289` 把 PowerShell 构造的 junction `$link` 交给 `cmd.exe /c rmdir` 删除，属跨 shell 端到端删除，违反「一条 shell 端到端删除」规则；**I3 的 `8/8` 自检当时没有覆盖删除实现的 shell 边界，不能当作守规证明**。现改为同 pwsh 的 `Remove-OwnedJunction`：删前核 `LinkType=Junction`、父目录为本轮 Temp、祖先链无重解析、目标非重解析；用 `[IO.Directory]::Delete(<link>, false)` 只解链、不递归 target；删后核 link 消失、target 逐字节存活、`childProcessesSpawned=0`，并把方法逐条写入 `junctionRemovals[]`（本轮 2 条：path/expectedParent/linkType/target/targetSurvived=true/ancestorReparse=0/method=`[IO.Directory]::Delete(<link>, false)`）。后置守卫目录的清理走同一实现，记入 `guardRemovals[]`（本轮 1 条，`bytesBefore=14` → 0）。
2. **`New-OwnedRoot` 生成前边界**。原实现先创建 requested、到 finally 才拒绝，可能先把目录写进仓库或外部路径。现在创建前核：解析后的绝对路径必须是**当前 `%TEMP%` 的直接子目录**、必须尚不存在、祖先链无重解析点；不满足即 `RESULT-REFUSED` + `exit 2` 且**不创建目标**；满足则把 `rootCreation{requested,requestedFull,tempRoot,parent,directChildOfTemp,existedBefore,ancestorReparse,resolved,boundChecksPassed}` 写入 durable 结果。
3. **结果/身份文件不覆盖**。改用 `FileMode::CreateNew`（`writeMode="FileMode::CreateNew (an existing file is never truncated or overwritten)"`）+ 每轮 `invocationId`（本轮 `13799be6`、`39ee9573`），文件名 `result-<stamp>-<invocationId>.json`；冲突逐次记入 `resultRefusals` 并只做一次有界 fallback（记入 `resultFallbacks`），仍失败则非 0 退出。
4. **进程扫描诚实化**。`cleanup.processScanLimitations = "command-line/image observation only; NOT an exhaustive kernel handle check"`；新增 `synchronousChildren[]`（本轮 6 条，全部 `awaited=True`）与 `fileUseCheck{externalIdentityPaths,frozenInsideRoot,durableTargetsOutsideRoot,note}`，报告不声称内核穷举。

### 13.3 实测（全新 GUID Temp，离线；命令与真实输出）

| 运行 | 命令 | 结果 |
| --- | --- | --- |
| 主路径 | `<pwsh7> -NoProfile -File tests/test_recovery_floor_receipt.ps1` | `RECOVERY-FLOOR-RECEIPT checks=10 failures=0 native=fixture unity=0 floors=product dropWire=fixture`；`STATUS=PASS`；`FENCE drift=0 errors=0 clean=True`；`CLEANUP removed=True bytesBefore=27814296 filesBefore=33 bytesAfter=0 residual=`；`EXIT 0` |
| 自检 | 同一 runner `-SafetySelfTest` | `SAFETY-SELFTEST checks=12 failures=0`；`EXIT 0`；`CLEANUP removed=True 126317 字节/21 文件 → 0` |

自检 12 项全部 PASS，原因文本逐条入结果：`existing-output-root-refused`（childExit=2，`guardBytes=14->14`，exactReason=`already exists`）、`external-output-root-refused-before-create`（外部 `C:\Users\17559\AppData\Local\issue7-outside-guard-*` 与嵌套目标均 `exit=2 created=False`，原因=`must be a brand-new direct child of this round's temp root`）、`junction-output-root-refused`（junction 作 OutputRoot：exit=2，target 存活）、`same-shell-unlink-link-only`（`removed=True linkType=Junction targetSurvived=True ancestorsReparse=0 childrenSpawned=0`）、`reparse-in-subtree-refused`（`removed=False blocked=reparse point inside subtree`，字节不变）、`junction-root-removable-after-same-shell-unlink`、`foreign-dir-not-owned`（nonce 不匹配，`removed=False keepSurvived=True`）、`result-collision-refused-and-preserved`（第二次写 `refused=1 fallback=1 fallbackKept=True shaUnchanged=True`）、`cleanup-blocked-records-residual`（`removed=False blocked=delete left the root in place`，`65827->65827` 字节并留 `residualPaths`）、`blocked-root-removable-after-release`（`removed=True`）、`injected-source-drift-fails-with-cleanup`（`childExit=1 status=FAIL drift=1 cleanupRemoved=True childRootGone=True`）、`injected-hash-unreadable-fails-with-cleanup`（`childExit=1 status=FAIL drift=1 fenceErrors=1 cleanupRemoved=True`）。

边界：第 8/9/11/12 项是**受控注入**（进程内写冲突、句柄占用、字节篡改、哈希不可读），不是外部真实并发，也不是内核句柄级复验；每项错误都带独立原因，未被其它原因遮蔽。

### 13.4 身份（本轮）

runner `6B2F9C55…`；产品冻结 `1671C78D…`；夹具 `989121C1…`；csc `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00`（`sha256Before` 相同）；抽取器冻结副本 `19B871C33448336EBBE1D05AE3DEE399A7214452DBA4ADC85EB9688520872A16`；Roslyn `CEE45314CD9FE049F6B5D7E9B7C601B1A22F53186A05930A52E4B7FAA0ACE50B`、`A273EDFFB1D5F02CCE14BE1B52804F532E25B2BDD80F90BA78D6E2BBD29599C8`；冻结输入 23 项 / `1,294,919` 字节；主路径编译参数含 `-define:RECOVERY_EQUIPMENT;RECOVERY_POST_INVENTORY;RECOVERY_COMMIT -main:EtgMultiplayer.RecoveryFloorReceiptTests`。durable 结果：`local/issue7-floor-receipt-20261013/result-20261013-040211-897-13799be6.json`（sha `6C624FF5……`）、`result-20261013-040216-686-39ee9573.json`（sha `54BA48BD……`）。

### 13.5 清理与残留

- runner 自清两次：`27,814,296/33 → 0`、`126,317/21 → 0`。
- 本轮探针残留根（旧 runner 先创建后拒绝留下的）`issue7-floor-receipt-878ce23333894abf8e8ecf3b7922bd70`：同 pwsh 逐项核验（`%TEMP%` 直接子、名称精确、目标/子树/祖先无重解析、无其它 `issue7-*` 根）后删除，`55,655,487` 字节 / 69 文件 → 0；清理后 `%TEMP%` 无 `issue7-*` 根。
- 保留物：`local/issue7-floor-receipt-20261013/`（27 文件 / `503,475` 字节，含 I2/I3 与本轮 `result-*.json`、`inputs-*.json`）；未删除任何旧 local 结果，未触碰他人 local 目录。本轮不删 local 文件，故不涉及 schema-3。
- 未清（如实）：未触碰 I3 之前的任何历史 Temp 根，本终端无横向清理。

### 13.6 未覆盖边界

1. 产品与 C# 夹具冻结；`10/0` 只是 runner 主路径结果，**不等于** #7 恢复链路完整验证，`#7` 仍未完成。
2. 自检注入非真实并发/内核句柄保证；junction 与结果冲突控都在单进程 + 同步子进程模型内。
3. 未重跑 base / equipment / hostContinuation 三个 label（夹具字节未变；如需复跑属额外范围）。
4. 未执行 Unity/native/Wwise 方法体、未启动 EtG、未部署、未覆盖正式 DLL；未 commit/push；未关闭 #7。

### 13.7 复跑命令（主审）

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tests/test_recovery_floor_receipt.ps1
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tests/test_recovery_floor_receipt.ps1 -SafetySelfTest
```

比对 stdout 的 `RECOVERY-FLOOR-RECEIPT checks=10 failures=0`、`SAFETY-SELFTEST checks=12 failures=0`、`CLEANUP ... bytesAfter=0`、`EXIT 0`，以及 `local/issue7-floor-receipt-20261013/result-*.json` 的 `cleanup`/`selfTest`/`rootCreation`/`junctionRemovals`/`resultRefusals` 段。

---

## 14. I5 轮：结果记录的真实性、部分生成根与子进程身份（2026-10-13）

### 14.1 范围与冻结身份

- 只改 `tests/test_recovery_floor_receipt.ps1`（I4 版 `B031D497…`/766 行 → `71E8440D04EAE3CBA258AE1CFBC222799E874EEB677E919B5B472B259A292F59`/1126 行）并追加本节。
- 产品 `src/EtgMultiplayerRecoveryCommit.cs` `1671C78D…`、夹具 `tests/RecoveryFloorReceiptTests.cs` `989121C1…`、既有回归 runner `tests/test_recovery_journal_income.ps1` `1C7F71A9…` 本轮**均未修改**；HEAD 仍 `5acebfb8…`；未 commit/push。

### 14.2 主审反例（真实内存）与修复

反例：从 runner AST 载入 `Write-RoundResult`、只 mock `Write-NewFile` 的首次 `CreateNew` 冲突后，得到最终 `BLOCKED`/`realRefusals=1`，但 fallback 内 `savedFallbackStatus=PASS`、`savedRefusals=0`，可用记录 0 字节。根因三条：`$json` 在循环前只序列化一次；失败后仍把旧文本写进 fallback；状态在写完之后才改成 `BLOCKED`（`+=` 还会让已捕获的数组引用停留在旧空数组）。

修复（`Get-RoundResultObject` / `Write-RoundResult` / `Test-WrittenResult` / finally 顺序）：

1. 每个目标在写之前按 **LIVE** 状态重新序列化，不再复用入口快照。
2. 被拒的持久写**就是** `BLOCKED` 决策：在序列化 fallback **之前**落到 `$script:status`；refusal/fallback/write-error 先入数组再序列化；fallback 名只取一个（`…-refused-<guid8>.json`），失败不换名重试。
3. 拒绝前记录目标 SHA、拒绝后复查：被拒目标必须逐字节不变，被改动则再记一条写错误。
4. 写完后 `Test-WrittenResult` **读回实际字节并解析**，与最终状态逐项比对：`status`/`stage`/`invocationId`/`writeMode`/`faultInject`/`compileExit`/`testExit`、refusals/fallbacks/writeErrors/verifyErrors/childRuns/regressionSuites 计数、`cleanup.removed`、`rootCreation.directoryCreated`/`ownerNonceWritten`；缺失、0 字节、不可解析或不一致 ⇒ `RESULT-VERIFY-ERROR` + `BLOCKED`（exit 2）。
5. finally 顺序改为：in-root 记录 → 清理 → **状态定稿** → 持久写 → 读回核验；不存在“写后再改状态”的路径（唯一例外是核验失败自身，它被明确报出并非 0 退出），也绝不重写第一份结果。

两条自检控：`result-fallback-json-matches-final-state`（正控，实测 `parsedStatus=BLOCKED refusedInJson=1 fallbacksInJson=1 verify=consistent firstShaUnchanged=True`）与 `legacy-stale-fallback-is-detected-by-verifier`（红控：自检开关 `$script:legacyFallbackSerialization` 复现旧的“一次序列化”写法，核验器必须报出 `field 'status': written 'PASS' vs final 'BLOCKED'` —— 核验器不是橡皮图章）。

### 14.3 部分生成根（nonce 失败）与诚实记录

- `New-OwnedRoot` 分步记录生成状态：`directoryCreated`/`createdUtc`/`resolved`/`ownerNonceWritten`/`ownerNonceError`；nonce 写失败时，抛出前 `directoryCreated=true` 已在结果状态里。
- 新增 `Remove-PartialOwnedRoot`：owner 对象不存在但目录确实存在时，**绝不**报告“没有创建根”——按已记录绝对路径复核（本轮 `%TEMP%` 直接子、祖先链与子树无重解析、若存在 `round-owner.json` 必须属于本进程），同 pwsh 删除并记录 bytes/files；无法核实或删不掉则记 `blockedReason` + 真实 `residualPaths` + `BLOCKED`。finally 的 cleanup 段同步区分 “partial root” 与 “no root was created”，并写入 durable 结果的 `partialRootCleanup` 段。
- 新控：`partial-root-nonce-failure-recorded-and-cleaned`（自检内注入 nonce 写失败：`threw=True directoryCreated=True ownerNonceWritten=False existedAfterFailure=True partialRemoved=True gone=True`）与 `partial-root-unverified-nonce-refused`（外部 pid 的 nonce：`removed=False bytesBefore=4149 keepSurvived=True ownerNonceVerified=False`）。
- 历史如实记录：I4 之前 `-SafetySelfTest` 的 `8/8` 不覆盖删除实现，不能当守规证明；I4 发现的“根已创建却被 finally 报成未创建”只存在于 I4 版本，本节用分步状态 + 实测控件取代它，**未改写任何旧失败记录**。

### 14.4 子进程身份（真实 PID/start/wait/exit）

- csc 与夹具 exe 不再用 `& … *>`：统一走 `Invoke-RecordedProcess`（`Start-Process -WindowStyle Hidden -PassThru -Wait` + stdout/stderr 重定向后合并到同一日志），`childRuns` 记录 `name`/`pid`/`pidStartTimeUtc`/`awaited`/`exited`/`exitCode`/`argumentLine`/`log`；自检子进程走同一路径。
- 轮内不变量：编译/夹具跑完后，`childRuns` 若缺 `compile`/`fixture` 或缺 pid/start/awaited/exit ⇒ 记入 `fenceErrors` ⇒ 整轮 FAIL（不凭进程名或时间猜来源）。
- 实测：主路径 `compile:pid=6728:exit=0:awaited=True|fixture:pid=10444:exit=0:awaited=True`；回归轮另有 `regression-base:pid=34180`、`regression-postinventory:pid=31340`。

### 14.5 复核入口（既有回归不必等新需求）

`-RegressionSuite <base|postinventory|equipment|hostcontinuation>`：在本轮自有 GUID Temp 根内，以记录式子进程调用**未改动的** `tests/test_recovery_journal_income.ps1`（`-Label`/`-OutputRoot` 指向根内 `regression/`），解析其 `result.json` 与 `SUMMARY`/`RECOVERY-*` 行写入 `regressionSuites`；任一 suite 非 `PASS` 或退出码非 0 ⇒ 整轮非 0。本轮在 10/0 之后复跑：`base` = `SUMMARY checks=65 failures=0`、`postinventory` = `RECOVERY-POST-INVENTORY checks=96 failures=0`（`§5-§11` 的 65/0、96/0 仍只是历史证据，本节给出的是本轮复跑值）。

### 14.6 本轮实测（离线、全新 GUID Temp，命令与真实输出）

| 运行 | 命令 | 结果 |
| --- | --- | --- |
| 主路径 | `<pwsh7> -NoProfile -File tests/test_recovery_floor_receipt.ps1` | `RECOVERY-FLOOR-RECEIPT checks=10 failures=0`；`STATUS=PASS`；`FENCE drift=0 errors=0 clean=True`；`CLEANUP removed=True 27877595 字节/33 文件 → 0`；`EXIT 0` |
| 自检 | 同一 runner `-SafetySelfTest` | `SAFETY-SELFTEST checks=16 failures=0`；`CLEANUP removed=True 150292 字节/23 文件 → 0`；`EXIT 0` |
| 回归入口 | 同一 runner `-RegressionSuite base,postinventory` | 10/0 + `REGRESSION base status=PASS exit=0`（65/0）+ `REGRESSION postinventory status=PASS exit=0`（96/0）；`CLEANUP removed=True 30691322 字节/86 文件 → 0`；`EXIT 0` |

I4 的 12 项控在本轮仍全部 PASS（外部新目标生成前拒绝 `created=False`、同 shell 解链 `targetSurvived=True childrenSpawned=0`、结果冲突拒绝且首份 SHA 不变、锁定清理残留带 bytes、注入漂移/不可读 ⇒ FAIL+清理）。全部结果的 `resultVerifyErrors=0`、`resultRefusals=0`、`resultFallbacks=0`、`resultWriteErrors=0`。

### 14.7 身份

runner `71E8440D…`（1126 行）；产品 `1671C78D…`；夹具 `989121C1…`；既有回归 runner `1C7F71A9…`；csc `46809206…`；抽取器 `19B871C3…`；冻结输入 23 项 / `1,354,143` 字节（回归轮）。durable 结果：`result-20261013-043017-540-444ae0f2.json`（`5A47C804…`，主路径）、`result-20261013-042948-283-01808c76.json`（`08481ECE…`，16/16 自检）、`result-20261013-043022-338-5fd2141b.json`（`4F347802…`，含回归）；回归子结果 `base` `6BFAA3A6…`、`postinventory` `80F4665C…` 位于本轮 Temp 根内并随根删除。

### 14.8 清理与残留

- 三轮自清：`27,877,595/33 → 0`、`150,292/23 → 0`、`30,691,322/86 → 0`；清理后 `%TEMP%` 下 `issue7-*` 根 = 0。
- `local/issue7-floor-receipt-20261013/` 现有 38 文件 / `791,828` 字节（I2/I3/I4 与本轮的 `result-*`、`inputs-*`），全部 `CreateNew` 新文件；未覆盖任何旧结果、未补录/搬移旧拒绝物、未扫描删除旧 Temp 或旧 local、未触碰他人 local 目录；本轮不删 local 文件，故不涉及 schema-3。

### 14.9 未覆盖边界

1. 产品 `1671C78D…` 与夹具 `989121C1…` 冻结；本节**不改变** `§5-§13` 的产品结论；`10/0` 仍只是 runner 主路径结果，`#7` 未完成。
2. legacy 红控是自检内对旧写法的**有界复现**（`$script:legacyFallbackSerialization`），不是 I4 旧文件的字节级回放——该 runner 未入 Git 且被原地编辑，旧版字节未保留。
3. `Start-Process` 给出的是进程对象身份（PID/start/exit），不是内核句柄穷举；清理仍是 delete-after-verify（nonce/边界/重解析/实际依赖/同步子进程），未做句柄级排他复验。
4. 回归入口本轮只跑 `base`/`postinventory`；`equipment`/`hostcontinuation` 入口已实现但未跑。
5. 未执行 Unity/native/Wwise 方法体、未启动 EtG、未部署、未改正式插件；未 commit/push、未改公共 current 台账、未关 #7。

### 14.10 复跑命令（主审）

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tests/test_recovery_floor_receipt.ps1 -SafetySelfTest
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tests/test_recovery_floor_receipt.ps1
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tests/test_recovery_floor_receipt.ps1 -RegressionSuite base,postinventory
```

比对 `SAFETY-SELFTEST checks=16 failures=0`、`RECOVERY-FLOOR-RECEIPT checks=10 failures=0`、各轮 `CLEANUP ... bytesAfter=0`、`EXIT 0`，以及 durable 结果中的 `selfTest`/`resultVerifyErrors`/`childRuns`/`regressionSuites`/`partialRootCleanup`/`rootCreation` 段。

---

## 15. I6 轮：主审独立验收记录与精确集成路径（2026-10-13，仅记录/台账，不改代码）

本节只登记主审已发布的验收回执与冻结身份，**不改写 #7 comment 320 的三份回执、不改写 `local/issue7-main-review-20261013/` 内三个 `result.json` 的字节**，也不新增产品功能。

### 15.1 主审三轮独立复跑（均真实退出 0、source fence 无漂移、结果与清理回读一致）

| 轮 | 覆盖 | 回执（`local/issue7-main-review-20261013/`） | 容量 |
| --- | --- | --- | --- |
| 1 | 楼层回执 `10/0` + `base 65/0` + `postinventory 96/0` | `result-20261013-044513-373-f0d5c295.json` 52,039 B，SHA `569F8DD9BABF9D6A06736CFA46C42966774248B906B7AB2C3075324F65926D55` | Temp `30,692,382 B / 86 文件 → 0` |
| 2 | 楼层回执 `10/0` + `equipment`、`hostcontinuation` 两个既有入口均 `PASS/compile0/test0/child0` | `result-20261013-045113-218-28ac3135.json` 80,120 B，SHA `1F9A5A3A39D72D7848B18812AEA8295D79F4F0A5C1CF031F7F4DCDA6AE0BDBF1` | Temp `30,862,639 B / 88 文件 → 0` |
| 3 | `SafetySelfTest 16/0`（含结果 fallback 假 PASS、nonce 写失败的部分根、不覆盖旧文件、真实 junction、清理阻塞、source/hash 故障负控） | `result-20261013-045113-178-d0c216db.json` 21,652 B，SHA `17771ED4F9EAD1BD2BA4B1291BB1FEE785D65B07D0563CE25DE9A474CB1A5711` | 父测试根 `150,295 B / 23 文件 → 0` |

- 这两个旧入口（`equipment`/`hostcontinuation`）**没有同形 checks 总数**，本节不伪造计数。
- 父安全根数字只代表父轮自清，**不代表全部子控制累计**：子控制根各自单独关闭（见 §14.3 的 `partialRootCleanup`/`guardRemovals` 记录）。
- 三个精确 Temp 根主审回查均不存在；本轮未清理任何旧产物。四个正常 `csc`/夹具/回归进程每轮都记录真实 `PID/start/awaited/exited`；安全控 6 个子进程的非 0 是预期拒绝，父轮退出 0。
- 证据层仅普通 CLR 与受控 Unity/native 边界；真实 `AcceptFloorDescriptor` 方法被**抽取执行**，不是原生游戏/四端/Steam/性能验收。

### 15.2 冻结候选身份（I5 提交候选，主审复跑即基于这些字节）

| 路径 | SHA256 |
| --- | --- |
| `src/EtgMultiplayerRecoveryCommit.cs` | `1671C78D545059711C9CC44714E98D0B473868189885BBE99DEC1158B4F0E623` |
| `tests/RecoveryFloorReceiptTests.cs` | `989121C1A0A17DAC1FF0323BA46984E2D90BA3D255BAA3942BBE1DB975FF249F` |
| `tests/test_recovery_floor_receipt.ps1` | `71E8440D04EAE3CBA258AE1CFBC222799E874EEB677E919B5B472B259A292F59` |

### 15.3 当时实际输入（不得声称全部来自 origin 已接受树）

- 协议输入包含 **G 尚未提交的协议 132**（Protocol 源 SHA `70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213`）；
- 楼层输入包含 **D 的 `src/EtgMultiplayerFloors.cs` 候选**，完整 SHA256 `DCD8C4DE6DB6982D7BB6B18D6E9A98C09C80BF6634BD1AAFCF83A9C05C01D6D7`（54,873 字节；Floors 产品写权属 **#12** 工作者，不在 #7 提交清单内）；
- 额外 HEAD+候选隔离验证命令在 CreateProcess 前被策略拒绝，**BLOCKED 且未执行/未生成文件**；不换方式重试，既有三轮是**工作区输入回归**（出处：收件箱 `msg_3b5a25793a1f` / #7 comment 323）。
- 因此本轮结论绑定的是**当时工作区输入**，不是某个已全部接受的上游树。

### 15.4 核心候选9条 + 附属3条 = 总计12条

| # | 路径 | 状态 | 当前 SHA256 |
| --- | --- | --- | --- |
| 1 | `src/EtgMultiplayerRecoveryCommit.cs` | M（产品最小修复） | `1671C78D…` |
| 2 | `tests/RecoveryCommitFixture.cs` | M | `260BC14D636D6CB557B41F1D54910A66E4BC5CED260C5AF743A483A11514342C` |
| 3 | `tests/RecoveryHostContinuationTests.cs` | M（**一行**夹具适配：`descriptor` 边界改 `new FloorDescriptor()`，主审 `hostcontinuation` 已通过） | `D6D9A8FBBC37309B48B42734B52C221522775E4DCDEFCE4C98422CD5790476ED` |
| 4 | `tests/RecoveryInventoryFailureTests.cs` | M | `2641F2DA599AFD18EC9D166EB88BDF26D727453E660BABF6ED2893287D9E7EF9` |
| 5 | `tests/RecoveryJournalIncomeTests.cs` | M | `96C7E66D8A4C1749D1D072DF83F5ABE317EEBFB39B97549F83AF48CA6B88751B` |
| 6 | `tests/RecoveryPostInventoryTests.cs` | M（楼层代次续期正负控与诊断） | `B2A3390473BA2282EB89EEE0B6775F84E43C7A6B545FBAD66EB16CBC28E1BECD` |
| 7 | `tests/RecoveryFloorReceiptTests.cs` | ?? 新增 | `989121C1…` |
| 8 | `tests/test_recovery_floor_receipt.ps1` | ?? 新增 runner | `71E8440D…` |
| 9 | `docs/current/issue7-dsh-recovery-review-20261013.md` | ?? 新增证据（本文件） | 本文件不写自哈希；最终 SHA256 见提交回执 |

附属的 `tools/sync_implementation_progress.json`、`docs/current/PROJECT_STATUS.md`、`docs/current/NEXT_GOAL.md` 也全算本次同步（3 条），因此本次同步总计 **12 条**（核心 9 + 附属 3）。

**不盲全仓暂存**：`src/EtgMultiplayerFloors.cs`（产品写权属 #12）与其余工作组未验收的 M/?? 改动（`tests/AuthoredAudioRecoveryTests.cs`、RoomVisibility、Goop/NPC/Companion/音频/反射等）一律不属于本次同步清单。

### 15.5 准确验收边界

1. **已覆盖**：host 接受后续 floor 的**真实 descriptor 消费者**；同一 `player`/`host`/`connection`/`journal` 身份；完成回执在合法新 `Dungeon`/`data` + ready 模型后**只续期、不重放 native**；失败/`quarantine`/旧代/身份漂移**拒绝**；新的活 `player` **不可**采纳另一个活 `player` 的已完成回执。
2. **仍是替身**：Unity 世界、NPC/drop/native 执行边界仍由夹具替身；**不是全 #7 完成，也不是全 Goal 完成**；主机恢复仍是楼层边界续局，不宣称任意崩溃房间原样还原。
3. **不夸大**：进程/文件检查是观察（`Win32_Process` 枚举 + 同步子进程完成证明），**不是内核穷举或 TOCTOU 证明**；句柄级排他只存在于 `tools/prune_local.ps1` 的 schema-3 执行路径。
4. **保留**：原失败（含 `96/1`、`95/2`、编译失败轮、`8/8` 时代的删除实现缺陷）与旧清理 `BLOCKED` 记录如实保留、不改写；本轮不冻结“永久保留”策略。
5. 未执行 Unity/native/Wwise 方法体、未启动 EtG、未部署、未覆盖正式 DLL；未 commit/push；#7 与全 Goal 保持开放。

### 15.6 台账同步（本次仅 4 个文件可写）

`docs/current/issue7-dsh-recovery-review-20261013.md`（本节）、`tools/sync_implementation_progress.json`（仅 `recovery-namespace` 节点新增 `floorReceiptRenewal` 子项）、`docs/current/PROJECT_STATUS.md` 与 `docs/current/NEXT_GOAL.md`（仅 #7 窄摘要 + 本文件链接；#14/#19/#10 等已同步段落保留，不改分母、不关闭任何项）。JSON 台账用 `System.Text.Json` 严格解析校验，剥离新增字段后其余结构与 `HEAD` 版本一致、未重排全表。
