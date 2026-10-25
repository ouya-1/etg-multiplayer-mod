# 姿态可用性（`hasPos`/`lastPacketTime`）与姿态计数可观测性（产品票 #325 PREREG v2）

- 票号：**#325**（owner `hephaestus-325-a1`，P0 产品缺陷链：换层后主机永久 `no-pos` ⇒ 离场门恒 veto）。
- 本文件是 #92 lane 草案（47 行 / 5,005 B / sha256 `1196d8f2472aad2a7128276a28958b748acfde54d8aade7225801079d8ada573`）的**改写与改名**；sisyphus 写域裁定：草案归本 lane 独占，#92 已冻结不再改本文件；v1 原文用 `git show 0b936c3c:docs/current/nopos-haspos-availability-prereg.md` 可取。
- lane：worktree `.claude/worktrees/325-a1` / 分支 `wt/325-a1` / base = `a6fb50e5`（R22 后最新 main；合并前以 `git merge-base main HEAD` 复算，epoch 号以 sisyphus 台账为准，不写死）。
- 基线源码：`src` 树 `3312b24a59e156c0e71285ed8b750635bc2bbb1d`；锚点 blob（本 PREREG 落盘时实测）：

| 文件 | 行数 | sha256 |
| --- | --- | --- |
| `src/EtgMultiplayerSession.cs` | 1074 | `d6abf70c026503864f188e4a7bdfc649a83cf51aa26abc3815122243ef39ade2` |
| `src/EtgMultiplayerMod.cs` | 8128 | `eb379f98b15fd171d5eef9c44c0a48b443eb44b98bb93c0157d76503c744740d` |
| `src/EtgMultiplayerProtocol.cs` | 1387 | `7b89deae5685669416b41365bf2c577148b8df633d9161765661e33f94e1d80f` |
| `src/EtgMultiplayerExits.cs` | 786 | `1bc1e62f4e48cecde1320491758bfb7103a9d9843aef15e49b0751f6e1c10812` |

- 版本状态：**v2（先送审，本轮 `-- src` = 0 B）**。v1 把 `:528` 写成「已证实根因（4a 强候选）」；v2 依据 minos/sisyphus 两处证据修正 + **R22（快照行只能判状态、不能判频次；水位字段必须带作用域）**，改为：
  1. **计数先行**（C1，零行为改动）——先把「到达 / 丢弃 / 同源修订 / 水位」变成可区分读数；
  2. **语义修复独立成立**（C2）——「同一源样本的修订包更新了位置值却不置可用性」在语义上就是错的（**R21**），**不依赖 A 侧窗口数据**；
  3. 机制定性（H1/H2/H3）**留给下一窗按 C1 计数判读**，本 PREREG 不预设真因。
- **v2.1 补充（GO 前、同窗内，不改变任何判据）**：①补录一条 C2 会波及的现有断言 —— `tests/test_room_admission.ps1:140` 的变异负控 `corners-not-hashed` 的 `Expected` 字符串引用了旧 token；C2 改名后必须同步该 `Expected`（否则既有门会以「mutant 未检出」假红）。②登记一条台账事实（R20 同族，sisyphus 要求）：`poseSourceTick` 的注释宣称「源时钟跨层存活」，但**实际承载者是 `RemotePoseWatermark` 的 `SourceMs/HasSourceMs/AnchorTick/AnchorLocal`，不在 `Peer.poseSourceTick` 字段里**；该字段只写不读。③排期约束：GO-77b3 窗口绑 `src=3312b24a`，**收窗并收到 GO 之前不合并、不动 `src`**。
- **v2.3 补充（GO 前、同窗内）**：①C2 代码块按实现补 `bool revisionHadPos` 守卫（CS0136：同方法普通路径已用 `hadPos`）；②§6.4 C2 计数口径修正为「`player.hasPos = true;` base 2 + 新增 1 = 3」；③§6.5 增记两档模拟验证（C1-only 与 C1+C2，真实 `src` 未动）。
- **v2.2 补充（GO 前、同窗内；改的是离线门口径，不动产品判据）**：
  1. **N7 口径修正**：`history` 的既有语义是「同 seq 修订**原地替换**最新样本、不增长」（`src/EtgMultiplayerSampleHistory.cs:99-107`）；**重置后第一个修订**会把 0 补成 1，其后重复修订保持 1。故 N7 拆两段：**无重置修订 ⇒ 长度不变**（独立分母＝驱动的普通样本数 3）、**重置后修订 ⇒ 长度恒为 1**（独立分母＝驱动的修订数/重置次数），并打 `history-drift driven=/before=/after=`。v2 §6.3 N7 原「`historyDelta==k`」**作废**（k 不是先验量，属自造分母）。
  2. **新增 P7（静态）**：`poseTx` 无法离线动态执行（发送路径依赖 Unity 主循环），改由门内**静态断言**证明：恰好一处、位于 `playerStateSendSeq++` 之后与 `BuildPlayerStatePacket` 之前、且被 `[diag]` 打印。
  3. **新增 P8（冻结基线值）**：修前数值由 `tests/fixtures/pose-availability/base-3312b24a.json` 冻结（provenance 含 `srcTree`/base rev/`session blob sha256`/捕获命令/捕获目录），C2 门逐字段比对 **2 用例 × 10 字段**；`hasPos`/`lastPacketTime` 按设计变化，**不**入比对集。
  4. 门分三档 `-Stage pre|counters|fixed`：`pre` 只捕获基线；`counters` 在 C1 未落地前**必须**以 `PRODUCT-LOG-MISSING` 拒绝运行（证明门真的挂在 C1 的产物上，不是靠自证）。

## 0. 硬边界（越界即退回）

1. **两提交分序**：C1 = 只加计数/日志（`src` 零行为改动）；C2 = 只改可用性判定。C1 的离线门全绿后才允许 C2；不得把两者压成一个提交。
2. **只改可用性**：C2 只允许新增 `player.hasPos = true;` 与 `player.lastPacketTime = arrivalTime;` 两个赋值（+`same-rev` 迁移日志）。`netPos`/`lastPos`/`history.Add`/`PoseGate` 接受条件/离场门判据（`ExitGateSatisfied`/`ExitGatePositionCause`）**一律不动**。
3. **不许 fail-open**：**真·无位置**（从未收到任何被接受姿态的 slot）必须仍 `hasPos=false` ⇒ 门仍 `veto:readings-missing:position`（Lead 补丁③）。
4. **可证伪的机械形式**（不是承诺，是门内断言）：见 §6.4；`-- src` 的两条 grep 必须实测输出，空输出也要贴。
5. 不碰 #324 的 `reason`/`cause` 闭集与两条日志格式；不碰 #92/#77 写域与任何他人夹具；不碰 Gitea、不启 EtG、不改主树。
6. **产品身份翻转**：C1 一落地 `src` 树就变 ⇒ R16/R17 重基线化，`3312b24a` 上的旧窗读数（GO-92d）**不得**与新树读数拼同比（见 §8）。

## 1. 事实分层（哪些可用、哪些不可用）

### 1.1 源码事实（可复算，不随窗口结论升降级）

- `src/EtgMultiplayerSession.cs:348-357` `ResetRemotePoseSpatialState`：清 `history`、`hasPos=false`、`hasPoseSourceTick=false`、`lastPacketTime = lastPoseRenderTime = poseUpdatedAt = -99f`；**不触碰** `poseGate.Watermark`，保留 `poseSourceTick` 值。
- `:526-527` 在分支**之前**写 `hasPoseSourceTick/poseSourceTick`；`:528-545` `if (accepted.SameSampleRevision) { … }` 更新 `netPos/lastPos/history/flags/floor` 后 `return`，**不置 `hasPos`、不更新 `lastPacketTime`**；`:556-559` 仅正常路径置位（`lastPacketTime = arrivalTime`、`hasPos = true`、`poseUpdatedAt = arrivalTime`）。
- `:533` `prevNetPos = player.hasPos ? player.netPos : position;` ⇒ C2 之后同一行会因 `hasPos` 翻真而改变**输入选择**（不是改数值，见 §4.3 显式声明）。
- **`poseSourceTick` 在产品里只写不读**：`grep -rn 'poseSourceTick' src/` = 2 处（声明 `src/EtgMultiplayerMod.cs:343`、写入 `src/EtgMultiplayerSession.cs:527`）⇒ 方案 B 的原样形式（清 `poseSourceTick`）**不可能改变任何分支**。
  - 台账（R20 同族，sisyphus 已收录）：`:345-347` 注释宣称「source sequence/clock 必须跨换层存活」，但**实际承载者不是该字段**，而是 `RemotePoseWatermark.SourceMs/HasSourceMs/AnchorTick/AnchorLocal`（`ResetRemotePoseSpatialState` 从不清 watermark）。**注释宣称 ≠ 实际承载**，后续引用该注释的判据必须先核对真实消费者。
- 计数/日志缺口（R21/R20 同族，本票 C1 要补）：
  - `:440` `envelopedPosePacketsIn++` 已存在（`[diag] envPoseIn:`），但**不是 per-slot**；
  - `:441-442`（slot 越界）与 `:491`（`RoomFootprintWire.TryRead` 失败）**静默 `return`，无计数**；
  - `:511-517` 五类拒绝有计数但**非 per-slot**；`:528` 的同源修订接受**完全无计数**；
  - `RemotePoseWatermark` 已有 `Revisions/DuplicateRejects/StaleRejects/NamespaceRejects/Discontinuities/Resets/LastRejectReason`（`src/EtgMultiplayerProtocol.cs:1209-1217`、`:997-1021`、`:1281/1288/1296`），但 `[diag]` 只打印 `seq=`（`src/EtgMultiplayerMod.cs:7678-7679`）；
  - `hasPos` 迁移无日志（只有「有坐标才打印」的间接证据，`src/EtgMultiplayerMod.cs:7583/7677`）。

### 1.2 窗口读数（**R22 限用**：只判状态，不判频次；水位必须带作用域）

- A 侧 `[s1 …]` 共 29 条**定时快照**（`TickLog` 节流：`src/EtgMultiplayerMod.cs:7658-7660`），带坐标 3 条（`seq=6/68/133`）、其余 26 条无坐标（`seq=68` 1 条、`seq=156` 1 条被节流重复 25 次 ⇒ **n=1**）。
- `[s1 … seq=` 的语义 = **A 侧对客机姿态（slot 1）的 poseGate 水位**（`Mod.cs:7678-7679` 读 `p.poseGate.Watermark.PoseSeq`）；`hasPos=false` 是 A 侧该 slot 的**当前状态**。B 侧 `[s0 … seq=2729]` 是 **B 侧对主机姿态的水位**——两条是**不同流，不可相减**（R22）。
- 同批 `[diag]`：五类拒绝计数（`staleSeq/dupSample/poseOrig/poseSess/barePose`）全 0；`nsReset:2`；`envPoseIn:104/out:2708`。
- **唯一可用的行序推断**（92-a2）：最后一条带坐标样本在最后一次重置之前；`PoseSeq=156` 说明曾接受至 156；正常接受必置 `hasPos=true`（`:558`）⇒ 现态 `hasPos=false` 只能由**其后**的重置解释 ⇒ **重置之后没有任何包进入 poseGate 并走正常接受路径**。

### 1.3 未定（**不得写进结论**）

- `:528` 分支是否本窗 `no-pos` 的真因（**未证**）；
- 26 条无坐标快照期间姿态包是否到达、到达多少（**未观测**）；
- B→A 姿态是否在 `:491` footprint 解码处被静默丢弃（92-a2 提出为唯一已知静默路径，**候选，未观测**）。

## 2. 机制假设与判读协议（禁止用修法反推机制）

| 假设 | 判据（同一窗、带分母） | 结论 |
| --- | --- | --- |
| **H1 前置丢弃** | `poseRx1>0` 且 `poseDropFootprint`（或其它 `poseDrop*`）`≈ poseRx1`，`sameRev=0` | 包从未进 poseGate；`:528` **不是**本窗真因，但语义缺陷仍按 R21 修；`:491` 静默丢弃另开票 |
| **H2 修订可用性缺口** | `poseRx1>0`、`sameRev>0`、`poseDrop*=0`、`hasPos` 仍 false | `:528` 路径即本窗真因；C2 应使其恢复 |
| **H3 未到达** | `poseRx1==0` | 网络/会话/席位层（本票不修，交 #92/网络票） |

- 三项判读都在**同一次窗**内取；任一项未观测必须落 `unobserved(<原因>:<细节>)`，**不得落 0**（R2）。
- 计数是**累计计数器**，不是快照频次：`poseRx1` 从 0→104 的变化证明「到达过 104 次」，**不能**用「快照里 seq 重复 25 次」证明频次（R22）。

## 3. 选 A 不选 B（论证 + 双方反例）

### 3.1 方案 A（采用）

`SameSampleRevision` 分支在写完 `netPos/lastPos/history` 之后、`return` 之前，**同时**置 `player.hasPos = true;`、`player.lastPacketTime = arrivalTime;`，并打一条 `reason=same-rev` 的迁移日志。

理由（三条独立成立）：
1. **语义**：一个被 gate 接受的修订包携带坐标，证明「对端在该 floor 上位置已知」且「链路活着」⇒ 可用性标记与到达新鲜度**必须**跟上（R21）；这正是 `:556-559` 对普通样本的语义。
2. **数值零改动**：`netPos/lastPos` 的写入内容、`history` 的写入、`floor` 的写入、PoseGate 的接受条件全部不变（§6 负控 N6/N7 钉死）。
3. **不扩大接受面**：被拒的路径（陈旧 seq / 重复负载 / 修订换 floor / 会话与绑定不匹配）仍在 gate 处被拒，A 不改变任何拒绝（§6 负控 N1-N4、N8）。

A 的反例/风险（已评估）：
- **旧 floor 坐标被当成可用**：`Protocol.cs:1265-1275` 对「同 seq 但 floor 不同」判 `StaleSequence(revision-floor-mismatch)` ⇒ **能进修订分支的包，floor 必等于水位 floor**；分支本身也已写 `player.floor`。所以 A 只会把「代码已经当作当前位置用于渲染的坐标」标为可用，不引入跨层混用。
- **`prevNetPos` 的输入选择随 `hasPos` 翻真**（§4.3）：只影响 `InterpEntity` 的渲染插值，不影响离场门/位置真值/历史写入；在 PREREG 显式登记，不隐藏。

### 3.2 方案 B（不采用）

B 原样（`ResetRemotePoseSpatialState` 一并清 `poseSourceTick`）：**构造上即 no-op** —— 该字段产品侧只写不读（§1.1 第 4 条），接受分类在 `RemotePoseWatermark.Accept` 内，读的是 watermark 的 `PoseSeq/HasPoseSeq/LastPayloadHash/Floor`，而 `ResetRemotePoseSpatialState` 从不清 watermark。清它**不会**让下一包走正常路径。

B 的「强版本」（重置时同时清 watermark 的 `HasPoseSeq/LastPayloadHash`）**必须放弃**，三条硬理由：
1. **会改变接受面**：`HasPoseSeq=false` 使下一包无条件成为「首个样本」，旧 floor 的陈旧/重复包会被当作新样本接受（`Protocol.cs:1260-1264`）⇒ 重开 P1-05 双水位缺陷类别；违反「不改 PoseGate 接受条件」与 §6.4 机械检查（会命中 `PoseGate` 行）。
2. **与 `:345-347` 的设计意图冲突**：跨换层要存活的是**源时钟**，它在 watermark 里（`SourceMs/HasSourceMs/AnchorTick/AnchorLocal`）；`Watermark.Reset` 会一并清掉它（`Protocol.cs:1225-1244`），恰好破坏该意图。
3. **不是最小修**：B 强版本还要改 `ResetRemotePoseSpatialState` 的语义（它被 5 处调用：换层 teardown、命名空间绑定/重建、释放、discontinuity），波及面远超本票。

## 4. C2 修法（精确到行）

### 4.1 目标 diff（`src/EtgMultiplayerSession.cs` 唯一文件）

在 `:528-545` 的 `SameSampleRevision` 分支末尾（`player.floor = BitConverter.ToUInt16(data, 22);` 之后、`return;` 之前）插入：

```csharp
// R21: a same-source-sample revision still proves the peer's position is
// known on this floor and that the link is alive, so availability follows
// even though the sample's own clocks (lastPoseRenderTime/poseUpdatedAt)
// must keep the original source spacing.
bool revisionHadPos = player.hasPos;
player.hasPos = true;
player.lastPacketTime = arrivalTime;
if (!revisionHadPos) LogPoseAvailability(player, true, "same-rev", poseSeq);
```

（`revisionHadPos` 而非 `hadPos`：同一方法里普通路径也用 `hadPos`，C# 5 的 CS0136 禁止子作用域先声明同名局部 —— 这是 C2 编译期约束，不是语义改动。）

时钟语义：`lastPoseRenderTime` 与 `poseUpdatedAt` **不刷新**（样本本身没变新），只刷新**到达**新鲜度（`Mod.cs:296` 注释：`lastPacketTime` 是 arrival freshness，never source render time）⇒ 与 `:556-559` 的普通样本语义一致。

### 4.2 会影响哪些现有断言（逐条 + 处理）

| 位置 | 现有断言 | C2 后的处理 |
| --- | --- | --- |
| `tests/RoomAdmissionTests.cs:515-516` | `remote.lastPacketTime == acceptedTime`，token `same sample corner revision updates without refreshing time` | **必改**：`lastPacketTime == Time.unscaledTime`（该用例 `10.5`）；token 改名 `same sample corner revision refreshes arrival freshness only`（R20：名字必须与实际测到的一致） |
| `tests/RoomAdmissionIntegrationTests.cs:145-149` | `lastPacketTime == 10 && poseUpdatedAt == 10 && lastPoseRenderTime == renderBefore`，token `same-sample revision cannot refresh either clock` | **必改**：`lastPacketTime == 11.6`（该用例 `Time.unscaledTime`）；`poseUpdatedAt==10`、`lastPoseRenderTime==renderBefore` **保持**；token 改名 `same-sample revision refreshes arrival only, not the source clocks` |
| `tests/test_room_admission.ps1:140` | 变异负控 `corners-not-hashed` 的 `Expected = 'FAIL same sample corner revision updates without refreshing time'` | **必改**（v2.1 补录）：同步为新 token；否则既有门会以「Mutation not detected」假红 |
| `tests/RoomAdmissionIntegrationTests.cs:181-184` | teardown 后 `!peer.hasPos && history.Count==0 && lastPacketTime<0 && …` | **不改**：读的是「重置本身」，该处无包进入 |
| `tests/RoomAdmissionIntegrationTests.cs:129/135/140/156` | 普通样本/队列/源时钟断言 | **不改**（非修订路径未被触及） |
| `tests/HeartbeatPoseTests.cs:180` | 心跳不得刷新 `lastPacketTime/poseUpdatedAt` | **不改**（心跳路径本票不动） |
| `tests/FourPlayerScenario.cs:647`、`tests/FourPlayerTrailerScenario.cs:537` | 场景轮询「`lastPacketTime` 足够新」 | **不改**（变新只会更容易通过，不是「禁止刷新」断言） |
| `tests/R2ContractTests.cs`、`tests/PoseTimelineReplay.cs` | protocol/watermark 契约与时间线 | **不改**（`src/EtgMultiplayerProtocol.cs` 未改） |

全量扫描口径：`grep -rn 'lastPacketTime' tests/*.cs tests/*.ps1`（40 行）逐条过；上表以外的命中均在**其他夹具的独立 stub/反射场景**里，与 `ApplyRemotePose` 修订路径无关。C2 的门会再跑一次该 grep 并把命中数（独立常量 `ExpectedLastPacketTimeHits`）打进 DRIFT。

### 4.3 二次副作用（显式登记，不隐藏）

- `:533`/`:550` 的 `prevNetPos = player.hasPos ? player.netPos : position;`：C2 后**同一行**在「重置后第一个修订」时仍取 `position`（因为置位发生在分支末尾），但**第二个及以后的修订**会取 `netPos`（上一修订的坐标）。`netPos/lastPos/history` 的写入**内容**不变（负控 N6/N7 钉死）；`prevNetPos` 只喂 `InterpEntity` 渲染插值，不进离场门、不进位置真值。
- 若 minos 认为 `prevNetPos` 也该冻结，则须改 `:533` 行 —— **那会命中机械检查**，本 PREREG 明确：**不在本票做**（另开票）。

## 5. C1 可观测性（token 表、输出格式、读法）

> 唯一原则：**只加计数与日志，零行为改动**。所有 token 必须写明**作用域**（R22）与**分母/来源**（R19 计数可判）。

| token | 作用域 | 递增点（base 行锚） | 分母/来源 | 读法 |
| --- | --- | --- | --- | --- |
| `poseTx` | 本机**发送侧**：进入姿态序列化的样本数（序列化之前，含最终未送达对端的情形） | `src/EtgMultiplayerMod.cs:6622` 附近（`if (type == MsgPlayerState)` 内、`BuildPlayerStatePacket` 之前；与 `playerStateSendSeq++` 同步） | 每次姿态样本 +1；**不含**心跳、不含 GUI 自测回环 | `poseTx` vs 对端 `poseRx` 的不对称定位「没发 / 没到」 |
| `poseRx<slot>`（`poseRx1=`） | 本机**接收侧** per-slot：envelope 姿态到达数，**任何角色/身份/命名空间/poseGate 门之前** | `src/EtgMultiplayerSession.cs:441` 之后（slot 合法后、`if (IsClient)` 之前） | per-slot 数组（slot 0..3，`MaxPeers=3`）；分母＝该 slot 到达数 | `poseRx1==0` ⇒ H3；`>0` 且 `hasPos=false` ⇒ H1/H2 |
| `poseDropSlot` | 接收侧连接级 | `:441-442` 静默 return 前 | 越界 slot 包数 | 到达但 slot 非法 |
| `poseDropFootprint` | 接收侧连接级 | `:491` 静默 return 前；首帧打一行 `pose drop: footprint-read slot=<n> len=<data.Length> rev=<WireProtocol.Revision>` | `RoomFootprintWire.TryRead` 失败数 | **H1 主判据** |
| `poseDropNonFinite` | 接收侧 | `:492-496` | NaN/Inf 包数 | — |
| `poseDropEnvelope` | 接收侧 | `:435-439` | 非完整/非 `MsgPlayerState` envelope 数 | — |
| `poseDropClientNotHost` / `poseDropClientOwnSlot` / `poseDropClientIdentity` | 客机角色门 | `:447` / `:448` / `:450-455` | 各分支 | 客机侧姿态被身份门丢 |
| `poseDropHostLink` / `poseDropHostBinding` / `poseDropHostIdentity` | 主机角色门 | `:460-465` / `:469-473` / `:475-480` | 各分支 | 主机侧姿态被连接/绑定/身份门丢 |
| `sameRev`（`sameRev=`） | 接收侧全局 + per-slot `rev=` | `:528` 分支内（`return` 前） | `accepted.SameSampleRevision` 接受数 | **H2 主判据** |
| 已有 watermark 计数（只打印） | slot 级 | `src/EtgMultiplayerMod.cs:7678` 起：`rev/dup/stale/nsRej/disc/rst/lastReject` | `p.poseGate.Watermark.*`（现成字段） | 拒绝原因归因（含 `revision-floor-mismatch` 与 `stale-source-tick` 的 `lastReject` 区分） |
| `hasPos` 迁移日志 | slot 级 | 4 个迁移点：`:351`（reset）、`:558`（new-sample）、`:683`（legacy 接受路径，裸包拒绝后的防御分支）、`Mod.cs:3196`（客机层失效）；C2 再加 `:528`（same-rev） | 每次翻转一行 | 格式：`pose availability slot=<n> hasPos <old>-><new> reason=<reset\|new-sample\|same-rev\|invalidate-floor> seq=<watermark.PoseSeq\|->` |

- **输出位置**：`[diag]` 行新增 `poseTx=<n>` 与闭集 `poseDrop=slot<n>:foot<n>:fin<n>:env<n>:cHost<n>:cOwn<n>:cId<n>:hLink<n>:hBind<n>:hId<n>`；每个 `[s<slot> …]` 内追加 `rx=<n> rev=<n> dup=<n> stale=<n> nsRej=<n> disc=<n> rst=<n> lastReject=<token>`（后 7 项是**已有字段的打印**，不新增状态）。
- **R22 遵守**：`[diag]` 是 5 秒节流快照，只允许用来读**状态与累计计数水位**；任何「频次」结论必须用累计计数器的前后差（`poseRx1: 0→104`），不得用「同一行重复 N 次」。
- **闭集可机器判读**：token 名单用**唯一来源的 C# 静态数组** + `ExpectedDropTokenCount` 独立常量，离线门断言「数组长度 == 常量 == `[diag]` 实际打印的 token 数」，新增/删除分支必须同时扩数组与常量，否则门红（DRIFT）。
- `reason` 取值为闭集 `{reset, new-sample, same-rev, invalidate-floor}`；**不留自由文本**。重置的触发者（teardown/namespace/release/discontinuity）不在本票区分：`ResetRemotePoseSpatialState` 的 5 个调用者若要带 trigger 需改签名与 `src/EtgMultiplayerRooms.cs` 调用点，属 C1 范围外（另票），此处**不假装**已知。

## 6. 离线门 `tests/test_haspos_availability.ps1`（新增）

### 6.1 构造方式（复用既有抽取式编译套路）

以 `tests/test_room_admission.ps1` 为模板：先把输入拷快照并记 `sha256` manifest，再从 **base 源码**里按方法名抽取
`ResetRemotePoseSpatialState / ResetRemotePoseState / ReleasePeerPoseNamespace / EnsurePoseNamespace / PayloadHash / PosePayloadHash / ApplyRemotePose / ApplyEnvelopedRemotePose`（`src/EtgMultiplayerSession.cs`）、`ExitGatePositionCause` + `ExitGateReceipt` 常量区（`src/EtgMultiplayerExits.cs`），与**真实** `src/EtgMultiplayerProtocol.cs`、`src/EtgMultiplayerSampleHistory.cs`、`src/EtgMultiplayerRoomFootprintWire.cs` 以及新夹具 `tests/HasPosAvailabilityTests.cs`（Unity/`Peer` stub + 合成包构造）用 `csc.exe -langversion:5` 编译并运行。
**两棵树各跑一次**：(a) C1 前的 `base`（修法前基线，产出 `pre.csv`）；(b) 当前 HEAD（`post.csv`）；数值对照用两 CSV 比对，不靠记忆。

### 6.2 正控（必须绿）

- **P1**：重置后第一个包是**同 seq 同 tick 的修订**（payload hash 改变）⇒ `hasPos==true`、`lastPacketTime==arrival`、`poseUpdatedAt`/`lastPoseRenderTime` **不变**。
- **P2**：换层后**新 tick 首包**仍走正常路径 ⇒ `hasPos==true`，`velocity/history` 与 base 树同输入同值（`pre.csv == post.csv` 该行）。
- **P3**：迁移日志：`reset` 的 `true->false` 一行 + `same-rev` 的 `false->true` 一行，且**有且仅有**这两行在用例内出现（echo 触发条件）。
- **P4**：`poseRx<slot>`：N 个合法到达 ⇒ 该 slot 精确 == N；心跳、GUI 回环、越界 slot **不加**。
- **P5**：`sameRev`：M 个被接受的修订 ⇒ `sameRev==M`（分母 M 由驱动包数给定，不由 `sameRev` 自身推）。
- **P6**：`poseDropFootprint`：1 个坏 footprint 包 ⇒ `+1`，且该 slot 的 `poseRx` 已 `+1`（证明「到达早于丢弃」）。
- **P7（静态，v2.2）**：`poseTx` 无法离线动态执行（发送路径依赖 Unity 主循环）⇒ 门内静态断言：`poseTx++;` 恰好一处、位于 `playerStateSendSeq++` 之后且在 `BuildPlayerStatePacket(mySlot, …)` 之前、并被 `[diag]` 以 `poseTx=` 打印；`[diag]` 的 `poseDrop=` 闭集数组长度 == `ExpectedPoseDropTokenCount`（10）且 10 个 token 逐个存在。
- **P8（冻结基线值，v2.2）**：`tests/fixtures/pose-availability/base-3312b24a.json` 的 2 用例 × 10 字段与当前 CSV 逐字段相等（`hasPos`/`lastPacketTime` 按设计不同，不入比对集）⇒ 抓「顺手改位置数值」。

### 6.3 负控（每条都必须能红；红灯即门失败）

- **N1** 陈旧 seq（`seq <= 水位` 且不同负载不算修订）⇒ `hasPos` 仍 false、`lastPacketTime` 不刷新、`stale` 计数 +1。
- **N2** 错 source tick：新 seq + 旧 tick ⇒ `StaleSequence(stale-source-tick)`、`hasPos` false。
- **N3** 完全重复负载 ⇒ `DuplicateSample`、`hasPos` false。
- **N4** 修订但 floor 与水位不符 ⇒ `revision-floor-mismatch` 拒绝、`hasPos` false、`lastReject=revision-floor-mismatch`。
- **N5（Lead ③，fail-closed）** 真·无位置：fresh peer 只收心跳/身份/越界包 ⇒ `hasPos==false`，且抽取的 `ExitGatePositionCause`（`connected=true, blocking=true`）返回 **`no-pos`**。
- **N6（Lead ②，数值不变）** 修订包 `netPos/lastPos` == 合成包坐标 == `pre.csv` 同用例值（逐字段 `float` 相等，含 `floor`）。
- **N7（Lead ④，history 独立分母 + DRIFT，v2.2 口径）** 两段：①**无重置**（先驱动 3 个普通样本把环填满）⇒ 一次同 seq 修订后 `history.Count` **仍为 3**（原地替换，独立分母＝驱动的普通样本数 3）；②**重置后**（历史已清 0）⇒ 连续 k≥2 次修订后 `history.Count` **恒为 1**（第一个补入、其后原地替换，独立分母＝驱动修订数 k）。两段都打 `history-drift driven=<分母> before=<n> after=<n>`，与独立分母不符即 `DRIFT` 并 throw。另断言修订**不改变** `lastPoseRenderTime` 与 `poseUpdatedAt`，且**替换后的最新样本坐标 == 修订包坐标**（证明替换而非追加）。
- **N8（Lead ⑤，修前/修后门判定对照）** 同一串输入跑两棵树，打印两行并断言：
  ```
  gate-before hasPos=false cause=no-pos
  gate-after  hasPos=true  cause=<null|floor-mismatch|stale>
  ```
  允许 `null`（进入距离判定）；**若 floor 不符仍必须 `floor-mismatch`、陈旧仍必须 `stale`**（fail-closed 不退）。窗内若出现 `veto:blocked-players`/`platform-dist`，那是**新读数**，重新判读，不算修好。

### 6.4 机械检查（写成门内断言，不只 PREREG 承诺）

以下三条在 C1、C2 提交前各跑一次，输出贴进回执（空输出也贴）：

```bash
# P1 保护数值/判定：C1 与 C2 都必须为空
git diff -- src | grep -E '^[-+].*(netPos|lastPos|history\.Add|PoseGate|CauseNoPos|anyBlocking|return (true|false))'
# P2 可用性行：C1 只允许日志/计数；C2 只允许 hasPos/lastPacketTime 两个赋值
git diff -- src | grep -E '^[-+][^-+].*(hasPos|lastPacketTime)'
# P3 行数与文件集（值由独立常量给定，不按实际输出推）
git diff --numstat -- src
```

门内断言（`Expected*` 均为**独立字面常量**，与实际输出不符即 DRIFT/throw）：
- C1：`git diff -U0 -- src` 的**删行**不得命中上面 P1/P2 的正则；文件集 == `{EtgMultiplayerSession.cs, EtgMultiplayerMod.cs}`；被保护的 4 个赋值行在 HEAD 中逐字存在且计数与 base 相同（`hasPos = true` 1、`hasPos = false` 1、`lastPacketTime = arrivalTime` 1、`lastPacketTime = lastPoseRenderTime = poseUpdatedAt = -99f` 1）。
- C2：文件集 == `{EtgMultiplayerSession.cs}`；删行为空；`player.hasPos = true;` 在 HEAD 文件里出现 **3 次**（base 2 处：`Session.cs:558` 普通路径 + `:683` legacy 防御路径；C2 新增 1 处），`player.lastPacketTime = arrivalTime;` 出现 **2 次**（base 1 + 新增 1），**diff 的 `+` 行各恰好 1 条**；`+…netPos/lastPos/history.Add/PoseGate` 为空。
- 另钉死 `ExitGatePositionCause` 的 guard 行（`!connected`/`no-entry`/`no-pos`/`floor-mismatch`/`stale`）在 C2 后逐字未动（防「顺手放行」）。

### 6.5 修前基线捕获与两档模拟验证记录（均已执行；真实 `src` 未动）

**A. 修前基线（P8 来源）**

- 命令：`pwsh ./tests/test_haspos_availability.ps1 -Stage pre -SkipMutations`（产品 `src` 树 `3312b24a`，未改任何 `src`）。
- 结果：`HASPOS stage=pre checks=33 failures=0 nativeUnityExecution=false`；CSV：`reset-revision` = `netPos/lastPos (1.3,1.1,2) / floor=2 / poseUpdatedAt=-99 / lastPoseRenderTime=-99 / lastPacketTime=-99 / hasPos=false / history=1`；`new-sample-after-reset` = `(1.2,1,2) / floor=2 / poseUpdatedAt=10 / lastPoseRenderTime=10.05 / lastPacketTime=10 / hasPos=true / history=1`。
- 冻结件：`tests/fixtures/pose-availability/base-3312b24a.json`（比对 10 字段，排除按设计变化的 `hasPos`/`lastPacketTime`）。
- 反证门确实挂在产品上：C1 未落地时 `-Stage counters` 以 `PRODUCT-LOG-MISSING LogPoseAvailability` 拒绝运行（已实测）。

**B. 两档模拟验证（在 `build/325-sim-c1`、`build/325-sim` 的 `src` 副本上打补丁，非真实树；`git rev-parse HEAD:src` 仍 = `3312b24a`）**

| 档 | 树 | 结果 |
| --- | --- | --- |
| `-Stage counters` | 只打 C1（Session+Mod 计数/日志） | `checks=45 failures=0`、`staticChecks=51` 全过、**4 个计数变异负控全部被拒**；`reset-revision.hasPos=false`（可用性仍按修前） |
| `-Stage fixed` | C1+C2 | `checks=49 failures=0`、`staticChecks=51` 全过、**8 个变异负控全部被拒**（含 `remove-same-rev-haspos` / `revision-freshness-from-render-clock` / `reset-keeps-haspos` / `stale-grants-availability`）；`reset-revision.hasPos=true`、`gate-before cause=null`、冻结基线 **20/20 字段相等** |

- 两档都用 `-RepoRoot <scratch>` 跳过 `git diff`（scratch 非 git 树）；**机械 diff 断言只在真实树上跑**（GO 后 C1/C2 各自提交前各一次）。
- 这证明「先计数、后语义」两提交可在同一门上分别验收：C1 门不依赖 C2 的可用性行为，C2 门仍保留 C1 全部计数断言。
- 模拟补丁只存在于 `build/`（构建产物、不入库）；真实 `src` 应用在 GO 之后。

### 6.6 门自身健康度（本票附带发现；两处基线期空转断言已修）

- `tests/test_room_admission.ps1` 在基线 `a6fb50e5` 上就有**两处永远不可能成立的期望**（修复前文本与基线逐字一致，故非 #325 引入）：
  1. **死变异** `wire-accepts-tail`：`Expected = 'FAIL exact wire length 74'`，但夹具尺寸数组是 `{0,24,32,56,70,86,88,100}`（`RoomAdmissionTests.cs:301`）、wire 长 = `Offset 70 + Size 17 = 87`（`EtgMultiplayerRoomFootprintWire.cs:17-18,44`）⇒ **74 永不被打印**。实测该变异只误收 `88/100`（`0/24/32/56/70/86` 仍返回 false）⇒ 正确 token 是 `88`。
  2. **死 wiring 检查**：把协商修订号钉死 `public const byte Revision = 120;`，而基线 `EtgMultiplayerProtocol.cs:563` 已是 `Revision = 139` ⇒ 该项在基线上就必红。
- 两处已在**独立提交 `e1c4aacf`**（只 `tests/test_room_admission.ps1` 两行，非本票引入）修正；修后 `ROOM-ADMISSION checks=290 failures=0`、`MUTATION-REJECTED 54/54`、wiring 6/6、exit 0。
- **教训与建议（转 Lead，可能值得单独成规则）**：一条门里「期望值本身不可产生」会让检查**长期空转**，而门仍显示「全绿」。建议对每条门做一次**期望值反向负控**——把期望值改成不可能出现的值，确认门会红；再改回。一次体检即可暴露同类：死变异（期望 token 永不被打印）、死 wiring（钉死的常量已过期）、死分母（断言数不随被测集合变化）。

## 7. 原生窗验收（由 prometheus 执行；本 lane 不开窗）

1. 窗首行回执：`WINDOW-START`、`stamp`、`plan`、`HEAD_src=<新树哈希>`、`DLL sha256/bytes/mtime/rsp sha256`（R8/R9/R19 A 档）。
2. **判据 1**：换层后 A 侧 `[s1 …]` **必须带坐标**（`hasPos=true`）。
3. **判据 2**：2→3 出现 `Exit gate eval … verdict=allow`。
4. **判据 3（不得冒充修好）**：若 verdict 变成 `veto:blocked-players` / `veto:platform-dist` / 其他 `reason` ⇒ 记为新读数并重新判读；**仅当 reason 不再是 `readings-missing:position`** 才算本票有新进展。
5. **判据 4（机制判读）**：按 §2 用 `poseRx1 / sameRev / poseDrop*` 落 H1/H2/H3；H1 ⇒ `:491` 静默丢弃另开票，本票的 C1/C2 仍算合格（C1 补了可观测性、C2 有 R21 语义理由）。
6. **判据 5（fail-closed 回执）**：若窗内存在「从未收到姿态的 slot」，其 `missing=[<slot>:no-pos]` 必须仍在。
7. **判据 6（编译基线，R15）**：`-BuildOnly` 报 `errors=`/`warnings=` **同时**给路径 + 基线 + `SOURCES=`；旧基线 `errors=0 / warnings=72@4ee913f6` 只作旧表参考，新树必须重测。

## 8. 重基线化（R16 / R17，本票落地即生效）

- **C1 与 C2 各自都会改 `src` 树**（C1 改 Session+Mod，C2 再改 Session）⇒ 每棵树都是新产品身份。
- `3312b24a` 上的 GO-92d 读数（`[s1]` 29 条快照、5 类拒绝 0、`nsReset:2`）归**旧表**；新树读数**分表、不拼同比**（R17）。
- 每棵树都必须重新 `-BuildOnly`（R16 第①类）并记录路径/基线/源码集（R15）；C1 与 C2 之间的窗口读数也不得互相拼同比。
- 本 PREREG 的默认排期：**两个提交一起合入、一次窗**（窗内同时读计数与 `hasPos` 验收）。若 sisyphus 决定 C1 单独一窗，则 C1 窗**只**用于计数判读（H1/H2/H3），C2 后必须再一窗做 §7 验收，两窗不得拼同比。

## 9. 不做（范围边界）

- 不改 `PoseGate` 接受条件、拒绝原因枚举、watermark 语义；不改位置数值与 `history` 写入内容；不改离场门判据与 `reason`/`cause` 闭集。
- 不修 `:491` 的静默丢弃本身（本票只让它**可观测**；修不修按 §2 判读结果另票）。
- 不区分 `ResetRemotePoseSpatialState` 的 5 个触发者（需改签名与 Rooms 调用点，另票）。
- 不碰 #92 的路线验证、`pin`/`seed` 等无关项；不并入其他票的结论。
- 不碰 Gitea、不启 EtG、不改主树。

## 10. 交付与报告

- 提交：① 本 PREREG（docs-only，`-- src` 0 B）② C1 计数（`refs #325`）③ C2 语义（`refs #325`）④ 离线门 + 受影响断言更新 ⑤ 既有测试债修复（tests-only，`e1c4aacf`，非本票引入；见 §6.6）。**只有整票验收（§7）全过后才允许关闭关键词。**
- 回执必带：R9 口径的 canonical 字节数（`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests | wc -c`）、`HEAD_src=`、两条机械 grep 的实测输出、离线门 `checked=/negativeControls=/drift=` 分母、清理范围。
- 报告格式：`L325 | <状态> | <patchHash8> | 需要:<签章/合并/原生> | epoch_ack:<n> | 阻塞:<一句>`；只与 sisyphus 通信。
