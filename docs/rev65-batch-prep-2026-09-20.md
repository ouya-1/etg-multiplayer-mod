# Rev 65 批次实施前设计包（2026-09-20）

> **本文件的性质**：只做**设计**与**离线可断言部分**的分割。**不含任何代码改动**，不 build、不 deploy、不启游戏、不跑 `tests/*.ps1`。
> **作用域**：台账 `docs/execution-todo-2026-09-19.md` 里 6 项被"要不要升 `Revision` 64→65"卡住的条目。
> **行号纪律**：本文所有行号都是 2026-09-20 在本工作区**自行复核**的结果；与台账/附录 D 不一致处一律**以代码为准**，并在 §0.2 逐条标注。

> ## ⚠️ 裁定后状态（2026-09-20，协议所有者 `ProtocolOwnerRev65` 的所有权裁决，本文已按此更新）
>
> 1. **全批零升版**：`Revision` **保持 64**（复核 `src/EtgMultiplayerProtocol.cs:374` 仍为 64）。`P5-7` 按 Main 裁定**改走路线 B**（新增 `0x96/0x97` 加法型消息），因此 §4.2 的**路线 A 未采纳**；`EnvironmentShrine=7` / `EnvironmentShrineRequest=7` / `EnvironmentShrineOutcome=6` **本批一律不落地**，`EtgMultiplayerEnvironment.cs` 的 status 白名单与 `IsCompletePacket` 的 `0x7D` case **一行都不要改**（改了就是死代码，且会引诱后人以为共享枚举空间已扩而要求升版）。
> 2. **模块归属已分配**（§7.0 有终表）：`0x94/0x95` → **StatsMeters**；`0x96/0x97` → **Shrines**；`0x98/0x99/0x9A` → **Shrines**（**不再建 `EtgMultiplayerHeartStorageWire.cs`**）；`0x9B/0x9C/0x9D` → **TeleportDoor**（`ChestCarryWire.cs`）；`0x9E/0x9F` → **CompanionsLocalRebuild**（run 作用域）；`0xA0/0xA1` 门锁 → **TeleportDoor**。
> 3. **本文件（`Rev65BatchPrep`）的职责收窄为「核对 + 离线断言文档」**：§1–§6 的**规格**仍是本批权威（三家实现者的口径与本文一致的地方已在 §7.1 逐条核对过），但 `*Wire.cs` **不在本文交付范围**——它们分别由上面三家拥有，本文**不得**新建这些文件（否则同名 const / 同文件双写）。
> 4. §2/§3 已有实现落地并**经本文逐条核对**（`src/EtgMultiplayerMeterWire.cs`、`src/EtgMultiplayerStatsWire.cs`）；核对结论与**未接线风险**见 §7.1。

---

## 0. 读法与判定口径

### 0.1 「要不要升版」的三条判据（本文对每一项都用它）

**升版=是（任一成立）**

| 编号 | 判据 | 依据（代码） |
|---|---|---|
| **J1** | 改动落在**既有报文的既有字节**上（布局或语义原地变更）⇒ 旧端会**错位解码** | 版本注释反复写"布局一变就随协议号走"，如 `src/EtgMultiplayerProtocol.cs:213-238` |
| **J2** | 扩展的是**共享枚举空间**（同一字节的合法值集合本身就是包的含义） | 项目自己的定论：`src/EtgMultiplayerProtocol.cs:113-117`（Rev 38 加环境 flip 状态时升版，*"The status space is part of the environment packet's meaning"*） |
| **J3** | 新状态被**判定**消费（不是表现层）；"对端静默不收"会让权威状态分歧且无人察觉 | 各 `IsCompletePacket` case + `IsWorldPayload` 白名单构成的双闸（见下） |

**升版=否（需同时满足 N1 + N2）**

| 编号 | 条件 | 依据（代码） |
|---|---|---|
| **N1** | 新消息**加法型、自包含、定长**；旧端在 `default: return false` 里**静默丢弃**（不报错、不错读） | `src/EtgMultiplayerMod.cs:4441-4442`（`IsCompletePacket` 的 `default`）；`src/EtgMultiplayerWorld.cs:326`（白名单外的内层类型整包丢） |
| **N2** | 有**同版追加**先例，且写出"旧端不认识就静默丢"的论证 | `src/EtgMultiplayerProtocol.cs:244-260`（0x8E/0x8F、0x90/0x91、0x92/0x93 三组）；矿车 0x8C/0x8D 同例 |

**另有一条"不升版加宽"先例（本批次要用两次）**：控制包**尾部 +4 字节**，读侧按长度容忍。
组包 `src/EtgMultiplayerIdentity.cs:205-207`（`new byte[PacketSize + 4]`，尾字段在 `[24..27]`），读侧 `src/EtgMultiplayerSession.cs:551`（`if (data.Length >= PacketSize + 4)`）；`IsCompletePacket` 对这族控制包判的是 `data.Length >= PacketSize`（`src/EtgMultiplayerMod.cs:4211-4222`），所以加尾**不破**。

**一个必须写清的前提（它决定"升版"的真实代价）**：`Revision` 不等的对端**根本进不来**——
- 握手：`src/EtgMultiplayerIdentity.cs:341`（`packet[6] != ProtocolRevision` 直接 return，**不分配槽位**）；
- Steam 大厅元数据也带 Revision/Recovery：`src/EtgMultiplayerSteamBridge.cs:246-247,311,333`。

⇒ 所以"升版"的代价**不是**"打破新旧混跑"（本来就混不了），而是：① 四端 DLL 必须同批替换；② 附 D.5 的五条同步项（协议注释、镜像常量、握手 meta/内容哈希、`build_and_run.ps1` 产物哈希回填、四开 runner 重跑）要重做一遍。
⇒ 反过来，"不升版"的收益也**不是**混跑，而是：**不必重跑升版清单**，且旧 DLL 仍能进来（只是该功能对它无效）。这就是本文件把每一项拆成"路线 A（升版）/ 路线 B（加法型不升版）"的原因。

### 0.2 与台账/附录 D 不一致，**以代码为准**的 8 处

| # | 台账/附录 D 的说法 | 代码现状 | 影响 |
|---|---|---|---|
| 1 | 附 D.2：`StatType` "实测 **32** 个成员" | **31** 项，索引 0..30（`decompiled/PlayerStats.cs:7-40`） | 19 项属性的索引集合必须按 0..30 写死（见 §3.2） |
| 2 | 附 D.7：`ShrineBenefit` "**11** 种效果里 **10** 种落在交互者本人" | `BenefitType` **12** 项（`decompiled/ShrineBenefit.cs:9-22`），`ApplyBenefit` 12 个 case；**11** 个只作用于交互者，1 个（`SPAWN_CHEST` `:135-155`）生成世界物件 | 神龛的效果权威面比台账估计的更小（只有 1/12 需要主机权威） |
| 3 | 附 D.4：`packedState` 打包 `quality\|glitch\|rainbow\|locked`（4 项） | `CachedChestData` 有 **5** 个字段，`Serialize()` 也出 5 段（`decompiled/CachedChestData.cs:7-13,69-72`） | **必须带上 `m_synergy`**，否则 Synergy 宝箱在重放端回落成普通箱 |
| 4 | 附 D.1：`RecoveryFormat = 5` "`WireProtocol` 同处" | 在 `src/EtgMultiplayerRecoveryState.cs:35` | 只是位置错，值正确 |
| 5 | 附 F.26 / 台账 §1560：玩家 6 meter "属线格式变更，必须并入附 D.8 批次" | `WriteVitalsCore` **现成有一个专门写 0 的空洞** `packet[offset+3]`（`src/EtgMultiplayerVitals.cs:372-375`），与 Curse 用掉 `offset+2` 的论证**逐字相同**（`:70-75`） | **本项不需要升版**，也不需要并入批次（见 §2） |
| 6 | 台账 `P5-11` 引 `src/EtgMultiplayerWorldLoot.cs:306-307,842-852` | 现为 `:315-316`（Harmony 挂点）与 `:857-865`（`WorldHeartStoragePrefix` 函数体） | 行号已漂移，本文用新号 |
| 7 | 台账 `P5-25` 引 `src/EtgMultiplayerEnemyStatus.cs:17-35,97,373,486` | 现常量/记录在 `:24-39`（0x8B、8 字节记录、`StatusIdentifiers`） | 同上 |
| 8 | 台账 `P5-6` 说"线格式空洞只剩 `offset+3` 一个字节" | **正确**，但那一字节足以承载 `P5-25②` | 两项抢同一个洞 ⇒ 必须先定序（本文裁定：洞给 `P5-25②`，`P5-6` 走新消息，理由见 §2.2/§3.2） |

### 0.3 可复用的离线设施（本文"可先做部分"全部落在这三样上）

| 设施 | 位置（已复核） | 用途 |
|---|---|---|
| **Unity-free 规则层** | `src/EtgMultiplayerGoopWire.cs`（`UnityEngine`/`Mathf` **零引用**），由 `tests/test_r4_contracts.ps1:58-61,92-95` 用 `csc -langversion:5` 单独编译并跑断言 | 新协议的 **Build/Validate/Read + 规则表** 放这里，产品与离线断言**共用同一份字节** |
| **`*ForTest` 反射入口** | `VitalsReportForTest`（`src/EtgMultiplayerVitals.cs:319`）、`JammedAssignPacketForTest`（`src/EtgMultiplayerJammed.cs:1117`）、`MagnificenceDowngradeChanceForTest`（`src/EtgMultiplayerMagnificence.cs:671`） | 运行时侧的可断言缝，产品行为零改动 |
| **作用域注册表漂移门** | `tests/test_r2_contracts.ps1:96-126`（遍历 0..255 调 `IsWorldPayload`/`ScopeOf`） | 新消息一旦漏进白名单/注册表，**这道门会红**（不用人肉记） |

---

## 1. `V-1②` 内核丢弃计数器（每连接累计发送数）

### 1.1 目标行为与清单验收

- **目标**：给"内核丢弃"一个诚实可读的数字——**对端自报"我到目前为止发了多少个数据报"，本端比对自己解出来的数量**，差值即"线上丢掉的"（不区分内核、网络还是解析前丢弃）。
- **清单验收（台账 §1806 遗留②，原文压缩）**：用户态在 Windows 拿不到 UDP 内核丢包计数 ⇒ 可行口径是"对端自报发送数 vs 本端解码数"，但需要线上带**每连接的累计发送计数**（心跳/遥测里各 4 字节）⇒ 属线格式变更。

### 1.2 线格式变更清单

| 消息 | 新增字段 | 类型 | 偏移 | 长度 | 总长变化 | 方向 | 需升版？ |
|---|---|---|---|---|---|---|---|
| `MsgHeartbeat` **0x02**（控制域、裸包） | `datagramsSent`（累计发送数） | u32 | `[24..27]` | 4 | 24 → **28**（`PacketSize = 24`，`src/EtgMultiplayerMod.cs:71`） | **双向**（每端各报自己的） | **否** |

**为什么是否**：N1+N2 都满足，且 J1/J2/J3 都不成立——
- 新增 4 字节落在**尾部**，不覆盖任何既有字节（`BuildPacket` 只写 `[0..23]`，`:4677-4692`）⇒ J1 否；
- 心跳不携带枚举空间 ⇒ J2 否；
- 这一位只喂诊断，不参与任何判定，静默不收只是"少一个数字" ⇒ J3 否；
- `IsCompletePacket` 对心跳判 `data.Length >= PacketSize`（`:4211-4222`）⇒ **旧端的 28 字节心跳照样通过**；旧端只读 `[0..23]`，**从不看尾部**；
- 同例先例：`MsgIdentity` 的 4 字节 origin binding 尾部（组包 `src/EtgMultiplayerIdentity.cs:205-207`，读侧 `src/EtgMultiplayerSession.cs:551`）。

⚠️ **不得**改 `MsgIdentity`（尾部已用掉，同处 `:551-557`）；⚠️ **不得**给 `MsgPlayerState` 加尾（`IsCompletePacket` 对它是 `data.Length == PlayerStatePacketSize`，`:4210`，加长会被**整包拒掉**，位置同步全灭）。

### 1.3 代码落点（行号已复核）

| 文件 | 函数/位置 | 行号 | 要做什么 |
|---|---|---|---|
| `src/EtgMultiplayerMod.cs` | 心跳发送分支 | `:4543`（`type = MsgHeartbeat;`） | 改走新的 `BuildHeartbeatPacket()`（紧邻 `BuildPacket` `:4677`），只在这条路径加尾 |
| `src/EtgMultiplayerMod.cs` | `IsCompletePacket` 的 `case MsgHeartbeat` | `:4211-4222` | **保持** `data.Length >= PacketSize`（**禁止**收紧成 `==`） |
| `src/EtgMultiplayerMod.cs` | `SendTo` 里的 `packetsOut++` | `:4607` | 直接当作"本端累计发送数"来源（**无需新计数器**） |
| `src/EtgMultiplayerMod.cs` | `Peer` 类 | `:115` 起（现只有 `lastRx` `:139`） | 新增 `public uint peerDatagramsSent, peerDatagramsDecoded;` |
| `src/EtgMultiplayerMod.cs` | 收包循环的 `packetsIn++` | `:3889` | 旁边**按对端归属**累加解码数（当前 `packetsIn` 是全局量） |
| `src/EtgMultiplayerSession.cs` | 心跳接收分支 | `:538-542` | 读尾部（仅当 `data.Length >= PacketSize + 4`），按"取最大值"更新 `peerDatagramsSent` |
| `src/EtgMultiplayerMod.cs` | 诊断串 | `:5124`（`"rx=… tx=…"`） | 追加 `lost=N`（自报 − 解码，钳 0） |

### 1.4 原生依据

无原生类参与（纯 mod 计量）。唯一"原生"事实是 UDP 语义：Windows 用户态**读不到** `SO_RCVBUF` 溢出计数（台账 §1806 已定案）。可作旁证的既有读数：`pumpHardStop` / `pumpLeftoverPeak`（`src/EtgMultiplayerMod.cs:3351,3439`）与 `ReceiveBufferBytes`（`:957`）——`V-1` 归档里"贴顶 4MiB"那个数字就是它们打的。

### 1.5 可先做的部分（≈100%，本项**整件都不需要升版**）

**落地形态**：`BuildHeartbeatPacket()` 就是纯字节组装 ⇒ 直接进 `Peer` 记账；不需要 Unity-free 类，因为它 8 行就能写完。离线断言放在既有的 runtime smoke 里（先例 `tests/VitalsRuntimeTests.cs` 的 `RuntimeSmokeTests` 分部类，`Check(...)` 风格）。

**离线断言清单**（每条一句期望）
1. `BuildHeartbeatPacket(0, 7u)` 长度恰为 `PacketSize + 4`，且 `[24..27]` 小端 == 7。
2. `IsCompletePacket` 对长 `PacketSize + 4` 的心跳返回 `true`（加尾不被拒）。
3. `IsCompletePacket` 对长 `PacketSize` 的**旧格式**心跳仍返回 `true`（向后兼容）。
4. 旧格式心跳进入接收路径后，已记录的"对端已发"值**不变**（不被读成 0 而覆盖）。
5. 同一对端连收自报值 10 / 20 / 30 ⇒ 记录取 **30**（乱序/重复不倒退）。
6. 自报 30 / 本端解码 25 ⇒ 诊断串给 `lost=5`；自报 20 / 解码 25（对端重启）⇒ 给 `lost=0` 并**重置基线**，绝不出现负数。
7. `ScopeOf(0x02) == ScopeControl` 且 `IsWorldPayload(0x02) == false`（心跳不进世界信封，加尾不影响通道合法性）。

### 1.6 风险与回退

- **最坏情况**：把 `:4211-4222` 的 `>= PacketSize` 收紧成 `==` ⇒ 新旧心跳互相拒收、对端被判离线（`lastRx` 不刷新 ⇒ 广播跳过该 peer）。**明文禁止**。
- 次坏：错把尾部加在 `MsgPlayerState` ⇒ 位置同步整包被拒（`:4210`）。
- **feature gate**：不需要。开销 = 每心跳 4 字节（心跳 ~10Hz ⇒ 40 B/s/连接）。
- **若用户裁定不做**：清理面 = 1 个新函数 + `Peer` 2 个字段 + 1 条诊断串，**零协议面**；而且它不改任何既有字节，落地了也不会伤到别的路径 ⇒ 可以安全地先做。

---

## 2. `P5-25②` 玩家 6 种 meter（燃烧/中毒/诅咒/潜行/石化/愤怒）

### 2.1 目标行为与清单验收

- **目标**：让"别的玩家身上着火/中毒/顶着诅咒光环/石化/愤怒"在**自己的屏幕**上可见（表现层）；机制判定**保持现状**（落血走每槽位生命上报、Curse 走属性复制、潜行/石化/愤怒是使用者自身状态）。
- **清单验收（台账 §1560 + F.26 表，原文压缩）**：6 种 meter 的**机制后果**已由既有通道覆盖，缺的只是"他人视图的表现层"；台账把本项标为"**表现级，可选**"是**正确**的。
- **不在本项范围**：F.26 提到的"**冻结被击碎时跳过死亡效果必须四端一致**"归 `P5-25①`（已收口 F.71，残余归 `P3-2`）。

### 2.2 线格式变更清单

| 消息 | 新增字段 | 类型 | 偏移 | 长度 | 总长变化 | 方向 | 需升版？ |
|---|---|---|---|---|---|---|---|
| `MsgVitalsReport` **0x34**（世界信封 / floor） | `statusBits` | u8 | 核心记录 **`offset+3`** | 1 | **不变**（`VitalsRecordSize = 104`、`VitalsCoreSize = 56`） | client → host（既有上报） | **否** |
| `MsgVitalsSnapshot` **0x35**（世界信封 / floor） | 同上（每条记录的 `+3`） | u8 | 每条记录 `+3` | 1 | **不变** | host → all | **否** |

**位定义（建议，写 0 为保留）**：bit0 `fire`、bit1 `poison`、bit2 `curseAura`、bit3 `petrified`、bit4 `rage`、bit5..7 保留（**必须写 0**）。
**潜行不进这一位**：它**已经在线上**了——`FlagStealthed = 0x04`（`src/EtgMultiplayerMod.cs:110`，读自原生 `pc.IsStealthed`）。清单里的"潜行"一条**已经交付**，不要重复占位。

**为什么是否**：`WriteVitalsCore` **现在就显式写 `packet[offset+3] = 0`**（`src/EtgMultiplayerVitals.cs:372-375`，注释写"偏移 3 保持 0"），而 Curse 用掉 `offset+2` 时的论证（`:70-75`）逐字适用于 `offset+3`：*"不改变任何长度，旧包那一字节为 0 → 读作缺省语义"*。
- J1 否：那一位此前是**保留 0**，任何合法旧包都是 0，没有语义被改；
- J2 否：不涉及共享枚举；
- J3 否：纯表现层，静默不收只是"看不到火"。
- 读侧兼容：`ReadVitalsCore`（`:442-468`）现在**不读** `offset+3`；新增读取即"旧包读作 0"。
- ⚠️ **与附 F.26 相反**（它要求并入 D.8 批次）——**以代码为准**。

⚠️ **`offset+3` 是 56 字节核心里最后一个空洞**。它与 `P5-6` 互相抢位，本设计包的裁定：**洞给 `P5-25②`**（它是 1 个字节就够、且是表现层；`P5-6` 要 19 个 float，本来就装不进 1 字节）。

### 2.3 代码落点

| 文件 | 函数/位置 | 行号 | 要做什么 |
|---|---|---|---|
| `src/EtgMultiplayerVitals.cs` | `PlayerVitals` 类 | `:59-77` | 新增 `public byte statusBits;` |
| `src/EtgMultiplayerVitals.cs` | `WriteVitalsCore` | `:366-384`（尤其 `:374` 的 `= 0`） | 改成写 `statusBits & 0x1F`（保留位必须为 0） |
| `src/EtgMultiplayerVitals.cs` | `ReadVitalsCore` | `:442-468` | 读 `packet[offset+3] & 0x1F`（**先做合法性过滤**，与既有 `flags & ~1` 同一风格，`:459`） |
| `src/EtgMultiplayerVitals.cs` | 采集点（本机自己那一槽） | `:128-137` `NoteLocalStatRecalculation` 与 `:280-296` `TickPlayerVitals` | 采一次原生 meter（见 §2.4）写进 `localVitals.statusBits` |
| `src/EtgMultiplayerVitals.cs` | 主机权威表 | `:477-509`（`curseBySlot`/`AverageCurse` 那套） | 新增 `statusBySlot`（同形态，**不要**新建第二套聚合） |
| `src/EtgMultiplayerVitals.cs` | 广播 | `:557` `BroadcastPlayerVitals` | 快照自动带上（因为走同一份 `WriteVitalsRecord`） |
| 渲染端（新增） | 他人 avatar 的 VFX 挂点 | 待定（`PlayerController.PlayEffectOnActor` 同族） | **只加表现**，不跑 effect、不产生伤害/抗性（与 `EtgMultiplayerEnemyStatus` 同纪律，`src/EtgMultiplayerEnemyStatus.cs:19-21`） |

### 2.4 原生依据（机制、门禁、边界）

| 锚点 | 位置 | 说明 |
|---|---|---|
| `CurrentFireMeterValue` | `decompiled/PlayerController.cs:156` | 火烧累积；满则掉血（`:2167-2187`），清零点 `:3903,3981,4416` |
| `CurrentPoisonMeterValue` | `decompiled/PlayerController.cs:159` | 毒累积，衰减 `0.5/s`（`:196,2194`） |
| `CurrentCurseMeterValue` | `decompiled/PlayerController.cs:165` | 诅咒罐累积（`decompiled/CursePotController.cs:117-121`，满则 +1 Curse），衰减 `:2202-2206` |
| `IsOnFire` | `decompiled/PlayerController.cs:663` | 火焰状态的**布尔**口（VFX 也挂在这里：`m_onFireEffectData` `:675-686`） |
| `IsStealthed` / `SetIsStealthed` | `decompiled/GameActor.cs:170,278` | 潜行（**已上线**，`FlagStealthed`） |
| `IsFrozen` | `decompiled/GameActor.cs:182` | 通用冻结（与石化**不同**：石化走下面的 `CurrentStoneGunTimer`） |
| **`CurrentStoneGunTimer`（= 石化，已确认）** | `decompiled/PlayerController.cs:174` | 石化的原生计时器。门禁：`:828`（`m_CanAttack` 要求 `CurrentStoneGunTimer <= 0f`）、`:1604`（开火被挡）；递减与**石化染色** `:2207-2210`（`CurrentStoneGunTimer > 0f` ⇒ 递减 + `new Color(0.4f,0.4f,0.33f, Clamp01(t/0.25f))`） |
| 石化的三个来源 | `decompiled/MeduziStoneEyesBehavior.cs:91`（Meduzi 石化眼）、`decompiled/FloorShockwaveChallengeModifier.cs:109`（Challenge 修饰符）、`decompiled/DraGunBoulderController.cs:73` | 台账写的"Gorgun 波加 Challenge 修饰符"其实是 **Meduzi 石化眼 + `FloorShockwaveChallengeModifier`**；`grep -rli "petrif" decompiled/*.cs` 为 0 命中的原因就是字段名里没有 "petrif" |
| `RagePassiveItem` | `decompiled/RagePassiveItem.cs:6,8,14,48` | `Duration=3f`、`DamageMultiplier=2f`、私有 `m_isRaged`、`HandleRage()`；`flatColorOverride` 变红 + `OverheadVFX` |
| 玩家 UI 已有消费者 | `decompiled/GameUIReloadBarController.cs:222-243` | 原版自己就在读这三个 meter 画状态条 ⇒ 数值语义无需自造 |

✅ **原本的"石化锚点未定位"已解除**（2026-09-20 复核）：采集端就是 `PlayerController.CurrentStoneGunTimer > 0f`（`decompiled/PlayerController.cs:174,2207-2210`），染色也是原版自己做的（`new Color(0.4f,0.4f,0.33f,…)`）⇒ 表现层的颜色有原生参照，不需要自己调。`src/EtgMultiplayerMeterWire.cs` 的实现（bit3 = `Petrified`）正是按这个锚点写的。
另一个取源成本仍在：`RagePassiveItem.m_isRaged` 是**私有实例字段**，只在**使用者自己那台机器**的背包里存在 ⇒ 采集端必须能触到该实例（反射同族做法在 mod 里已有大量先例）；这是"取源"成本，不是协议成本。

### 2.5 可先做的部分（≈100%，石化锚点已解除）

**先做（不依赖任何裁定；石化锚点已于 2026-09-20 落实）**
1. `statusBits` 的**位定义常量 + 读写**（`WriteVitalsCore`/`ReadVitalsCore`），并把保留位写 0 的约束写进断言里。
2. 采集端：fire / poison / curseAura / petrified / rage **五位全可做**（锚点分别见 §2.4）＋ 潜行沿用既有 flag。
3. **Unity-free**：位打包/校验的常量已由 `src/EtgMultiplayerMeterWire.cs` 提供（`Fire/Poison/CurseAura/Petrified/Rage`、`KnownMask`、`ReservedMask = 0xE0`、`StatusOffsetInCore = 3`、`Mask()`/`Read()`），并**已被本文核对为与 §2.2 一致**（见 §7.1）⇒ 我这边不再新建任何文件。
4. 渲染端：四种 VFX + 石化的**石头色**（颜色参照原生 `new Color(0.4f,0.4f,0.33f,Clamp01(t/0.25f))`，`PlayerController.cs:2210`）。

**离线断言清单**
1. `VitalsReportForTest(slot, curse, …, statusBits: 0x01)` 组出的包在 `[8+3]`（记录偏移 3）恰为 `0x01`，且**总长与不带状态位时逐字节相同**（长度不变的可证性）。
2. 主机侧读该包后，权威表里该槽的 `statusBits == 0x01`，而**其余槽位与既有 Curse/生命读数字段一字不变**（回归：`offset+2` 仍被读成 Curse）。
3. 一个**旧格式**上报（记录偏移 3 == 0）被读成"无状态"，且**不产生任何拒绝计数增量**（向后兼容）。
4. 越界位（如 `0x80`）在写入前被掩成 0（线上永不出现非零保留位）；读侧同样的掩码生效。
5. 同一槽位连发 `0x00 → 0x02 → 0x00` ⇒ 权威表按序收敛为 `0x02 → 0x00`（变化即更新，不去重丢中间态）。
6. `MsgVitalsSnapshot`（0x35）里每条记录的偏移 3 与主机权威表逐槽一致（快照与上报同源，不存在第二份打包）。
7. 记录总长恒为 `8 + 104`；`IsCompletePacket` 对 `length == 8 + VitalsRecordSize` 返回 `true`（`src/EtgMultiplayerMod.cs:4226-4227` 未破）。
8. 采集端：`CurrentFireMeterValue > 0` ⇒ bit0 = 1；`== 0` 且状态清零后 ⇒ bit0 = 0（**边界：恰好归零那一帧**）。
9. 位与潜行 flag 并存时不互相写坏：同时 fire + 潜行 ⇒ `statusBits == 0x01` 且 `PLAYER_STATE[6] & 0x04 != 0`。
10. 石化采集：`CurrentStoneGunTimer > 0f` ⇒ bit3 = 1；归零那一帧 ⇒ bit3 = 0（同 fire 的边界纪律）。

### 2.6 风险与回退

- **最坏情况**：把"meter ≥ 某阈值"当**判定**用（例如"被石化者能否被抓/判定死亡"）⇒ 立刻从 J3 否变成 J3 是，本项要回到机制层重评（F.26 已点名这条风险）。**本设计明确限定为表现层**。
- 次坏：把 `offset+3` 的保留位写非 0 ⇒ 未来别的项无法安全复用；写侧掩码是硬要求。
- **feature gate**：不需要（收不到就是"看不到火"）。
- **若用户裁定不做**：清理面 = `PlayerVitals` 1 个字段 + 写/读各 1 行 + 采集点 1 段 + 渲染端（可整体不写）。**零协议面**，且 `offset+3` 可保留给未来。
- **若与 `P5-6` 抢位**：按 §2.2 的裁定，洞归本项；`P5-6` 另开新消息（见 §3）。

---

## 3. `P5-6` 全 20 项属性同步

### 3.1 目标行为与清单验收

- **目标**：把**另外 19 项**（移速/射速/精准度/换弹/穿透/弹药上限…）的**终值**从各自的机器送上主机侧的每槽位表，供将来任何"跨玩家属性聚合"与诊断对账使用。
- **清单验收（台账 §1054 表 + §1659，原文压缩）**：20 项属性的完整语义表（含 3 处反向/取整陷阱）已在清单里；`MsgVitalsReport` 的核心区**已承载 Curse**（P5-1）且 `PlayerStats` 重生算已在各端本地生效（P5-4）。
- **⚠️ 现状诚实说明（本文档新增的核查结论）**：当前 mod 内**没有任何消费者**需要别人的属性——`grep -rn "Coolness" src/*.cs` **零命中**（台账 §712 也记了同一事实），Mimic 均值走的是 **Curse**（`AverageCurse`，`src/EtgMultiplayerVitals.cs:494-509`）。所以本项是**先把通道建起来**，验收应落在"通道 + 离线对账"，**不要**为了证明有用而顺手新增聚合（那是别项的范围）。

### 3.2 线格式变更清单

**路线 A（推荐）：新增加法型消息（不升版）**

| 消息 | 字段 | 类型 | 偏移 | 长度 | 总长 | 方向 | 需升版？ |
|---|---|---|---|---|---|---|---|
| `MsgPlayerStats` **0x94** | `magic` | u32 | `[0..3]` | 4 | **103** | client → host（floor 作用域） | **否** |
| | `type = 0x94` | u8 | `[4]` | 1 | | | |
| | `slot` | u8 | `[5]` | 1 | | | |
| | `count` | u8 | `[6]`（恒 **19**） | 1 | | | |
| | `ProtocolRevision` | u8 | `[7]` | 1 | | | |
| | 19 × `{ statIndex u8, value f32 }` | u8 + f32 | `[8+5i .. 12+5i]` | 95 | | | |

`count=19` ⇒ 记录 95 字节，含表头共 **103 字节**（远低于 `DatagramBudget = 1200`，`src/EtgMultiplayerProtocol.cs:262-264`）。
**不升版理由**：N1+N2 满足（新类型、自包含定长、旧端 `default: return false` 静默丢）⇒ J1/J2/J3 全否。**先例**：0x8E/0x8F、0x90/0x91、0x92/0x93（同版追加论证在 `src/EtgMultiplayerProtocol.cs:244-260`），矿车 0x8C/0x8D 同例；**不与 0x8C/0x8D/0x8E/0x8F 冲突**（它们在 0x8C–0x8F，本项取 **0x94**）。
**可选**：`MsgPlayerStatsSnapshot` **0x95**（host → all，换层后对账）。

> **✅ 落地与核对（2026-09-20）**：`src/EtgMultiplayerStatsWire.cs` 已由 **StatsMeters** 建成，**与上表逐项一致**——`MsgPlayerStats = 0x94`（`:35`）、`StatIndexCount = 19`（`:38`）、`RecordSize = 95`（`:39`）、`HeaderSize = 8`（`:40`）、`PacketSize = 103`（`:41`）、`CountValue = 19`（`:42`）、快照 `MsgPlayerStatsSnapshot = 0x95`（`:36`）且 `SnapshotHeaderSize = 12` / `SnapshotRecordSize = 99` / `MaxSnapshotRecords = 4`（`:44-47`）。19 个索引**顺序与集合与本文 §3.2 完全相同**（`:53-73`），Curse(14) 不在其中（`:53`）。它额外加了一条本文没有的**值域护栏** `MaxAbsValue = 1e6f`（`:50`，1e3 量级留四个数量级）⇒ 应并入下面断言 8 的口径。
> ⚠️ **未接线风险（截至本次核对）**：`grep -rn "StatsWire" src/*.cs` 在**这两个文件之外零命中** ⇒ 0x94/0x95 尚未进 `IsCompletePacket` / `IsWorldPayload` / 上行路由，**当前是惰性的**（模块存在但包会被 `default: return false` 与白名单双双丢掉）。`ProtocolOwnerRev65` 已认领 Mod/World 的接线 ⇒ 我的职责是核对那 3 处是否落地（`Runtime` 断链清单见 §7.1）。

**`statIndex` 取值（**按 `decompiled/PlayerStats.cs:7-40` 实测，31 个成员，索引 0..30**）**

| 清单名 | `StatType` | 索引 |
|---|---|---|
| 移动速度 | MovementSpeed | 0 |
| 射速 | RateOfFire | 1 |
| 精准度 ⚠️反向 | Accuracy | 2 |
| 生命 | Health | 3 |
| Coolness | Coolness | 4 |
| 伤害 | Damage | 5 |
| 弹速 | ProjectileSpeed | 6 |
| 额外主动道具容量 | AdditionalItemCapacity | 8 |
| 弹药上限倍率 ⚠️四舍五入 | AmmoCapacityMultiplier | 9 |
| 换弹速度 ⚠️反向 | ReloadSpeed | 10 |
| 穿透 ⚠️向下取整 | AdditionalShotPiercing | 11 |
| 击退倍率 | KnockbackMultiplier | 12 |
| Curse（**已在 vitals 承载，不发**） | Curse | 14 |
| 弹丸尺寸 | PlayerBulletScale | 15 |
| 弹匣容量 | AdditionalClipCapacityMultiplier | 16 |
| 弹跳次数 | AdditionalShotBounces | 17 |
| 每层空响弹 | AdditionalBlanksPerFloor | 18 |
| 翻滚伤害 | DodgeRollDamage | 21 |
| 对 Boss 伤害 | DamageToBosses | 22 |
| 翻滚速度倍率 | DodgeRollSpeedMultiplier | 28 |

⇒ 实际发送的 **19 个索引**：`{0,1,2,3,4,5,6,8,9,10,11,12,15,16,17,18,21,22,28}`（最大 28 < 31 ✓，去掉 Curse=14）。
⚠️ 与附 D.2 的两点差异：① 它写"32 个成员"（实为 **31**）；② 它给的 97 字节口径没有把 `[0..3]` magic 与 `[7]` revision 算进去（本设计按 mod 既有包式给 **103**）。
**传输口径**：发**重算后的终值**（`PlayerStats.StatValues[i]`，经 `GetStatValue`，`decompiled/PlayerStats.cs:63,145-148`），**不传修饰符分解**——理由同附 D.2：反向语义（Accuracy/ReloadSpeed 越高越差）、取整（Piercing 向下、AmmoCapacity 四舍五入）**只在消费者侧解释**。
**触发频率**：只在 `StatRecalcPostfix`（`src/EtgMultiplayerVitals.cs:119-123`，即原生 `PlayerStats.RecalculateStats` 的 postfix，`:108-111`）触发时发 ⇒ 事件稀疏，**不需要周期心跳**；丢一帧由下一次重算兜底（与 D.2 一致）。

### 3.3 代码落点

| 文件 | 函数/位置 | 行号 | 要做什么 |
|---|---|---|---|
| `src/EtgMultiplayerVitals.cs` | `StatRecalcPostfix` / `NoteLocalStatRecalculation` | `:119-123` / `:128-137` | 触发点（已有）：在"清掉采样计时器"旁边发一条 `MsgPlayerStats` |
| `src/EtgMultiplayerVitals.cs` | 采集 | 新增 `CollectLocalStatValues()` | 读 `PrimaryPlayer.stats.GetStatValue((StatType)idx)`（19 个索引的表驱动） |
| `src/EtgMultiplayerStatsWire.cs`（**StatsMeters 拥有，已存在**） | 静态类 `StatsWire` | `:35-47,53-73` | **Unity-free**：`Build` / `Validate` / `Read` + 19 索引表（与 `src/EtgMultiplayerGoopWire.cs` 同例）——**本文不再新建此文件** |
| `src/EtgMultiplayerMod.cs` | `IsCompletePacket` | `:4441`（`default: return false` 之前） | 新增 `case StatsWire.MsgPlayerStats: return StatsWire.ValidateShape(data, ProtocolRevision);`（照 `GoopWire`／`ProjectileDescriptorWire` 的既有分工，不要手抄长度常量） |
| `src/EtgMultiplayerWorld.cs` | `IsWorldPayload` | `:225-316` | 追加 `\|\| type == StatsWire.MsgPlayerStats`（**漏这行 = 整包静默失踪**，同文件 `:296-302` 就是这个坑的现场记录） |
| `src/EtgMultiplayerWorld.cs` | 主机上行路由 `HandleClientWorldPacket`（`:511`；`else if` 链在 `:529+`） | `:511` / `:529` | 加 `else if (packet[4] == StatsWire.MsgPlayerStats) AcceptPlayerStats(connection.assignedSlot, packet);` |
| `src/EtgMultiplayerMod.cs` | 客户端下行 dispatch `HandleWorldPacket` | `:4027`（函数起；`else if` 链在 `:4150+`） | 仅当做 0x95 快照时才需要 |
| 作用域 | 无需改 `RunScopedTypes` | `src/EtgMultiplayerProtocol.cs:290-355` | 未列出的类型默认 `ScopeFloor`（`:349-356`）⇒ 正好是本项要的 |

### 3.4 原生依据

| 锚点 | 位置 | 说明 |
|---|---|---|
| `enum StatType` | `decompiled/PlayerStats.cs:7-40` | **31** 项，索引 0..30；线上 `statIndex` **原样**用它 |
| `StatValues`（终值） | `decompiled/PlayerStats.cs:63` | `protected List<float>`；`GetStatValue` `:145-148` |
| `BaseStatValues` | `decompiled/PlayerStats.cs:55` | `GetBaseStatValue` `:136-139`；`GetStatModifier = StatValues/BaseStatValues` `:151-160`（**别用它传输**，除零与语义都不稳） |
| `RecalculateStats` | `decompiled/PlayerStats.cs:272-280`、`RecalculateStatsInternal` `:323` | 离散重算点；**只观测、不主动调用**（mod 的既有纪律，`src/EtgMultiplayerVitals.cs:104-107`） |
| 跨玩家聚合的现成消费者 | `decompiled/PlayerStats.cs:76-118` | `GetTotalCurse`/`GetTotalCoolness`/`GetTotalEnemyProjectileSpeedMultiplier` 都是**本进程两位玩家求和** ⇒ 4P 拓扑下只等于本机玩家（这正是需要上线的原因） |
| 暴击与 Coolness | `decompiled/Gun.cs:2881-2887`（及 `:3051,3152`） | `crit = Random.value < CriticalChance + GetTotalCoolness()/100`；潜行时 `num = 10f` ⇒ 将来若用 Coolness 做聚合，判据按台账 §712 |

### 3.5 可先做的部分（≈70%；Wire 层已由 StatsMeters 落地）

**先做**（**通道 + 离线对账**，不含任何消费者）：
1. ✅ `src/EtgMultiplayerStatsWire.cs`（Unity-free）：19 索引表 + `Build`/`Validate`/`Read` —— **已存在并经核对**（§3.2 的框）。
2. ⬜ `*ForTest` 入口：`StatsReportForTest(int slot, float[] values)`（同 `VitalsReportForTest` 形态，`src/EtgMultiplayerVitals.cs:319`），返回"客户端下一次会发出去的那串字节"。
3. ⬜ 主机侧每槽位表（同 `curseBySlot` 形态，`:477-489`）+ 诊断串（同 `DescribeCurseAuthority`，`:511-525`）。
4. ⬜ 三处接线（`IsCompletePacket` case + `IsWorldPayload` 一行 + 上行路由）——**它们本身就是让离线漂移门转绿的最小改动**；**当前尚未落地**（§3.2 的未接线警告）。

**离线断言清单**
1. `Build` 出的包长度恒为 103；`count == 19`；`[7] == ProtocolRevision`。
2. `Validate` 对 `count != 19`、长度不为 103、revision 不等的包一律返回 false。
3. 19 个 `statIndex` 恰为 `{0,1,2,3,4,5,6,8,9,10,11,12,15,16,17,18,21,22,28}`（顺序固定、集合相等）——**这条防的是枚举漂移**。
4. Curse（索引 14）**不出现在**载荷里（它的权威仍在 vitals `offset+2`）。
5. 逐值往返：写入 `[0,1,2,3,4,5,6,8,9,10,11,12,15,16,17,18,21,22,28]` 各自的特征值（含负数、0、1.0、7.0）后 `Read` 逐项**位等价**（f32 小端）。
6. `IsWorldPayload(0x94)` 为真，`ScopeOf(0x94) == ScopeFloor` ⇒ 作用域漂移门（`tests/test_r2_contracts.ps1:96-126`）无新增漂移。
7. 一条 `MsgPlayerStats` 被主机接受后，该槽位表**只更新自己那一槽**，其余槽一位不动（回归：Curse 表不受影响）。
8. 非法值（NaN / Inf）在**写侧**被拒或钳制，不得进入载荷（同 `ReadVitalsCore` 的有限性纪律，`src/EtgMultiplayerVitals.cs:459-466`）。
9. 触发频率：一次 `RecalculateStats` ⇒ 恰好一条上报（计数 +1，不叠加、不周期发）。

### 3.6 风险与回退

- **最坏情况**：`IsWorldPayload` 漏行 ⇒ 包**静默失踪**、计数器还留在原地（`src/EtgMultiplayerWorld.cs:296-302` 记录了同一个坑；`tests/test_r2_contracts.ps1` 的漂移门只能查 run/floor 一致性，**查不出"该在没在"**）⇒ 这两处接线必须同一次提交。
- 次坏：将来有人拿这 19 个值做**判定**（J3）⇒ 那时它就必须升版（到时再评估，不要在此时预支）。
- **feature gate**：不需要（无消费者 ⇒ 收不到没有任何行为差异）。
- **若用户裁定不做**：清理面 = 1 个新文件 + 1 个 case + 1 行白名单 + 1 个 `*ForTest`；`Revision` 与 `RecoveryFormat` **都不动**。

---

## 4. `P5-7` 神龛事务框架 / `P5-8` 神龛 14 种 / `P5-9` 跨层跨局持久状态

### 4.1 目标行为与清单验收

- **P5-7 目标**：神龛的"已用/消耗/给予"变成**一次主机提交**（谁用、消耗什么、给什么、概率判定），各端按同一决定重放"用掉"。
- **P5-8 目标**：14 张效果表逐条对上（Ammo/Blood/Cleanse/Dice/Y.V./Peace/Junk/Companion/Glass/Hero/Blank/Challenge/Fallen Angel/Alt Gun），每个神龛至少一条"消耗正确 + 效果正确 + 跨端一致"的断言。
- **P5-9 目标**：`Beholster` 上交计数、各神龛使用次数、`Cleanse` 房产标记、`Hero` 的"杀过 Past"能**跨层/跨局**留住。
- **清单验收（台账 §1091/1104/1134，原文压缩）**：`grep -rn "ShrineController\|ShrineBenefit\|ShrineCost" src/*.cs` **零命中**（2026-09-20 复核仍为 0）；反编译里 7 个神龛类齐全；成本须**对各玩家独立**结算。
- **现状真问题（决定本项值不值得做）**：神龛的"已用"**只活在每端自己的对象实例**里（`m_useCount`，见 §4.4），四端各用一次 ⇒ **一次性神龛最多被用 4 次**。

### 4.2 线格式变更清单

> **🔴 路线 A 未采纳（2026-09-20 裁定）**：`P5-7` 按 Main 的裁定改走**路线 B**，`Revision` **保持 64**。因此下表（路线 A）**只作为"为什么当初会要求升版"的记录**保留；`EnvironmentShrine=7` / `EnvironmentShrineRequest=7` / `EnvironmentShrineOutcome=6` **本批一律不落地**，`EtgMultiplayerEnvironment.cs` 的 status 白名单（`:721-722`）与 `IsCompletePacket` 的 `0x7D` case **一行都不要改**——改了就是死代码，而且会引诱后人以为共享枚举空间已扩、进而要求升版。§4.3/§4.5 里所有"路线 A"行同样**作废**。

**~~路线 A（升版，未采纳）~~：扩展既有环境事务的 status 空间**

| 消息 | 新增字段 | 类型 | 偏移 | 长度 | 总长 | 方向 | 需升版？ |
|---|---|---|---|---|---|---|---|
| `MsgEnvironmentState` **0x7D**（既有，40 字节） | `packet[24] = EnvironmentShrineRequest = **7**`（新操作码） | u8 | `[24]` | 1 | **不变**（40） | client → host | ~~是~~ |
| | `packet[25] = EnvironmentShrine = **7**`（新对象类） | u8 | `[25]` | 1 | | | |
| | `packet[26]` = 请求者槽位（复用既有保留字节） | u8 | `[26]` | 1 | | | |
| | `packet[27]` = 决策请求（0 = 只登记"已用"，1 = 同时请求收益重放） | u8 | `[27]` | 1 | | | |
| `MsgEnvironmentAck` **0x85**（既有） | 复用（`status ∈ {Applied, Terminal, Unknown, Busy}`） | — | — | — | 不变 | host → client | 否（复用） |

**为什么当时判"是"**：这一位是**共享枚举空间**（`packet[24]` 的合法值集合就是包的含义），项目自己已有定论并**为此升过版**——`src/EtgMultiplayerProtocol.cs:113-117`（Rev **38** 加环境 flip 状态）：*"The status space is part of the environment packet's meaning, which is why this slice carries its own protocol revision"* ⇒ 命中 **J2**。
**技术上的实话**：不升版也**不会错读**（旧端的 status 白名单是 `!= Damaged && != FlipRequest && != TrapRequest → return`，`src/EtgMultiplayerEnvironment.cs:721-722`，会把 7 静默丢掉，退回"今天的行为"）。所以"是"是**约定一致性**的要求，不是错读风险的要求——这条判断正是裁定改走路线的依据。

**✅ 路线 B（已采纳，全批零升版）：独立加法型消息**

| 消息 | 字段 | 类型 | 偏移 | 长度 | 总长 | 方向 | 需升版？ |
|---|---|---|---|---|---|---|---|
| `MsgShrineUse` **0x96** | `magic` u32 / `type` u8 / `slot` u8 / `flags` u8 / `ProtocolRevision` u8 | — | `[0..7]` | 8 | **28** | client → host | **否**（N1+N2） |
| | `shrineId` u32 | u32 | `[8..11]` | 4 | | | |
| | `txn` u32 | u32 | `[12..15]` | 4 | | | |
| | `x, y` f32 | f32×2 | `[16..23]` | 8 | | | |
| | 决策请求位 + 保留（u32，保留必须 0） | u32 | `[24..27]` | 4 | | | |
| `MsgShrineState` **0x97** | `shrineId` u32 / `state` u8 / `txn` u32 / `slot` u8 | — | `[8..17]` | 10 | **18** | host → all | **否** |

路线 B 的代价：多一对消息 + 一套自己的重试/ACK（路线 A 本可白拿既有事务/ACK 机器，`src/EtgMultiplayerEnvironment.cs:1223-1240` 的 `DispatchEnvironmentRequest` 族）——这个代价**已被接受**，换来的是全批零升版。**`0x96/0x97` 归 Shrines**（§7.0）；实现口径以他们的 `*Wire.cs` 为准，本文的字段清单是**核对基准**。

**`P5-9` 不用 `Revision`，用 `RecoveryFormat`**：

| 载体 | 变更 | 需升 `Revision`？ | 需升 `RecoveryFormat`？ |
|---|---|---|---|
| Host checkpoint 的**不透明 blob**（`MsgCheckpoint` 0x0E 分块传输，`src/EtgMultiplayerCheckpointTransfer.cs:11-15,72-86`） | `CheckpointNativeContext`（`src/EtgMultiplayerHostCheckpointState.cs:31-40`）新增"神龛元状态"块（参考 `shop` 的捕获/写/读三段：`:274`、`:287-319`、`:321-344`） | **否**（blob 不从线格式层判布局；`IsCompleteCheckpointPacket` 只判表头与分块，`:72-86`） | **是：5 → 6**（`src/EtgMultiplayerRecoveryState.cs:35`） |

### 4.3 代码落点

**P5-7（框架）** —— ⚠️ 下表凡标"路线 A"的行**均已作废**（裁定改走路线 B；见 §4.2）。

| 文件 | 函数/位置 | 行号 | 要做什么 |
|---|---|---|---|
| `src/EtgMultiplayerEnvironment.cs` | 操作码/对象类常量 | `:17-37`（`EnvironmentTrap=6` `:25`、`EnvironmentTrapRequest=6` `:37` 之后） | 路线 A：加 `EnvironmentShrine = 7`、`EnvironmentShrineRequest = 7` |
| `src/EtgMultiplayerEnvironment.cs` | 客户端上行路由 | `:969-980`（`ApplyEnvironmentFlipRequest`/`ApplyEnvironmentTrapRequest` 分派处） | 加 `EnvironmentShrineRequest` 分支 |
| `src/EtgMultiplayerEnvironment.cs` | 主机接受白名单 | `:721-722`（`status != Damaged && != FlipRequest && != TrapRequest → return`） | 加 `&& status != EnvironmentShrineRequest` |
| `src/EtgMultiplayerEnvironment.cs` | 请求组包 | `:1259-1291`（Trap/Flip 的组包同族） | 复制一份 `BuildEnvironmentShrineRequestPacket`（同 40 字节骨架） |
| `src/EtgMultiplayerEnvironment.cs` | 事务/ACK/重试 | `:1223-1240`（`DispatchEnvironmentRequest`）、`:1416-1420`（ACK 接受） | **直接复用**，不新建重试机 |
| `src/EtgMultiplayerEnvironment.cs` | 对象 id | `:524-540` `EnvironmentId(kind, component)` | 新 kind 天然是**新命名空间**（kind 参与哈希）⇒ 神龛 id 四端可确定重算 |
| 新文件 | 神龛钩子（Harmony） | 参考 `:310-316` 的挂法（`src/EtgMultiplayerWorldLoot.cs`） | `ShrineController.Interact` / `AdvancedShrineController.Interact` 的 prefix/postfix |
| 神龛规则层 | Unity-free | 新文件 `src/EtgMultiplayerShrineRules.cs` | 表驱动（见 P5-8） |

**P5-8（14 种）**：效果表与成本表**只放规则层**（Unity-free），每张表一行数据 + 一个"收益落在谁身上"的标记（见 §4.4 的 12 个 case 分类）。**只有 `SPAWN_CHEST` 需要主机权威**（它生成世界物件），其余 11 个 case 都只动交互者本人 ⇒ 主机只做**成本校验 + 消耗登记 + 概率判定（若有）**，收益由交互者本地原生路径执行。

**P5-9（持久状态）**

| 文件 | 函数/位置 | 行号 | 要做什么 |
|---|---|---|---|
| `src/EtgMultiplayerHostCheckpointState.cs` | `CheckpointNativeContext` | `:31-40` | 加 `ShrineMeta` 块（字段集见下） |
| 同 | `CaptureCheckpointNativeContext` | `:266-285` | 捕获（参考 `context.shop = …` `:274`） |
| 同 | `WriteCheckpointNativeContext` / `ReadCheckpointNativeContext` | `:287-319` / `:321-344` | 写/读 + `RequireRecovery` 校验（参考 `:304-306` 的 shop 校验风格） |
| `src/EtgMultiplayerRecoveryState.cs` | `RecoveryFormat` | `:27` | 5 → 6 |

**P5-9 要存的最小字段集**：① `Beholster` 上交计数（u8/u16）；② 每个神龛的**已用次数**（按神龛 id 的稀疏表，用 `shrineId → u8` 的键值对列表，参考 `RunData.AgdInjectionRunCounts` 的 `ushort 计数 + 数组` 写法，`:296-303`）；③ `Cleanse` 的"房产独有房间"标记（`FloorDescriptor` 里的房间 id 或房间基准坐标哈希）；④ `Hero` 的"杀过 Past"（**注意**：它是 `GungeonFlags`/`TrackedStats` 的元进度，本 mod 已有 `flags` 集合的存法，`CheckpointNativeContext.flags` `:39,310-318` ⇒ **优先复用它，不要新造**）。

### 4.4 原生依据（机制、门禁、边界）

| 锚点 | 位置 | 说明 |
|---|---|---|
| `ShrineController.m_useCount` | `decompiled/ShrineController.cs:36` | **尝试计数**（不是"已用"）：`Interact` 先自增并 `DeregisterInteractable`，拒绝/取消时再自减并 `RegisterInteractable`（`:195-203`、`:63-68`、`:191-192`） |
| `ShrineController.DoShrineEffect` | `decompiled/ShrineController.cs:57-146` | 效果：heal/armor/money/ammo/`takesCurrentGun`（`DestroyCurrentGun`）/statModifiers（`ownerlessStatModifiers.Add` + `RecalculateStats`）/`cleansesCurse`（把 Curse 归零） |
| `AdvancedShrineController` | `decompiled/AdvancedShrineController.cs:28,30,62,143-190` | `Costs`/`Benefits` 列表 + **它自己的** `m_useCount`；`GetRandomCost`/`GetRandomBenefit` 是**加权随机**（`ShrineCost.rngWeight`/`ShrineBenefit.rngWeight`）⇒ **随机点必须在主机**，否则各端抽到不同 cost/benefit |
| `ShrineCost.CostType` | `decompiled/ShrineCost.cs:8-20` | **10** 项：MONEY/HEALTH/ARMOR/BLANK/KEY/CURRENT_GUN/BEATEN_GAME/STATS/MONEY_PER_CURSE/SPECIFIC_ITEM；`CheckCost` `:37-94`、`ApplyCost` `:96-153` |
| `ShrineBenefit.BenefitType` | `decompiled/ShrineBenefit.cs:9-22` | **12** 项；`ApplyBenefit` case 行：`:51` MONEY、`:54` HEALTH、`:64` ARMOR、`:67` BLANK、`:70` KEY、`:73` AMMO_PERCENTAGE、`:112` STATS、`:125` CLEANSE_CURSE、`:135` **SPAWN_CHEST（唯一的"世界物件"分支）**、`:156` SPECIFIC_ITEM、`:159` COMPANION、`:181` BLOODTHIRST |
| 逐案归属（复核结论） | 同上 | 11/12 只作用于 `interactor` 本人；`SPAWN_CHEST` 用 `interactor.CurrentRoom.GetBestRewardLocation` 生成箱子 + `RegisterChestOnMinimap`（`:137-153`） |
| 元进度写入点（P5-9/P5-8 交叉） | `decompiled/ShrineBenefit.cs:161-170` | `RegisterStatChange(TIMES_COMPANION_SHRINED)`、`SetFlag(ITEMSPECIFIC_TURKEY)` ⇒ **每进程各自的元进度**；4P 下"用两次解锁 Turkey"会**按端各算一次** ⇒ 这是 P5-8 必须明确的一条设计裁定（谁拥有该计数） |
| 既有同族存法 | `src/EtgMultiplayerHostCheckpointState.cs:274` | `BaseShopController.GetStaticShopDataForMidGameSave()` |
| 环境事务长什么样 | `src/EtgMultiplayerEnvironment.cs:1359-1373`、`:1668-1669`、`:1223-1240` | 40 字节定长 + `[24]` 操作码 + `[8..11]` id + `[12..15]` txn + `[16..23]` 坐标 + `[28..31]` 附加值 |
| `EnvironmentId` 的可重算性 | `src/EtgMultiplayerEnvironment.cs:524-540` | FNV-1a 盖 `kind + 房间基准 + 2×坐标` ⇒ 四端对同一个神龛算出同一个 id |

### 4.5 可先做的部分

**P5-7（路线 B 可 100% 先做；路线 A 的规则层可先做 ≈60%）**

1. **Unity-free 神龛规则层**（新 `src/EtgMultiplayerShrineRules.cs`）：14 个神龛的 `costType/收益类型/是否需要主机权威/是否消耗型`，以及"请求包/状态包"的 `Build/Validate/Read`（路线 A 与 B **共用同一份载荷语义**，只有外层信封不同 ⇒ 先做这一层，两条路线的裁定都不阻塞它）。
2. Harmony 挂点定位与探针：`ShrineController.Interact`（`:195-203`）/`AdvancedShrineController.Interact` 的进入/退出日志计数（**只观测**，不改行为）。

**离线断言清单（P5-7）**
1. `EnvironmentId(kind:7, shrine)` 对同一坐标/房间在两端**算出同一个 id**（把 id 公式做成纯函数即可离线重算）。
2. 请求包 `Build` 出的字节：长度恒 40、`[4]==0x7D`、`[7]==ProtocolRevision`、`[24]==7`、`[25]==7`、`[12..15]` == 传入 txn。
3. `Validate` 拒绝 `[24]` 为其它值的包、拒绝 `[7]` revision 不等、拒绝长度 != 40。
4. **一次消耗的幂等性**：同一 `(shrineId, txn)` 提交两次 ⇒ 主机只登记一次（第二次回 `Applied`（重复）而不是再扣一次成本）。
5. 成本校验失败（玩家钱不够/血量不够/没有指定枪）⇒ ACK 为 `Terminal` 且**不改变**任何消耗（`ShrineCost.CheckCost` 的 10 条分支各一条断言，`decompiled/ShrineCost.cs:37-94`）。
6. 距离门禁：交互者与本层神龛的距离超过阈值 ⇒ 拒绝（换层/漂移后的陈旧请求不得生效）。
7. 被拒绝的请求**必须**让发起端把 `m_useCount` 回退并重新 `RegisterInteractable`（否则该端的神龛永久消失）——断言用 `*ForTest` 入口驱动"拒绝 → 本地回退"这条链。
8. `AdvancedShrineController` 的 cost/benefit **加权抽签在主机**：给定同一 `rngWeight` 表与固定种子/固定 roll，四端读到**同一对** (cost, benefit)。

**P5-8（≈30% 可先做）**
- 先做：14 张表的**规则层**（成本类型、收益类型、是否需要主机权威、数量/概率常量），每张表一行数据；`SPAWN_CHEST` 与 `COMPANION`（用到 `ItemsLootTable` 随机与元进度）标注为"必须主机/必须裁定"。
- 离线断言清单：
  1. 14 个神龛名 → (cost type, benefit types) 的表**逐条非空**，且 `costType` 全部落在 `ShrineCost.CostType` 的 10 项内。
  2. 每个神龛的"是否生成世界物件"标记：**只有** `SPAWN_CHEST` 为真（其余 13 个为假）——这条直接对应"要不要主机权威"。
  3. Blank 神龛的递减概率：90% → 每次 −45% → 下限 25%，且 **Elder Blank 不触发**、**死亡玩家不能激活**（D24 门禁保持）——四步数值断言 + 两条门禁断言。
  4. Y.V. 神龛：首次 10 shells、每次 +10、每次使用 +3.7% 多开概率 ⇒ 计数**单调**且跨层不被清零（与 P5-9 联测）。
  5. Cleanse：`每点 curse 收 5 shells 清零点` 与**负 curse 反向付钱**两条分支各一条断言。
  6. Fallen Angel：−1 心容器（机器人 2 护甲）+ 伤害 +25% + 1.5 curse ⇒ 数值与"心容器移除的跨层持久"分别断言。
  7. Hero：`curse 设为 9` 且"已 ≥9 不可用"两条分支断言。
  8. Junk：`Lies` / `Gold Junk` / `Ser Junkan` **不被接受**（三条排除断言）。

**P5-9（≈80%）**
- 先做：序列化/反序列化的**纯数据部分**（`ShrineMeta` 的写/读 + `RequireRecovery` 校验）放进一个新文件（**Unity-free 的那一半**），`RecoveryFormat` 的涨版在功能落地那一刻再改。
- 离线断言清单：
  1. `ShrineMeta` 写→读**往返等价**（含空表、满表、单元素三种边界）。
  2. 越界值（负计数、`>4096` 条、未知神龛 id）被 `RequireRecovery` 拒绝（照 `:297,301,312` 的风格）。
  3. 旧格式（`RecoveryFormat == 5`）的恢复文件被**明确拒绝**并给出可读原因，而不是半解码（`RequireRecovery` 的既有纪律）。
  4. `Cleanse` 的房产标记在**换层后仍认得出同一间房**（同一房间 id 稳定）。
  5. `Hero` 的"杀过 Past"**复用 `CheckpointNativeContext.flags`**（`:39`）：断言该 flag 在 checkpoint 往返后仍在集合里，且**没有**被写进新的第二份集合。

### 4.6 风险与回退

- **最坏情况（P5-7/8）**：主机的"已用"登记与各端**本地原生消耗**不同步 ⇒ 玩家付了成本却没拿到收益（或反之）。必须用"主机先校验 → 再让发起端执行收益"的顺序，且**收益执行失败要能被主机看见**（否则成本白扣）。这是本项最大的实现风险，必须有 feature gate。
- **最坏情况（P5-9）**：`RecoveryFormat` 涨版会让**旧恢复文件直接失效**（不是错读，是拒绝）⇒ 若用户正在中断续局测试，要在显式窗口做。
- **必须裁定的两条（本文档无法替用户决定）**：
  1. `AdvancedShrineController` 的**加权抽签**是否改由主机持有（否则四端可能抽到不同 cost/benefit）；
  2. `TIMES_COMPANION_SHRINED` / `ITEMSPECIFIC_TURKEY` 这类**元进度**在 4P 下归谁（每端各算 = 今天的行为；共享 = 需要新的跨进程元进度通道，**那是另一项**）。
- **feature gate**：P5-7/8 需要（`ShrineAuthority` 类开关，默认关）。
- **若用户裁定不做**：清理面 = 1 个 Unity-free 规则层文件 + 1 对新消息（或 1 个操作码）+ 挂点；`Revision` 与 `RecoveryFormat` 都不动。**规则层与离线表可以留着**（它们零运行时成本、且是后续实现的判别性资产）。

---

## 5. `P5-11` 生命分配器（HealthDispenser）

### 5.1 目标行为与清单验收

- **目标**：恢复"满血把心存进分配器 → 换层后取回"这条链，并且**每名玩家各自的存储量**（主机权威）；原生动画 / 地图左下角计数 / 空瓶装瓶**零改动自动可用**。
- **清单验收（台账 §1187，原文压缩）**：存心 → 换层 → 取回；断言各玩家各自的存储量；每层重置；机器人不能捡心；"只差半颗心时捡全心，第二半颗不存"。
- **现状真问题**：`src/EtgMultiplayerWorldLoot.cs:857-865` 的 `WorldHeartStoragePrefix` 对**网络化地面心**一律 `return false` 短路（挂点在 `:315-316`）⇒ **原生存入路径被关闭** ⇒ 静态计数恒为 0 ⇒ 取出与空瓶装瓶**都不可达** ⇒ 整条分配器机制在 4P 下**当前是死的**。

### 5.2 线格式变更清单

| 消息 | 字段 | 类型 | 偏移 | 长度 | 总长 | 方向 | 需升版？ |
|---|---|---|---|---|---|---|---|
| `MsgHeartStorage` **0x98** | `magic` u32 | u32 | `[0..3]` | 4 | **12 + 2×count**（全量 count=4 ⇒ **20**；单槽 count=1 ⇒ **14**） | host → all（floor） | **否**（N1+N2） |
| | `type = 0x98` | u8 | `[4]` | 1 | | | |
| | `flags`（bit0 = 全量对账） | u8 | `[5]` | 1 | | | |
| | `count`（1..4） | u8 | `[6]` | 1 | | | |
| | `ProtocolRevision` | u8 | `[7]` | 1 | | | |
| | `revision`（权威表版本） | u32 | `[8..11]` | 4 | | | |
| | 逐条 `slot` u8 / `halfHearts` u8 | u8×2 | `[12+2i .. 13+2i]` | 2×count | | | |
| `MsgHeartDeposit` **0x99** | `magic` u32 / `type = 0x99` | — | `[0..4]` | 5 | **17** | client → host（floor） | **否** |
| | `slot` u8 | u8 | `[5]` | 1 | | | |
| | `flags` u8 | u8 | `[6]` | 1 | | | |
| | `ProtocolRevision` | u8 | `[7]` | 1 | | | |
| | `heartKind` u8（**2 = 整心，1 = 半心**） | u8 | `[8]` | 1 | | | |
| | `txn` u32 | u32 | `[9..12]` | 4 | | | |
| | **`pickupNetId` u32**（被吃掉那颗地面心的主机 netId） | u32 | `[13..16]` | 4 | | | |
| `MsgHeartWithdraw` **0x9A** | `magic` u32 / `type = 0x9A` | — | `[0..4]` | 5 | **12** | client → host（floor） | **否** |
| | `slot` u8 / `flags` u8（必须写 0） / `ProtocolRevision` | u8×3 | `[5]`/`[6]`/`[7]` | 3 | | | |
| | `txn` u32 | u32 | `[8..11]` | 4 | | | |

**为什么"否"**：三条都是 **N1 型**（新类型、自包含定长、旧端 `default: return false` 静默丢，`src/EtgMultiplayerMod.cs:4441-4442`）+ **N2 型**（同版追加先例 `src/EtgMultiplayerProtocol.cs:244-260`）。**不与 0x8C/0x8D/0x8E/0x8F 冲突**（取 0x98–0x9A，均在 0x94+ 的空闲带）。
J1 否（不动任何既有字节；`MsgVitalsReport` 那个洞留给 `P5-25②`）；J2 否（新 opcode，不是共享枚举）；**J3 需要设计来兜住**：静默不收的端 = 它的原生静态恒 0 ⇒ 退回"今天的行为"（分配器对它无效），**不会**产生"别人以为你存了心"的分歧（因为权威表在主机，且主机只对自己的包信任）。

> **📌 归属与口径（2026-09-20 裁定 + Shrines 拍板）**：`0x98/0x99/0x9A` **归 Shrines** 实现 ⇒ **本文不再建 `EtgMultiplayerHeartStorageWire.cs`**（避免同名 const / 同文件双写）。截至本次核对 `src/` 下**尚无该文件与相关常量**，下面几条是**已对齐的核对基准**（表内已按 Shrines 的拍板更新）：
> - **`0x98`（双方一致）**：总长 **`12 + 2×count`** ⇒ 全量 `count = 4` = **20**；单槽 `count = 1` = **14**。头布局照库内约定：`[0..3] magic` / `[4] type` / `[5] flags(bit0 全量对账)` / `[6] count` / `[7] ProtocolRevision` / `[8..11] revision u32` / 记录 i 从 `[12+2i]` = `slot u8` + `halfHearts u8`。这条约定与 `MsgCorpseState`（`[6] count`/`[7] revision`/`[8..]`）、`MsgRunStats`（`[6] count`/`[7] ProtocolRevision`/`[8..11] revision`）以及**已落地的 `0x9B`**（`[6] count`/`[7] revision`/`[8..11] token`，`src/EtgMultiplayerChestCarryWire.cs:66-71`）一致 ⇒ Shrines 已采纳（原把 count 放 `[11]`、revision 放 `[7..10]` 的写法作废）。
> - **`0x99` 现取值 17 字节（本文原 14 字节写法已作废）**：`[8] heartKind` + `[9..12] txn` + **`[13..16] pickupNetId`**。**理由成立且有源码依据**（本文独立复核）：本文 §5.3 自己要求"主机登记槽位后**复用既有移除广播**"，而既有移除是 `MsgPickupRemove`（`src/EtgMultiplayerPickups.cs:17`），它是用**主机分配的 `netId`** 组包的——`BuildPickupMessage(MsgPickupRemove, entry.netId, …)`（同文件 `:545`，`NetPickup.netId` `:34-35`；`MsgPickupClaim` 同理按 netId 认领）。没有 `netId` 就**无法复用**那条移除语义，只能另造一套 ⇒ 4 字节是**必需**的，不是冗余（本文原写 `[13] 保留` 是设计缺陷）。
> - **`0x9A` 现取值 12 字节**：`[0..3] magic` / `[4] 0x9A` / `[5] slot` / `[6] flags(=0)` / `[7] ProtocolRevision` / `[8..11] txn`（与本文原写法一致，只是把 `flags` 显式钉在 `[6]`）。
> - 常量名（Shrines 落地后由他们公布）：`EtgMultiplayerHeartStorageWire.MsgDeposit = 0x99`、`DepositSize = 17`、`DepositNetIdOffset = 13`。

### 5.3 代码落点

| 文件 | 函数/位置 | 行号 | 要做什么 |
|---|---|---|---|
| `src/EtgMultiplayerWorldLoot.cs` | `WorldHeartStoragePrefix` | `:857-865` | 改为"**分配器在场时走上行**（`MsgHeartDeposit` + 返回 false 阻止原生本地执行）；不在场/非网络拾取维持现状" |
| `src/EtgMultiplayerWorldLoot.cs` | `CanCollectWorldConsumable` | `:911-924`（尤其 `:914-918` 的 `HealthPickup` 分支） | 增加"分配器在场且玩家满血且心是可存类型"的分支放行（否则 `TryAcquireWorldConsumable` `:926-941` 会先把它当收益拒掉） |
| `src/EtgMultiplayerWorldLoot.cs` / `src/EtgMultiplayerPickups.cs` | 移除地面拾取 | `MsgPickupRemove`（`src/EtgMultiplayerPickups.cs:17`；组包 `:545` 用 `entry.netId`，`NetPickup.netId` `:34-35`） | 主机登记槽位后**复用既有移除广播**，不新造移除语义 ⇒ **`0x99` 必须带 `pickupNetId`**（这正是 Shrines 把它定成 17 字节的原因，见 §5.2） |
| 新增 `src/EtgMultiplayerHeartStorage.cs` | — | 新文件 | 主机权威 4 槽表 + 三条消息的收/发 + 每层清零 |
| 原生静态镜像 | `HeartDispenser.Interact` / `ClearPerLevelData` 的 **postfix** | `decompiled/HeartDispenser.cs:116-133` / `:35-39` | postfix 里把"自己那一槽"写进 `HeartDispenser.CurrentHalfHeartsStored`（属性 setter 是 public：`:23-33`） |
| 取出上行 | `HeartDispenser.Interact` postfix | 同上 | 检测到静态**减 1** ⇒ 上行 `MsgHeartWithdraw`（主机扣该槽）；**要挡住"本地已扣但主机拒绝"的回滚** |
| 每层清零 | `HeartDispenser.ClearPerLevelData` postfix | `:35-39` | 主机清 4 槽并广播一次全量 `MsgHeartStorage` |
| 白名单 | `IsWorldPayload` + `IsCompletePacket` | `src/EtgMultiplayerWorld.cs:225-316` / `src/EtgMultiplayerMod.cs:4441` 前 | 三条消息各一行/一 case（**漏一行 = 静默失踪**，同文件 `:296-302`） |

### 5.4 原生依据（机制、门禁、边界）

| 锚点 | 位置 | 说明 |
|---|---|---|
| 存储 = **进程级静态** | `decompiled/HeartDispenser.cs:17`（`private static int m_currentHalfHeartsStored`） | 不是每玩家；`DispenserOnFloor` `:15` |
| 属性与每层重置 | `decompiled/HeartDispenser.cs:23-33`（`CurrentHalfHeartsStored` get/set **public static**）、`:35-39`（`ClearPerLevelData()` 清 0 + `DispenserOnFloor = false`） | "每层重置"是原生的 ✓；setter 是**每端镜像进原生的现成入口** |
| 表现 | `decompiled/HeartDispenser.cs:41-51`（`UpdateVisuals` → `heart_dispenser_idle_empty/full`）、`:63-73`（`Update` 里按静态切动画）、`:74-84`（**空且从未揭示 ⇒ 整件隐藏 + 关 `specRigidbody`**，`:87-93` `ToggleRenderers`） | 动画零改动可用 |
| **存入** | `decompiled/HealthPickup.cs:281-297` | 门禁：`!m_pickedUp && HeartDispenser.DispenserOnFloor && armorAmount <= 0 && GetCurrentHealthPercentage() >= 1f`（`:283`）；整心 `+= 2`（`:289`）、半心 `++`（`:293`）；**`m_pickedUp = true`（`:295`）+ `PlayAndDestroyObject` ⇒ 拾取物被销毁**；范围高亮 `:257-266`（门禁 `:259`） |
| **取出** | `decompiled/HeartDispenser.cs:116-133` | 满血时播 `heart_dispenser_no`（不扣）；非满血且 `> 0` ⇒ `--` + `heart_dispenser_dispense`；`:135-140` `DelayedSpawnHalfHeart()` **1.125 秒后**用 `LootEngine.SpawnItem` 掉半心 |
| UI | `decompiled/MinimapUIController.cs:366-368` | `DispenserLabel.Text = HeartDispenser.CurrentHalfHeartsStored.ToString()`；`> 0` 才可见 |
| 第二消费方 | `decompiled/EmptyBottleItem.cs:292-308` | 空瓶从分配器扣 2/1 半心装瓶 |
| 机器人边界 | `decompiled/HealthPickup.cs:283` 的 `armorAmount <= 0` + 台账 §1187（"机器人不能捡心"） | 机器人的心是护甲 ⇒ 天然被 `armorAmount <= 0` 挡住 |
| 边界：只差半颗心 | 台账 §1187 + `:287-294` | `healAmount > 0.5f` 判整心 ⇒ **只有半颗血时捡全心，第二半颗不进存储**（原版行为，必须原样保留） |

### 5.5 可先做的部分（≈75%）

**先做（全部不依赖任何裁定）**
1. **Unity-free 规则层**（新 `src/EtgMultiplayerHeartStorageWire.cs`）：三条消息的 `Build/Validate/Read` + "整心 2 / 半心 1"的常量 + 4 槽的上限（每槽 u8）。
2. 主机权威表（4 个 `int`，同 `curseBySlot` 形态 `src/EtgMultiplayerVitals.cs:477-489`）+ 诊断串。
3. 镜像进原生静态的那 3 行（`CurrentHalfHeartsStored` setter 已是 public static，`:23-33`）。
4. 每层清零的 postfix 骨架（对应 `ClearPerLevelData` `:35-39`）。
5. `*ForTest` 入口：`HeartStoragePacketForTest(slot, halfHearts)` / `HeartStorageApplyForTest(bytes)`，供离线/夹具驱动。

**离线断言清单**
1. `MsgHeartStorage` 全量形式的长度恒为 `12 + 2×n`（n = 4 ⇒ 20），且 `slot` 互不相同。
2. 单槽变化形式（2 字节载荷）只改目标槽：其余 3 槽**一位不动**。
3. `MsgHeartDeposit` 的 `heartKind` 只接受 1 与 2；0 或 3 被 `Validate` 拒绝。
4. 存整心（2）⇒ 主机该槽 +2；存半心（1）⇒ +1；两次半心 == 一次整心（**可交换性**，防取整分歧）。
5. 槽位上限钳制（u8 溢出防护）：连续存入不会回绕（或明确钳到上限并计数拒绝）。
6. **每层清零**：`ClearPerLevelData` 之后 4 槽全 0，且立刻广播一条全量包（接收端的镜像也随之归 0）。
7. **镜像正确性**：本端玩家槽位 = 3 时，`HeartDispenser.CurrentHalfHeartsStored == 3`（native setter 被写入，供 `MinimapUIController.cs:366-368` 与动画读取）。
8. **空瓶路径**：静态减 1 ⇒ 产生一条 `MsgHeartWithdraw`；主机扣 1；再读镜像仍是 1（不会双重扣）。
9. **原生存入的零拷贝**：`WorldHeartStoragePrefix` 在"分配器在场 + 满血 + 网络心"三条件同时成立时返回 `false`（阻止本地原生执行），任一不成立时返回 `true`（保持现状）。
10. **边界：只差半颗心**：满血度为 0.5 时捡整心 ⇒ 存入 **0**（第二半颗不存）。
11. **机器人**：`armorAmount > 0` 的心不进入存储路径（`canCollect` 与 `deposit` 两侧各一条断言）。
12. `IsWorldPayload(0x98/0x99/0x9A)` 全为真且 `ScopeOf` 全为 `ScopeFloor`（作用域漂移门无新增漂移）。

### 5.6 风险与回退

- **最坏情况**：取出走"本地原生先扣、再上行主机"⇒ 主机拒绝时本地已经扣了（**凭空丢心**）。必须做成"**先申请、后执行**"或"本地回滚 + 拒绝可见"。这是本项最需要 feature gate 的地方。
- 次坏：把"存入"做成纯本地（不走主机）⇒ 回到"计数恒 0"，但**不会**比今天更差。
- 次坏：`MsgHeartDeposit` 与地面心移除不同步 ⇒ 心被存了又留在世界里（复制）。必须紧跟既有的 `MsgPickupRemove` 权威移除路径。
- **feature gate**：**需要**（"分配器权威"开关，默认关；关闭时 `WorldHeartStoragePrefix` 行为与今天逐字节相同）。
- **若用户裁定不做**：清理面 = 1 个新文件 + `WorldHeartStoragePrefix` 一处分支 + `CanCollectWorldConsumable` 一处分支 + 两个 postfix；`Revision`/`RecoveryFormat` 都不动。

---

## 6. `P5-19` 传送补全（宝箱传送器）

### 6.1 目标行为与清单验收

- **目标**：`ChestTeleporterItem`（跨层运货）在 4P 下正确——客户端把"我缓存了哪几口箱"上行，主机在换层时**生成并由既有拾取路径登记**这些箱，四端看到同一批箱子、开箱拿到同一份权威奖励。
- **清单验收（台账 §1353，原文压缩）**："地图点选传送"已查证**无需改动**（原生 `MinimapUIController.cs:975-1000` 每进程只传送自己的玩家，无 `COOP_2_PLAYER` 门禁，且 `grep -rn "PreventAllTeleports" src/*.cs` 零命中）；`D37` 竞态在本拓扑下**不存在**；**宝箱传送器需要新 payload**；Return rift 四端一致性待查。

### 6.2 线格式变更清单

仿 `MsgCoinAnnounce = 0x46` 的"客户端宣告 → 主机登记 → 重放"三件套（`src/EtgMultiplayerCurrency.cs:40,56,73,497-519,1712,1873,2238`）。

| 消息 | 字段 | 类型 | 偏移 | 长度 | 总长 | 方向 | 需升版？ |
|---|---|---|---|---|---|---|---|
| `MsgChestCarry` **0x9B** | `magic` u32 / `type` u8 / `slot` u8 / `count` u8（1..4） / `ProtocolRevision` u8 | — | `[0..7]` | 8 | **12 + 11×count**（count=4 ⇒ **56**） | client → host（floor） | **否** |
| | `token` u32 | u32 | `[8..11]` | 4 | | | |
| | 每条记录：`quality` i8 / `flags` u8（bit0 glitch、bit1 rainbow、bit2 locked、bit3 **synergy**）/ `pad` u8（bit0 = `DOUBLE_TELEPORTERS`）/ `x` f32 / `y` f32 | — | `[12+11i .. 22+11i]` | 11 | | | |
| `MsgChestCarryAck` **0x9C** | `token` u32 / `status` u8（1 登记 / 2 重复 / 3 拒绝）/ `reason` u8 | — | `[8..13]` | 6 | **14** | host → client | **否** |
| `MsgChestCarryRemove` **0x9D** | `magic` u32 / `type` u8 / `slot` u8 / **`count` u8** / `ProtocolRevision` u8 | — | `[0..7]` | 8 | **13 + 14×count**（count 1..4 ⇒ 27/41/55/**69**） | host → all | **否** |
| | `token` u32 | u32 | `[8..11]` | 4 | | | |
| | 逐条记录：`chestOrdinal` u16 / `x` f32 / `y` f32 / `quality` i8 / `flags` u8 / `pad` u8 / `reserved` u8 | — | `[13+14i .. 26+14i]` | 14 | | | |

**`quality` 编码**（按 `decompiled/PickupObject.cs:11-21` 实测）：`COMMON=0, D=1, C=2, B=3, A=4, S=5`（`EXCLUDED=-100`/`SPECIAL=-50` 不会出现在这条路径上——`CachedChestData` 只从 `Chest` 名字里判 D/C/B/A/S，`decompiled/CachedChestData.cs:21-45`）。
⚠️ **`flags` 必须带 `synergy`（bit3）**：`CachedChestData` 有 **5** 个字段且 `Serialize()` 出 5 段（`:7-13,69-72`，`m_synergy = c.lootTable != null && c.lootTable.CompletesSynergy` `:29`）⇒ 附 D.4 的 4 项打包**会丢** Synergy 宝箱（以代码为准）。
**为什么三条都"否"**：N1+N2（同版追加先例 `src/EtgMultiplayerProtocol.cs:244-260`；`0x46` 本身就是这个模式的既有实现）+ J1/J2 均否。J3 的判断：静默不收的端 ⇒ 退回"该客户端的传送只在自己世界里生效"（**今天的行为**），不是"权威状态分歧"。
> **✅ 落地与核对（2026-09-20）**：`src/EtgMultiplayerChestCarryWire.cs` 已由 **TeleportDoor** 建成（`internal static class ChestCarryWire`），**实际口径**如下（本文已按它更新，并对两处偏差**接受**）：
> - `0x9B MsgChestCarry` client→host floor：`[5] slot`、`[6] count(1..4)`、`[8..11] token u32`；记录 **11** 字节（起点 `12+11i`）：`quality i8`(0) / `flags u8`(1) / `pad u8`(2) / `x f32`(3) / `y f32`(7) ⇒ **总长 12 + 11×count**。
> - `0x9C MsgChestCarryAck` host→client floor：`[8..11] token`、`[12] status(1 登记/2 重复/3 拒绝)`、`[13] reason` ⇒ **14**。
> - `0x9D MsgChestCarryRemove` host→all floor：`[6] count`、`[8..11] token`；记录 **14** 字节（起点 `13+14i`）：`chestOrdinal u16`(0) / `x f32`(2) / `y f32`(6) / `quality i8`(10) / `flags u8`(11) / `pad u8`(12) / `reserved u8`(13) ⇒ **总长 13 + 14×count**。
> **偏差 1（接受，本文笔误）**：本文把记录里的 `pad` 写成 `u16`（那会让记录变 12 字节），但同一张表的**偏移表达式、每记录 11、总长 `12+11×count` 三处互相印证** ⇒ `pad` 是 `u8`，实现取 11 字节是对的。**以实现为准**。
> **偏差 2（接受，本文错）**：本文 §6.3 让主机把生成的箱子交给 `RegisterHostPickup` —— **那条路走不通**：`Chest : DungeonPlaceableBehaviour`（`decompiled/Chest.cs:7`）**不是** `PickupObject`（`PickupObject : BraveBehaviour`，`decompiled/PickupObject.cs:9`），而 `RegisterHostPickup`/`RegisterOwnedHostPickup` 的入参是 `PickupObject`（`src/EtgMultiplayerPickups.cs:374,379`）⇒ 实现改由 `0x9D` **每条记录再带主机裁决出来的落点与外观**（x/y/quality/flags），客户端**不掷任何点**。**以实现为准**。
> **`pad` 的 bit0 = `DOUBLE_TELEPORTERS` 协同**（原生把它把 50% 判定变成必然升档，`decompiled/ChestTeleporterItem.cs:87-92`）：只能由**上报端**带（主机进程里没有远端玩家的 `PlayerController` ⇒ `LastOwner.HasActiveBonusSynergy` 在主机上查不到别人的协同，拓扑 `D9`）——这是本文没写而实现补上的一处**必要**字段，接受。
> `x/y` 是**目标格坐标**（`IntVector2` 的 x/y 原样转 f32），不是世界坐标（否则 `EnvironmentId(EnvironmentChest, chest)` 的 `transform.position*2` 取整会差一格 ⇒ "客户端开箱请求 → 主机找箱子"落空）——这也比本文的"世界坐标"口径正确。
> ✅ **对协议注释的纠正已闭环**：所有者一度口述 `ValidateCarryRemove = 13 + 17×count`；`TeleportDoor` 已确认**代码是对的**、17 是转述手误，并给出每条 14 字节的来源：`chestOrdinal u16(2) | x f32(4) | y f32(4) | quality i8(1) | flags u8(1) | pad u8(1) | reserved u8(1) = 14`。⇒ 汇总注释照录 **`13 + 14×count`**（`src/EtgMultiplayerChestCarryWire.cs:62-64`；count ≤ 4 ⇒ 最大 69）。

### 6.3 代码落点

| 文件 | 函数/位置 | 行号 | 要做什么 |
|---|---|---|---|
| 新增 `src/EtgMultiplayerChestCarry.cs` | — | 新文件 | 三条消息的组包/校验/收发的全部逻辑（对照 `src/EtgMultiplayerCurrency.cs:1712,1873,2238` 的 announce 三件套 + 重试） |
| 挂点（**关键**） | `ChestTeleporterItem.DoEffect` 的 **postfix** | `decompiled/ChestTeleporterItem.cs:186-213` | 检测到 `m_chestos` 增加 ⇒ 上行 `MsgChestCarry`（并让本端先**不**销毁本地箱，等 `MsgChestCarryRemove`） |
| 换层重放 | `ChestTeleporterItem.LaunchChestSpawns` 的 **prefix** | `:69-151` | 客户端：**跳过**本地重放（改由主机生成）；主机：按登记表在**同一目标房**生成 —— ⚠️ **不要**走 `RegisterHostPickup`（见下行） |
| 主机"登记" | ~~`RegisterHostPickup` / `RegisterOwnedHostPickup`~~ | ~~`src/EtgMultiplayerPickups.cs:374,379-398`~~ | ❌ **本文原判错误（已作废）**：`Chest : DungeonPlaceableBehaviour`（`decompiled/Chest.cs:7`）**不是** `PickupObject`（`decompiled/PickupObject.cs:9`），而这两个入口的入参是 `PickupObject` ⇒ 走不通。**改为**由 `0x9D` 每条记录带主机裁决出来的落点与外观（x/y/quality/flags），客户端只按格坐标在本地长出同一口箱子；开箱奖励仍走既有"主机权威 + 视觉重放"（`src/EtgMultiplayerEnvironment.cs:1153-1188`） |
| 目标房的确定性 | `ChestTeleporterItem.FindBossFoyer` / `:87-92` 的 50% 判定 | `:48-67` / `:87-92` | ⚠️ 现在是**本地 `UnityEngine.Random.value`**（`:92`）⇒ 判定必须**移进主机**，否则四端各掷一次 |
| 白名单 | `IsWorldPayload` / `IsCompletePacket` | `src/EtgMultiplayerWorld.cs:225-316` / `src/EtgMultiplayerMod.cs:4441` 前 | 三条各一行/一 case（同 `MsgCoinAnnounce` 的现场记录 `src/EtgMultiplayerWorld.cs:296-302`） |
| 客户端开箱 | `TryReplayChestOpen` | `src/EtgMultiplayerEnvironment.cs:1153-1188` | **不需要改**（它已经是"视觉重放、奖励走主机个人份额"）；但主机登记后该路径应不再命中 |

### 6.4 原生依据（机制、门禁、边界）

| 锚点 | 位置 | 说明 |
|---|---|---|
| 类与消耗 | `decompiled/ChestTeleporterItem.cs:8`（`PlayerItem`）、`:186-213`（`DoEffect`：取最近 1 单位内的未开箱 ⇒ `new CachedChestData(chest)` ⇒ `DeregisterInteractable` + `DeregisterChestOnMinimap` + `TemporarilyInvulnerable` + **0.8 秒后 `Destroy`**） | "缓存"是世界物件**消失**（对四端都是），不是玩家传送 |
| 跨层的唯一出口 | `decompiled/ChestTeleporterItem.cs:12`（`ChanceToBossFoyerAndUpgrade = 0.5f`）、`:21`（`player.OnNewFloorLoaded` 挂钩）、`:40-46`（`HandleNewFloorLoaded`；`CHARACTER_PAST` 跳过）、`:69-151`（`LaunchChestSpawns`） | **换层时**在入口房（50% 改为 Boss 前厅**并升级**）重放 |
| 随机点（必须主机化） | `decompiled/ChestTeleporterItem.cs:87-92` | `UnityEngine.Random.value <= num`（`num = 0.5`，`DOUBLE_TELEPORTERS` 协同时为 1.0，`:88-90`）⇒ **本地随机** |
| 落点 | `decompiled/ChestTeleporterItem.cs:97-151` | 5×5 空位校验（`CellValidator` `:97-110`）⇒ `GetRandomAvailableCell`（`:111`）⇒ `SpawnChest`（`:115`）⇒ 把 3×3 标 `isOccupied`（`:118-121`）；失败则走第二段（`:126-141`），仍失败才进 `failedList`（`:147`）⇒ 下次换层重试（`:150-151`） |
| 绕过通用钩子 | `decompiled/CachedChestData.cs:87-113`（`Chest.Spawn`） | 不经过 `LootEngine.SpawnItem`，所以现有通用拾取钩子**抓不到**（台账 §1281 已记） |
| 数据形状 | `decompiled/CachedChestData.cs:7-13`（5 字段）、`:47-66`（`Upgrade()`：D→C→B→A→S，`COMMON→D`）、`:69-72`（`Serialize()` = `quality\|glitch\|rainbow\|locked\|synergy`）、`:74-85`（`Deserialize`，第 5 段可缺省 ⇒ **兼容 4 段旧档**） | 线上编码直接对应这 5 个字段 |
| 存档 | `decompiled/ChestTeleporterItem.cs:214-230`（`MidGameSerialize`：`count + 每条 Serialize()`）、`:231-240`（`MidGameDeserialize`：读到就**立刻** `LaunchChestSpawns`） | 存档路径**也**会触发重放 ⇒ 主机侧同样要接管 |
| 既有 profile 现状 | `src/EtgMultiplayerActiveEffects.cs:105`（profile 7 = Escape）、`:108`（profile 10 = EscapeRope）、名册 `:99-114` | 宝箱传送器**不在** profile 里（`grep -rn "ChestTeleporter" src/*.cs` → **0 命中**，2026-09-20 复核） |

### 6.5 可先做的部分（≈70%）

**先做**
1. **Unity-free 规则层**（新 `src/EtgMultiplayerChestCarryWire.cs`）：`CachedChestData` ⇄ 11 字节记录的**双向映射**（含 `synergy`、`Upgrade()` 的档位链、5 字段的合法性域）+ 三条消息的 `Build/Validate/Read`。这一层是**纯数据**，与主机/客户端拓扑无关，**可以完全先落地**。
2. 主机侧登记表（`token → 缓存列表`）+ 换层时的生成计划（"目标房 + 是否升级"的**纯决策函数**，先不接原生）。
3. `*ForTest` 入口：`ChestCarryPacketForTest(...)` / `ChestCarryApplyForTest(bytes)`。

**离线断言清单**
1. `CachedChestData.Serialize()` 的 5 段字符串 → 11 字节记录 → 再回字符串，**逐段相等**（往返等价；含 `COMMON`、`S`、locked/glitch/rainbow/synergy 的 16 种组合抽样）。
2. `flags` 的 bit0..bit3 与 4 个布尔字段**一对一**；bit4..7 写 0 且读侧掩码。
3. `quality` 只接受 `0..5`（`COMMON..S`）；`-100/-50`（EXCLUDED/SPECIAL）被拒绝（它们不出现在这条路径上）。
4. `Upgrade()` 链：`COMMON→D→C→B→A→S`，`S` 再升**不变**（幂等上界）。
5. `count == 0` 或 `> 4` 的 `MsgChestCarry` 被 `Validate` 拒绝；长度必须恰为 `12 + 11×count`。
6. 同一 `token` 重复宣告 ⇒ 主机回 `status = 2（重复）` 且**不重复登记**（幂等，同 `MsgCoinAnnounce` 的 `coinAnnounceDuplicates` 口径，`src/EtgMultiplayerCurrency.cs:328`）。
7. 主机决策的**纯函数**：给定 (floor, `DOUBLE_TELEPORTERS`, 固定 roll) ⇒ 目标房与"是否升级"**确定**（把 `UnityEngine.Random` 抽成入参 ⇒ 可离线断言"同一 roll 两端同决定"）。
8. `failedList` 语义：生成失败的那条**留在登记表**里、且**不**被 ack 成已生成（换层再试一次仍只有一次登记）。
9. `MsgChestCarryRemove` 的长度恒为 `13 + 14×count`（count 1..4 ⇒ 27/41/55/69），且接收端对同一 id 重复移除**幂等**（不报错、不重复播特效）。
10. `IsWorldPayload(0x9B/0x9C/0x9D)` 全为真、`ScopeOf` 全为 `ScopeFloor`（漂移门无新增漂移）。

### 6.6 风险与回退

- **最坏情况**：客户端先本地生成、主机再生成 ⇒ **箱子翻倍**（客户端那一批没登记，开箱拿不到奖励，且四端看到的箱子数量不同）。⇒ 必须**先**让客户端跳过本地重放（`LaunchChestSpawns` prefix），**再**开主机生成；顺序反了就是这条最坏情况。
- 次坏：把 50% 判定留在客户端 ⇒ 四端目标房/升级结果分歧（**必须**移进主机）。
- 次坏：`MidGameDeserialize` 路径（`:231-240`）漏了接管 ⇒ 重连/续局时客户端又本地生成一次。
- **feature gate**：**需要**（"宝箱传送主机权威"开关，默认关；关闭时两条 prefix 都不生效 = 今天的行为）。
- **若用户裁定不做**：清理面 = 1 个新文件 + `DoEffect`/`LaunchChestSpawns` 两个 Harmony 挂点 + 3 行白名单；`Revision`/`RecoveryFormat` 都不动。**规则层可以留着**（`CachedChestData` 的双向映射对将来任何"箱子身份"同步都有用）。

---

## 7. 总表

### 7.0 所有权与取号终表（2026-09-20 裁定）

| 取号 | 消息 | 项 | 拥有者（实现） | 作用域 | 加进 `RunScopedTypes`？ | 进 `IsWorldPayload`（**必须**） | 状态（本次核对） |
|---|---|---|---|---|---|---|---|
| `0x94` | `MsgPlayerStats` | P5-6 | **StatsMeters** | floor | 否 | 是（**未落地**） | 已实现（`StatsWire`），**未接线** |
| `0x95` | `MsgPlayerStatsSnapshot` | P5-6 | **StatsMeters** | floor | 否 | 是（**未落地**） | 已实现，**未接线** |
| `0x96` | `MsgShrineUse` | P5-7/8/9 | **Shrines** | floor | 否 | 是 | 未落地（规格见 §4.2 路线 B） |
| `0x97` | `MsgShrineState` | P5-7/8/9 | **Shrines** | floor | 否 | 是 | 未落地 |
| `0x98` | `MsgHeartStorage` | P5-11 | **Shrines** | floor | 否 | 是 | 未落地（`12+2×count` ⇒ 20 / 14，双方已一致） |
| `0x99` | `MsgHeartDeposit` | P5-11 | **Shrines** | floor | 否 | 是 | 未落地；**已拍板 17 字节**（`[8]heartKind`/`[9..12]txn`/**`[13..16]pickupNetId`**） |
| `0x9A` | `MsgHeartWithdraw` | P5-11 | **Shrines** | floor | 否 | 是 | 未落地（**12** 字节） |
| `0x9B` | `MsgChestCarry` | P5-19 | **TeleportDoor** | floor | 否 | 是 | ✅ 已落地（**仍未接线**） |
| `0x9C` | `MsgChestCarryAck` | P5-19 | **TeleportDoor** | floor | 否 | 是 | ✅ 已落地（**仍未接线**） |
| `0x9D` | `MsgChestCarryRemove` | P5-19 | **TeleportDoor** | floor | 否 | 是 | ✅ 已落地（**仍未接线**）；**`13 + 14×count`** |
| `0x9E` | `MsgCompanionState` | P5-12/13 | **CompanionsLocalRebuild** | **run** | **是** | **是（否则静默失踪 + 漂移门红）** | 未落地；**本文无规格、不猜** |
| `0x9F` | `MsgCompanionEnds` | P5-12/13 | **CompanionsLocalRebuild** | **run** | **是** | **是（同上）** | 未落地；**本文无规格、不猜** |
| `0xA0` | `MsgDoorLockRequest` | 门锁 | **TeleportDoor** | floor（建议） | 否 | 是 | 未落地；**方向已知 = client → host**（走 `HandleClientWorldPacket`）；长度/偏移由拥有者给 |
| `0xA1` | `MsgDoorLockState` | 门锁 | **TeleportDoor** | floor（建议） | 否 | 是 | 未落地；**方向已知 = host → client**（走 `HandleWorldPacket`）；长度/偏移由拥有者给 |

**路由落点（已复核的函数名与行号，供接线时对照）**：主机侧收客户端包 = `HandleClientWorldPacket`（`src/EtgMultiplayerWorld.cs:511`，`else if` 链 `:529+`，由 `:508` 调用）；客户端侧收主机包 = `HandleWorldPacket`（`src/EtgMultiplayerMod.cs:4027`，`else if` 链 `:4150+`）。

**两条硬规则（对任何新 opcode 都成立，已由代码核实）**
1. **`IsWorldPayload` 是"能不能活"的开关**：`IsCompleteWorldEnvelope` 要求 `IsWorldPayload(innerType)`（`src/EtgMultiplayerWorld.cs:326`）；没进白名单 ⇒ 整包被**静默丢掉**（同文件 `:296-302` 是同一个坑的现场记录），而 `IsCompletePacket` 的 `default: return false`（`src/EtgMultiplayerMod.cs:4441-4442`）是第二道。⇒ **每一条新消息都必须同时进这两处**。
2. **`RunScopedTypes` 只能与白名单成对改**：契约门的不变式是"run ⇒ 必须在世界载荷白名单内"与"世界载荷 ⇒ 作用域只能是 floor 或 run"（`tests/test_r2_contracts.ps1:96-126`）⇒ 只往 `RunScopedTypes` 加两行而不同时加 `IsWorldPayload`，会让**两道门同时红**，且包在运行时静默消失。这条对 `0x9E/0x9F` 尤其关键（它们的拥有者已准备加那两行）。

### 7.1 核对清单（`Rev65BatchPrep` 职责范围内的唯一交付面）

| # | 核对项 | 判据 | 当前结论 |
|---|---|---|---|
| C1 | `StatsWire` 的 19 索引集合与顺序 | 与本文 §3.2 的 `{0,1,2,3,4,5,6,8,9,10,11,12,15,16,17,18,21,22,28}` 逐位相同、Curse(14) 不在其中 | ✅ **一致**（`src/EtgMultiplayerStatsWire.cs:53-73`） |
| C2 | `StatsWire` 的长度/计数字段 | `PacketSize == 103`、`CountValue == 19`、`RecordSize == 95`、`HeaderSize == 8` | ✅ **一致**（`:38-42`） |
| C3 | 值域护栏 | 越界（`\|v\| > 1e6`）不得上线 | ✅ 实现**多做了** `MaxAbsValue = 1e6f`（`:50`）⇒ 并入本文断言 8 |
| C4 | `MeterWire` 的位定义 | bit0..bit4 = fire/poison/curseAura/petrified/rage，保留位 `0xE0` 必须写 0，偏移 = 核心记录 `+3` | ✅ **一致**（`MeterWire.cs:32-46,49`） |
| C5 | `MeterWire` 是否新开消息 | 不得新开（载体是 vitals 的核心记录） | ✅ **未新开**，无新 opcode、无升版 |
| C6 | `ChestCarryWire` 三条的长度 | `12+11×count` / `14` / **`13+14×count`** | ✅ **已闭环**：TeleportDoor 确认代码对、17 是手误（每条 14 字节的来源已列出） |
| C7 | `ChestCarryWire` 记录字段 | 含 `synergy`(flags bit3)、`pad` bit0 = `DOUBLE_TELEPORTERS`、`x/y` 为**格坐标** | ✅ 均满足（`:29,74-77` 的头注释） |
| C8 | 三条是否已接线 | `IsCompletePacket` case + `IsWorldPayload` 行 + 上行/下行路由 | ✅ **已闭环（2026-09-20 收尾核对）**：`0x96/0x97/0x98/0x99/0x9A` 的 6 处 dispatch 已落盘——主机链 `World.cs:586`（0x96）/`:588`（0x99）/`:590`（0x9A）；客户端链 `Mod.cs:4235`（0x96 relay）/`:4236`（0x97）/`:4240`（0x98）。0x96 双向成对且有方向消歧：主机 `Shrines.cs:778-781` 组 relay 并 `BroadcastWorldPacket`，客户端 `:814-819` 要求 `UseOutcomeRelay` 位才当 relay 收（无该位 = 请求形态，不误收） |
| C17 | **通用可达性规则**（本次缺陷的形态，建议长期保留） | **每个已定义 opcode 必须可达某个 handler**；只在 `IsCompletePacket`/`IsWorldPayload`/注册表里出现 = "过闸后被静默丢弃" | ✅ **已由正式 gate 落地并自证**：`tests/test_opcode_reachability.ps1`（离线、PS 5.1、不 build/deploy；拥有者 `OpcodeReachabilityGate`）；调用 `powershell -NoProfile -ExecutionPolicy Bypass -File tests\test_opcode_reachability.ps1`。**实测：136 个 (名字,值) 对 = 117 个不同值，117 可达 / 0 不可达**，域 token 153（可达域 = `HandleWorldPacket` + `HandleClientWorldPacket` + `Session.cs` 控制域，与本文口径同）。**该 gate 的口径（含对我早期口径的三处修正，均已由我复核）**：① **按值 + 类作用域解析（路线 B）**，非裸名——修掉 `MsgState` 四个类同名不同值的假阴（0x91 Jammed／0x93 LotJ／0x97 ShrineRules／0x9E CompanionsWire）；② **先清空注释与字符串**再匹配（我早期的假阳来源）；③ **别名解析**——`Jammed.cs:17 MsgAssign=0x90`、`LotJ.cs:20 MsgPulse=0x92` 这类 `const byte X = SomeWire.MsgY;` 全库共 **18 条**（我已复核计数）⇒ 我早期当"假阳性"报的 0x90/0x92 **正是这一步修掉的**，不是缺陷。**我早期的两处错误，此处更正**：(a) 我建议的 **`MsgWorldEnvelope`(0x0F) 豁免是多余的**——0x0F 在控制域**确实被派发**（`src/EtgMultiplayerSession.cs:93` 与 `:215` 各有 `if (type == MsgWorldEnvelope)` → `HandleWorldEnvelope`），该 gate **没有任何豁免表**（我原先的推论来自 `Protocol.cs` 的 `ScopeOf` 判 `ScopeUnknown`，那说的是**内层信封**的合法性，与"外层控制路径是否派发"是两个问题）；(b) 我的 `sort -u` 计数（117）只数**字面量**声明，与 gate 的 136 对**不可直接比大小**（136 = 117 字面量 + 18 别名 + 1，最终归并口径以 gate 实现为准）。**突变自证**：`-SelfTest` 自动挑一条别名单点分支、在 `%TEMP%` 副本里删掉，断言**恰好该值转红**（baseline_exit=0 / mutated_exit=1 / caught=True / surgical=True）⇒ 证明它对"删掉一个别名命名分支"是**真能抓**的。⚠️ **粒度限制（owner 主动披露，我已复核并认同）**：该门判的是"**该值在某条链里是否有人接**"，**不**保证"多站点消息的**每个方向**都接了"——只删 0x96 的**主机 relay 分支**（`Mod.cs:4251`）而保留请求分支（`World.cs:586`）时，门**仍然绿**（0x96 依旧可达）；两条都删才转红。⇒ **方向级保证只能由 C8/C18 的直查覆盖**（本门不能替代，勿当"每向都验"的门用） |
| C24 | **新 gate 的注册缺口**（集成，新增） | gate 存在但没有任何 runner/roster 会跑它 ⇒ "不跑的守护" | ⚠️ **已裁定（2026-09-20，Main）：本轮不接 `frozen runner`，写成「人工必跑」**。原因：`tools/run_contract_tests.ps1` 是**按冻结 manifest 哈希锁定**的 R1 runner，**动它会破坏哈希门禁**、威胁即将进行的部署轮 ⇒ **本轮绝不动它**。**部署清单条目（照此写）**：**人工必跑，部署前后各一次**——命令 `powershell -NoProfile -ExecutionPolicy Bypass -File tests\test_opcode_reachability.ps1`，期望 **117 值 / 117 可达 / 0 不可达**；`-SelfTest` 另出 **`baseline=0 → mutated=1`**（caught=True / surgical=True）。**正式接入解冻后做**（Main 已入待办）：更新名册 + 重生成 manifest；与「把 `tests/EnemyVisualRuntimeTests.cs` 接进现行 gate」并列——两条同属"**写对了但没人跑**"类问题，一起做。**附：针对新消息的突变 = 已补跑完成**（见 C25） |
| C25 | **本批新消息的可达性直证**（严格性要求，Main 已批准） | 现有 `-SelfTest` 只证明**单个别点** ⇒ `0x94–0xA1` 的可达性**不能从 117 个旧值"继承"**，必须由"**删掉新消息分支 ⇒ 恰好该值转红**"直接证明 | ✅ **已补跑并送达（2026-09-20，owner 执行；我复核过被删站点仍在树中）**。**场景 1（针对本批新消息）**：在 `%TEMP%` 副本里删掉三条**宝箱传送 dispatch**——`World.cs:583`（0x9B 主机）、`Mod.cs:4247`（0x9C 客户端）、`Mod.cs:4248`（0x9D 客户端）⇒ 门输出 `pairs=136 values=117 aliases=18 domainTokens=150`，点名三行 `UNREACHABLE 0x9b/0x9c/0x9d ChestCarryWire.MsgChestCarry…`，`reachable=114 unreachable=3`、**EXIT=1**。**这恰是本次缺陷的形态**：删掉 dispatch 后这 3 个名字**仍留在 `World.cs:271-272` 的 `IsWorldPayload` 白名单与 `Mod.cs:4455-4459` 的 `IsCompletePacket` case 里**（= 过闸后无人接）⇒ 证明门能抓"只过闸不派发"。**场景 2（粒度边界，owner 主动披露）**：只删 0x96 **主机 relay 分支**（`Mod.cs:4251`）、保留请求分支（`World.cs:586`）⇒ 门**仍绿**（0x96 依旧可达）；两条都删才 `UNREACHABLE 0x96 ShrineRules.MsgUse` + EXIT=1 ⇒ **该门是"值级"而非"方向级"**（已同步记入 C17 的粒度限制，方向级靠 C8/C18）。**结论强度**：0x94–0xA1 的可达性**由新消息自身直接证明**（非继承）；两次输出（`-SelfTest` 别名单点 + 本场景）已按 Main 要求一并交付 |

| C11 | `0x9E/0x9F`（同伴）的规格 | 需要拥有者给出总长/记录大小/字段偏移/作用域 | ✅ **已落地**：`src/EtgMultiplayerCompanionsWire.cs:31-32`（`MsgState=0x9E` / `MsgEnds=0x9F`）；run 作用域（`Protocol.cs:436-437`），形状校验 `IsStateShape/IsEndsShape(data, revision)`（`:117,138`）；协议注释与模块一致（0x9E `14 + Σ(10+defLen)`、count ≤ 20；0x9F `12 + 4×count`） |
| C12 | `0xA0/0xA1`（门锁）的规格 | 同 | ✅ **已落地**：`src/EtgMultiplayerDoorLockWire.cs:40-59`——**两条均 32 字节**（`RequestSize`/`StateSize`），`[5]slot(请求)/[5]doorClass(状态)`、`[6]doorClass(请求)/[6]state(状态)`、`[7]ProtocolRevision`、`[8..11]txn`、`[12..15]doorId`、`[16..23]x,y`、`[24]lockMode(请求)/unlockedBy(状态)`、`[25]want(请求)/lockMode(状态)`、`[26]doorRevision(状态)`；方向 0xA0 client→host、0xA1 host→client ✓（唯一低优先观察：`[25..31]`/`[27..31]` 的 "reserved 0" 只在注释里声明，未见显式非零拒绝） |
| C14 | **落盘常量 vs 设计包逐字对齐**（审计新增） | 14 条消息的长度/偏移 | ✅ 全部一致：`StatsWire` 0x94=103、0x95 `12+99×count`、19 索引集合与顺序相同；`MeterWire` `F/P/C/S/R` + `ReservedMask=0xE0` + `StatusOffsetInCore=3`；`HeartStorageWire` 0x98 20/14、0x99 **17**（`DepositNetIdOffset=13`）、0x9A 12；`ChestCarryWire` `12+11×count`/14/**`13+14×count`**；`DoorLockWire` 32/32；`ShrineRules` 28/18 |
| C15 | **opcode 唯一性与作用域** | 0x94–0xA1 各定义一次；run 表只增 0x9E/0x9F | ✅ 14 个值**零重复**；与 0x8C/0x8D/0x8E/0x8F 零冲突；`RunScopedTypes` 仅 +0x9E/0x9F（其余 12 条保持 floor）。附注：全库扫描出的 `0x01/0x02/0x04/0x07/0x08/0x0F/0x10` 重复值是**不同命名空间的 flags/id**，非 opcode，非缺陷 |
| C16 | **保留位/畸形包闸门** | 保留位必须 0、长度必须精确、截尾必拒 | ✅ `HeartStorageWire:103,115,126,138`、`ShrineRules:475-514`、`ChestCarryWire` pad 掩码、`CompanionsWire` 15 种畸形清单；且 `ChestCarryWire:319,373,421`、`DoorLockWire:153,213`、`HeartStorageWire:102,124,136` 均有 `data[7] != ProtocolRevision` 严格门 |
| C9 | `Revision` 是否仍为 64 | `src/EtgMultiplayerProtocol.cs:374` | ✅ **64**（零升版） |
| C10 | `EtgMultiplayerEnvironment.cs` 是否被改 | status 白名单 `:721-722` 与 `0x7D` case 应**一行未动** | ✅ 未发现 `EnvironmentShrine*` 常量 |
| C13 | 作用域漂移门 | `test_r2_contracts.ps1:96-126` 遍历 0..255 的两条不变式 | ⬜ 需在所有新消息接线后跑一次（**本文不跑** `tests/*.ps1`） |
| C18 | **方向正确性**（收尾门） | `0x97/0x98` **不得**出现在主机链；`0x99/0x9A` **不得**出现在客户端链 | ✅ 两个否定式 grep 均 **0 命中**；正向齐：主机链 `World.cs:586/588/590`、客户端链 `Mod.cs:4237/4238/4240` |
| C19 | **规格 B 三条落点**（离开路径） | ①`IsReturningToBreach` ⇒ `MsgLeaveSession` + 停发一切；②主机收 `MsgLeaveSession` 复用抽出的 8s 超时清理；③三条离开路径共用 `ResetLocalSessionState()`；④`IsReturningToFoyerWithPlayer` 改动面=0 | ✅ ①`Mod.cs:4806→4808`（置 `localSessionLeftNatively`）→`:4810` 组包发送，**停发**由 `TickSend` 的 `:4606` 提前返回实现；②`Session.cs:777`（`"left"`）与 `:792-799`（`"expired"`）**同调** `DropConnection`（定义 `:741`，`PeerTimeout = 8f` `:20`）；③调用点恰 3 处：`Mod.cs:4841`、`Menu.cs:181`、`SessionLeave.cs:16`（定义 `Mod.cs:4771`）；④只有诊断串读取（`Mod.cs:1436`）+ 注释 ⇒ 无行为分支。⚠️ 本仓库**无 VCS**，无法 diff 证明"一行未动"，结论为**按当前文件语义** |
| C20 | **两条 feature gate 默认关**（收尾门） | 默认 false + 开启方式 + 是否需重启 | ✅ `Mod.cs:751` `Config.Bind("Gameplay","ShrineAuthority",**false**)`、`:754` `("Gameplay","HeartStorageAuthority",**false**)` ⇒ **默认语义 = 神龛权威与生命分配器默认不生效**（`Shrines.cs:186-188`、`HeartStorage.cs:101` 均要求 `Enabled && sessionStarted`）。初始化时读入静态字段（`:753/:756`），**全库无 `SettingChanged`** ⇒ **改配置必须重启**。开启：`BepInEx/config/<插件>.cfg` → `[Gameplay]` → 两键置 `true` → 重启；**验证轮建议四端同开**（避免半生效）。⚠️ config 在 R1 保护表内 ⇒ 必须在取哈希快照**之前**摆好 |
| C21 | **部署产物发布面核对** | ①两份 DLL 同哈希；②`protocol`/`recovery` 实测值；③`.cfg` 两键存在且默认 false；④`0x94–0xA1` 元数据名字存在性；⑤plugins 无残留 fixture DLL | 🟡 **前置结论（已可证）+ 待部署轮执行**：①**已证**——`build/EtgMultiplayerMod.dll` 与 `BepInEx/plugins/EtgMultiplayerMod.dll` **md5 同为 `82df0b8fb6c030bc6d451a539358feb6`**、sha256 同为 `517c2743a8808ce4532b5e610483b7e337d536ff7fd11bf968482320a40460a8`、同 mtime `09-20 18:37`；②**硬证据路径 = `tests/R4BinaryProbe.ps1`**（`:29` 读 `WireProtocol.Revision`、`:54-58` 读 `EtgMultiplayerPlugin.RecoveryFormat`、`:59-60` 打印 `protocol=`/`recovery=`，都是 `GetRawConstantValue()` **直读元数据 Constant 表**）⇒ 期望 `protocol=64 recovery=6`；⚠️ **我先前写的"`const` 数值不进元数据、二进制不可证"是错的**（已被 Main 更正并核过探针源码），本条不再保留该说法；③④⑤待部署轮执行。**⚠️ 本次已发现的两个部署阻塞项**：(a) **18:37 的 DLL 早于当前源码**（`Mod.cs`/`Protocol.cs`/`Shrines.cs`/`World.cs` 四个文件的当前哈希与 profile 冻结哈希不同，而 DLL 字节自 18:37 未变）⇒ **必须先 rebuild**，同哈希与 R1 md5 按新值重建；(b) **`build/_r8_make_profile.py:68` 硬编码 `'recovery': 5`** ⇒ 重铸 profile 会写出**假值**（产物真值将是 6）⇒ 必须改成 6 或改为从源码/DLL 读；profile 只作**二级交叉核对** |
| C22 | **已知过期注释（本轮不改）** | `src/EtgMultiplayerHostCheckpointState.cs:42` 的注释引 `EtgMultiplayerRecoveryState.cs:27` 承载 `RecoveryFormat`，实际在 **`:35`** | 📌 **记录但本轮不改**（Main 裁定：一行注释会改文件哈希、给冻结/构建前后添乱）⇒ 冻结解除后由所有者顺手改 |
| C23 | **门禁后 delta 记录**（规格 A 谓词 3 行） | 落盘时间、改了什么、核对结果 | ✅ **已落盘并复核**（2026-09-20，`AliveSetConvergence` 规格 A）：①`Mod.cs` 的 `BroadcastEnemySnap` alive 行 → `if (ShouldSyncEnemy(kv.Value)) alive.Add(kv);`（`Mod.cs:2604`；谓词定义 `EnemyViews.cs:195`）②同文件 3s 静默销毁加 `if (EnemyReplicaParked(st)) continue;`（`Mod.cs:3012`；定义 `EnemyViews.cs:330`）③`World.cs` 的 `TickEnemyRecovery`（`:647`）陈旧扫描加 `if (EnemyReplicaParked(staleState)) continue;`（`:684`）。**复核结果**：可达性仍 **117 opcode / 0 掉落**（我那次粗口径下仅 2 个别名未解析：`0x90`/`0x92`——**按值判定即消解，非缺陷**，见 C17）；方向仍正确（主机链 `World.cs:586/588/590`，客户端链 `Mod.cs:4240/4241/4243`——**行号 +3 是 delta 插入 3 行所致，属预期**）；`RunScopedTypes` 仍**只有 `0x9E/0x9F`** 两行新增。**无新增 opcode、无作用域变更、纯加法** ✓ |


| 项 | 需升 `Revision` 64→65？ | 理由（一句话） | 可先做占比 | 预计改动面（文件数 / 新消息数） |
|---|---|---|---|---|
| **`V-1②`** 内核丢弃计数器 | **否** | 心跳尾部 +4 字节，`IsCompletePacket` 判 `>= PacketSize`、旧端不看尾部（同 `MsgIdentity` 先例） | **~100%** | 1–2 文件 / **0 新消息** |
| **`P5-25②`** 玩家 6 meter | **否**（与 F.26 相反，以代码为准） | `WriteVitalsCore` 已有 `packet[offset+3] = 0` 的保留空洞，长度不变、旧包读作缺省 | **~100%**（石化锚点已解除，`MeterWire` 已落地） | 2–3 文件 / **0 新消息** |
| **`P5-6`** 19 项属性 | **否** | 加法型定长新消息（0x94），旧端 `default: return false` 静默丢（0x8E/0x8F 同例） | **~70%**（`StatsWire` 已落地；**无消费者**、**未接线**） | 3 文件 / **2**（0x94 + 0x95） |
| **`P5-7`** 神龛框架 | **否**（路线 B 已采纳，**全批零升版**） | 独立加法型消息 `0x96/0x97`（N1+N2）；原"路线 A 升版"仅作 J2 记录保留 | **~60%**（规则层 + 离线表 100% 可先做） | 2–4 文件 / **2** |
| **`P5-8`** 神龛 14 种 | 随 `P5-7` | 同上（同一次改动的一体两面） | **~30%**（14 张规则表可先做） | 1–2 文件（表） / **0** |
| **`P5-9`** 神龛持久状态 | **否** | 状态进 checkpoint 的**不透明 blob**，线的布局不变；涨的是**独立**的 `RecoveryFormat`（源码**已为 6**，`src/EtgMultiplayerRecoveryState.cs:35`） | **~80%** | 2 文件 / **0** |
| **`P5-11`** 生命分配器 | **否** | 三条加法型定长消息（0x98–0x9A）；静默不收 = 退回今天（分配器对该端无效） | **~75%**（归 Shrines） | 3 文件 / **3** |
| **`P5-19`** 宝箱传送器 | **否** | 三条加法型定长消息（0x9B–0x9D），仿既有 `MsgCoinAnnounce` 0x46 的三件套 | **~95%**（`ChestCarryWire` 已落地**且已接线**：双侧 dispatch 齐，见 C8/C18） | 3 文件 / **3** |

**取号占用复核（2026-09-20，`grep "= 0x" src/*.cs`）**：已用 `0x01-0x0F`(缺 `0x0A`)、`0x10-0x1A`、`0x20-0x22`、`0x30-0x35`、`0x40-0x63`(缺 `0x5C`/`0x5D`)、`0x70-0x93`(缺 `0x7F`)。本批新增取号 **0x94–0xA1**（含 §7.0 里同伴与门锁的 0x9E/0x9F、0xA0/0xA1）⇒ 与 **0x8C/0x8D/0x8E/0x8F 零冲突**，且不碰 `0x5C`/`0x5D`/`0x7F`/`0x0A`/`0x23-0x2F`/`0x36-0x3F`/`0x64-0x6F` 等既有分带习惯。

**本批的净结论（裁定后）**：**8 项全部不需要升版**（`Revision` 保持 64）。原设计包里唯一"值得升版"的理由（`P5-7` 走环境 status 空间，J2）已被路线 B 消掉；其余各项本来就是加法型或落在既有保留空洞里。⇒ 附 D.5 的五条升版同步项**一条都不用做**；`P5-9` 只涨独立的 `RecoveryFormat` 5→6。

---

## 8. 裁定后的第一步

- **本批已按"全批零升版"执行**：`Revision` 保持 64（`src/EtgMultiplayerProtocol.cs:374`），`P5-7` 走路线 B（`0x96/0x97`），`EtgMultiplayerEnvironment.cs` 一行不动。
- 我的下一步（职责收窄后的唯一交付面）是**核对**：按 §7.1 的 C1–C13 对三家（StatsMeters / Shrines / TeleportDoor）与同伴（CompanionsLocalRebuild）的落地逐条比对，重点是 **C8（9 条新消息的接线）**、**C6（`13+14×count`）**、**C11/C12（0x9E/0x9F 与 0xA0/0xA1 的规格由拥有者提供）**。
- 若用户回「**开做升版批次**」（当前**不适用**：全批零升版），第一步是：**在 `src/EtgMultiplayerProtocol.cs:374` 把 `Revision = 64` 改成 `65`，并在紧邻的版本注释块（现 `:239-260`）补一段 `// 65: …`，然后先把 `IsCompletePacket` 的 case、`IsWorldPayload` 白名单行与 `RunScopedTypes` 归属（**必须成对**，见 §7.0 规则 2）跑绿离线契约与作用域漂移门，再按附 D.5 的五条同步项重跑候选 manifest，最后才接功能逻辑。**
