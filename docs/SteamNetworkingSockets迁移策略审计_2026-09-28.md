# SteamNetworkingSockets 迁移 · P3 opcode 策略审计表（2026-09-28）

本文件是 `src/EtgMultiplayerTransportPolicy.cs` 里 `Table`（129 行）的**审计记录**，对应实施方案 §9.3
「策略表须记录：是否完整快照 / 是否含一次性事件 / 谁拥有重试 / 丢失后靠什么修复 / 依赖哪种应用确认」。
表本身是唯一的运行时事实来源（`TrySendTo` 查表拿 channel/delivery），本文件只解释**为什么这么定**。

## 结论

- 表行 129 = 声明 130 个 opcode 值 − 信封 `MsgWorldEnvelope`(0x0F)；`TransportPolicySource.Planned` 剩 0 行。
- 与迁移前 `LiveChannelFor` 的 Event 兜底相比，**故意**不同的共 **52** 条：15 条是迁移前就有的（0x0B/0x0C/0x0D/
  0x14/0x16/0x19/0x49/0x7E/0x83/0x86/0xAE→Control、0x17/0x4B/0x4C→Bulk、0x7B→State），37 条是本次审计新增。
  52 条全部逐条钉在 `tests/test_opcode_reachability.ps1` 的 ``$expectedDeltas``：gate 双向核对（表里多出未登记的
  delta、或登记了却没有这个 delta，都判失败）。
- 本次审计对象 = 61 个「迁移前靠 Event 兜底」的 opcode，审计结果：**20 → State（UnreliableNoDelay）**、
  **17 → Control（ReliableNoNagle）**、**24 维持 Event（ReliableNoNagle）**。
- 审计稿里有一条**被核对推翻**：「0x74 MsgRoomState src 内未见周期重发」不成立 ——
  `src/EtgMultiplayerRooms.cs:539-553` 主机每 `0.35f` 把全房间表按 128 房间/块重发一遍（`++roomStateSequence`），
  所以丢包有修复路径，放 State 成立。
- 审计稿里还有一条**被核对推翻**：「0x63 MsgFinalStatsReady 无单独重发」不成立 ——
  `src/EtgMultiplayerScoreboard.cs:1376-1388` 在「结算待定 + 未冻结 + LocalVitalsReady + 无未决命中/弹着」期间每 `0.15f`
  重发同一就绪包（`finalReadySendTimer`），丢包有修复路径。
- **V04 复核（2026-09-29）**：上表 9 行「丢了靠什么修复」原写 `unknown`，本轮逐条核实后填实（0x31/0x5A/0x61/0x77/0x78/0x7A/0x89/0x8A/0x9D）：
  其中 **7 行确认有业务侧兜底**（0x31 接收端 0.75s 静默过期 + 兄弟快照 0x30 每 0.05s 覆盖；0x61 tick 内 10Hz 重发 + 主机救援超时；0x77/0x78/0x7A 死亡宣告后 1s 窗口内每拍重发 + :748/:945 过期；0x89 慢推兜底重报 + 0x87 权威回灌），
  **1 行判定为设计上允许丢失**（0x8A 纯表现爆炸特效，伤害由 0x5E 决定），
  **2 行无兜底 ⇒ 本轮实修**（0x5A 改为待发队列 + 有界重发；0x9D 主机保留 128 份移除包 + 客户端 3s 重发宣告 + 判重分支定向补发 + 30s 窗口停止）。
  离线见证：`tests/test_v04_retransmit.ps1`（42 检查全绿，含修前形态反向检测 5 条 FAIL 证明 pin 非恒真；产物 `build/next-round/v04-retransmit-20260929-023339-672`）。
  同批修正 `src/EtgMultiplayerTransportPolicy.cs:134-135` 的注释矛盾：「SDK 不会替我们补发」不成立于 SteamSockets 通道（`ReliableNoNagle` ⇒ flags=9 `Reliable|NoNagle`，线上丢包由 SDK 重传），真正会丢的是 UDP 适配器与断线重连窗口。
- `0x12 MsgRoomSeal` **没有线上发送点**（只有 `src/EtgMultiplayerFloors.cs:568` 的本地回显、`src/EtgMultiplayerMod.cs:4947`
  的分派与 `:5138` 的完整性用例、`src/EtgMultiplayerWorld.cs:317` 的 whitelist）。它那一行只为「表必须覆盖全部
  声明值」（gate 的 `policy-coverage`）而存在，运行时不会真的发出去。

## State 通道 / UnreliableNoDelay（20）

判据：**有周期或变化重发，且接收端按 revision/sequence 门控**（丢了由下一份覆盖，不依赖 SDK 重传）。


| opcode | 名字 | 投递 | 发起方 | 发送点 | 节奏 | 完整快照 | 一次性 | 谁拥有重试 | 丢了靠什么修复 | 依赖的应用确认 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 0x22 | MsgRunStats | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerCombat.cs:1177` | 高频（1s 周期，每 5 拍全量刷新，statsDirty 时立即发） | 是 | 否 | world-envelope inner | 下一份快照（StatsSnapshotSeconds=1f / StatsFullRefreshEvery=5，记录带 revision） | none |
| 0x34 | MsgVitalsReport | State/UnreliableNoDelay | client->host | `multiplayer_mod/src/EtgMultiplayerVitals.cs:302` | 高频（每 0.2s 无条件上报；health/max/armor/flags/hitbox/curse/meter 位变化时 vitalsSendTimer=0f 提前发） | 是 | 否 | world-envelope inner | 0.2s 周期的下一份全字段上报覆盖（localVitals.sequence++，latest-wins）；主机侧 0.2s 的 0x33 快照（EtgMultiplayerVitals.cs:622）是下行侧 | 0x35 VitalsAck（EtgMultiplayerVitals.cs:230 对每条上报的回执；上报端不阻塞等待） |
| 0x45 | MsgCoinLedger | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerCurrency.cs:2310` | 按需 + 5s 水位线（TickCurrency 内 CoinSnapshotSeconds=5f） | 是 | 否 | world-envelope inner | 下一份账本水位线（5s，revision 门控），覆盖式 latest-wins | none |
| 0x60 | MsgCoopLife | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerLifecycle.cs:894` | 高频（0.1s 心跳 + 每次生命相位跃迁立即发） | 是 | 否 | world-envelope inner | 0.1s 心跳重发同一 coopLifeRevision 快照（Lifecycle.cs:1016-1021；相位跃迁点 :497/:506/:516/:525/:710/:814/:841 也会立即发），接收端丢弃非前进 revision | none |
| 0x70 | MsgBossState | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerBosses.cs:198` | 高频（0.1s） | 是 | 否 | world-envelope inner | TickBossSync 每 0.1s 重发全量 Boss 表（104B/条），接收端按 sequence 单调丢弃旧包 | none |
| 0x71 | MsgRocketState | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerRocketSync.cs:340` | 每帧（最新帧状态，带同拍重传循环） | 是 | 否 | world-envelope inner | 下一帧状态覆盖（entry.frame 始终是最新态；重传循环在同一 tick 内推动） | none |
| 0x74 | MsgRoomState | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerRooms.cs:455`<br>`multiplayer_mod/src/EtgMultiplayerRooms.cs:544` | 变化即发 + 0.35s 周期全表重发（>128 房间分块） | 是 | 否 | world-envelope inner | `multiplayer_mod/src/EtgMultiplayerRooms.cs:537-545`：主机每 `0.35f`（roomStateTimer）把全房间表按 128 房间/块重发一遍（`++roomStateSequence`）；房间集合/标志变化时 :455 也会立即发布，丢包由下一轮全表覆盖 | none |
| 0x7D | MsgEnvironmentState | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerEnvironment.cs:2305`<br>`multiplayer_mod/src/EtgMultiplayerEnvironment.cs:3249` | 变化即发（revision 门控）+ 损坏/开启态 >0.75s 重发 | 是 | 否 | world-envelope inner | PublishEnvironmentState（:2293-2308）在变化时重播；destroyed/opened 状态每 >0.75s 重播（:3256-3258）；客户端 0.35s 请求 + 0x85 应答兜底 | 0x85 MsgEnvironmentAck（对客户端请求的应答；对 0x7D 本身无逐包 ACK） |
| 0x81 | MsgSpectrePhase | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerSpectres.cs:187` | 高频（活动态 0.5s / 空闲态 2.5s 重发） | 是 | 否 | world-envelope inner | TickSpectreHost 周期重发同一 revision（活动 0.5s、空闲 2.5s，从未发过则立即发） | none |
| 0x82 | MsgPlayerName | State/UnreliableNoDelay | both | `multiplayer_mod/src/EtgMultiplayerNames.cs:200`<br>`multiplayer_mod/src/EtgMultiplayerNames.cs:204` | 高频（1s 定时重发） | 是 | 否 | world-envelope inner | TickPlayerName 的 playerNameSendTimer=1f 心跳（客户端上行 :200、主机中继 :204） | none |
| 0x87 | MsgCorpseState | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerCorpses.cs:290`<br>`multiplayer_mod/src/EtgMultiplayerCorpses.cs:308` | 高频（0.1s） | 是 | 否 | world-envelope inner | 每 0.1s（CorpseSendInterval）的全量尸体表快照覆盖 | none |
| 0x8B | MsgEnemyStatus | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerEnemyStatus.cs:271` | 高频（常规 0.1s / 快速 0.017s） | 是 | 否 | world-envelope inner | 每 0.1s（或 17ms）的敌人状态全量快照（8B/条，pending 上限 6s） | none |
| 0x8D | MsgMineCartState | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerMineCart.cs:692`<br>`multiplayer_mod/src/EtgMultiplayerMineCart.cs:708` | 高频（0.1s） | 是 | 否 | world-envelope inner | 每 0.1s（MineCartStateInterval）的矿车状态快照 | none |
| 0x8E | MsgMagnificenceState | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerMagnificence.cs:428` | 高频（0.5s） | 是 | 否 | world-envelope inner | 每 0.5s（MagnificenceBroadcastInterval）的主机快照 | none |
| 0x91 | MsgState (Jammed) | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerJammed.cs:682` | 高频（0.5s） | 是 | 否 | world-envelope inner | 每 0.5s 的分块全量诅咒层表（StatePerChunk=48 / StateMaxChunks=8，jammedSnapshotRevision++，接收端幂等） | none |
| 0x93 | MsgState (LotJ) | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerLordOfTheJammed.cs:516` | 高频（0.5s） | 是 | 否 | world-envelope inner | 每 0.5s（LotJStateInterval）的全量状态（固定 24B） | none |
| 0x95 | MsgPlayerStatsSnapshot | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerStats.cs:212` | 高频（0.2s 周期检查 + 表变化时 statsSnapshotTimer=0f 立即发） | 是 | 否 | world-envelope inner | revision 门控的快照（StatsSnapshotInterval=0.2f，接收端丢弃非前进 revision），下一份覆盖 | none |
| 0x9E | MsgState (Companions) | State/UnreliableNoDelay | both（拥有者->主机->全体） | `multiplayer_mod/src/EtgMultiplayerCompanions.cs:496`<br>`multiplayer_mod/src/EtgMultiplayerCompanions.cs:497`<br>`multiplayer_mod/src/EtgMultiplayerCompanions.cs:535` | 高频（0.12s 全量表） | 是 | 否 | world-envelope inner | CompanionStateInterval=0.12f 的全量表心跳（缺失 key 经 1.6s 宽限后自然消失），协议明确不需要 ACK | none |
| 0xAC | MsgBossParts | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerReplicaParts.cs:131` | 高频（0.05s） | 是 | 否 | world-envelope inner | TickBossSync 每 0.05s 重发全量部件表（header16/record32，sequence++，超过 MaxParts 则本拍跳过） | none |
| 0xAD | MsgBossChildren | State/UnreliableNoDelay | host->client | `multiplayer_mod/src/EtgMultiplayerBossChildren.cs:153` | 高频（0.05s） | 是 | 否 | world-envelope inner | 每 0.05s 重发全部子体分块（header16/record44/PartsPerPacket23，sequence++ 非零） | none |

## Control 通道 / ReliableNoNagle（17）

判据：**请求/裁决/权威发布/准入类**，语义上不可丢（丢了要对方重发或事务挂住），且优先于快照与批量。


| opcode | 名字 | 投递 | 发起方 | 发送点 | 节奏 | 完整快照 | 一次性 | 谁拥有重试 | 丢了靠什么修复 | 依赖的应用确认 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 0x12 | MsgRoomSeal | Control/ReliableNoNagle | host->client（声明），实机不可达 | （无线上发送点） | 一次性（封印/解封跃迁） | 否 | 是 | unknown | 没有线上发送点：客户端从 RoomState 0x74 的房间标志位派生封印状态（multiplayer_mod/src/EtgMultiplayerRooms.cs:649-653），并在网络敌人数归零时自行 SealRoom（EtgMultiplayerRooms.cs:225）；MultiplayerFloors.cs:568 只用 BuildPacket 做本地回显 | none |
| 0x15 | MsgEnemyTerminalDefinition | Control/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerWorld.cs:1021` | 按需响应（回答定向模板请求） | 否 | 是 | world-envelope inner | 客户端模板请求超时 TemplateDeadlineSeconds=1.5f 后重发请求（multiplayer_mod/src/EtgMultiplayerProjectileDescriptorWire.cs:89） | none（本身即对模板请求的应答） |
| 0x46 | MsgCoinAnnounce | Control/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerCurrency.cs:518` | 一次性（重发至被裁决，CoinAnnounceRetrySeconds=1f） | 否 | 是 | world-envelope inner | 1s 周期重发同一宣告，主机按 (slot,coin) 去重后重新裁决 | 0x47 MsgCoinAdopt |
| 0x47 | MsgCoinAdopt | Control/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerCurrency.cs:1736` | 按需响应（主机裁决/排队结果） | 否 | 是 | world-envelope inner | 调用方 0x46 宣告按 1s 重发触发重新裁决，同一 (slot,coin) 幂等；同函数族另有多条定向发送（:1742/:1750/:1760/:1773/:1797/:1813） | none（它本身就是对 0x46 的裁决） |
| 0x50 | MsgPickupDrop | Control/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerPickups.cs:371` | 一次性（0.35s 重试直至应答） | 否 | 是 | world-envelope inner | PickupRetryInterval=0.35f 重发同一请求（WrapRunPacket 后 SendTo），主机按请求 id 去重 | 0x56 MsgPickupDropAck |
| 0x54 | MsgSettlement | Control/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerScoreboard.cs:1034`<br>`multiplayer_mod/src/EtgMultiplayerScoreboard.cs:1409` | 一次性 + 逐端补正重发 | 否 | 是 | world-envelope inner | 结算排水窗（SettlementDrainSeconds=3f）内对未确认端逐一重发同一结算包（:1409），直到 0x62 到达 | 0x62 MsgSettlementAck |
| 0x62 | MsgSettlementAck | Control/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerScoreboard.cs:1204` | 按需响应 | 否 | 是 | world-envelope inner | 主机在排水窗内继续重发 0x54，客户端重新应答 | none（它本身是对 0x54 的应答） |
| 0x63 | MsgFinalStatsReady | Control/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerScoreboard.cs:1383` | 周期重发（0.15s，条件满足期间持续；携带 localVitals.sequence） | 否 | 是 | world-envelope inner | `multiplayer_mod/src/EtgMultiplayerScoreboard.cs:1376-1388`：客户端在「结算待定 + 未冻结 + vitals 就绪 + 无未决命中/弹着」期间每 `0.15f`（finalReadySendTimer）重发同一就绪包，直到条件变化；主机用 SettlementClosingSeconds=6f 关窗 | none |
| 0x8C | MsgMineCartRequest | Control/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerMineCart.cs:469`<br>`multiplayer_mod/src/EtgMultiplayerMineCart.cs:510` | 一次性（board/leave 事务 0.35s 重试至 5s 超时；op==MineCartOpPose 为按需 pose 报告） | 否 | 是 | world-envelope inner | MineCartRequestRetryInterval=0.35f 重发（5s 超时）；pose 报告靠后续帧的下一包自然覆盖 | none（主机以 0x8D 广播结果，无逐请求 ACK） |
| 0x98 | MsgStorage | Control/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerHeartStorage.cs:280`<br>`multiplayer_mod/src/EtgMultiplayerHeartStorage.cs:294` | 按需（槽位变化时发布，单槽 14B / 全表 20B） | 否 | 是 | world-envelope inner | 请求方 0.35s 重试会触发主机重新广播；下一次槽位变化也会重播全表（带 revision） | none（src 内无专用 ACK 类型，主机权威表广播即落地体现） |
| 0x99 | MsgDeposit | Control/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerHeartStorage.cs:170`<br>`multiplayer_mod/src/EtgMultiplayerHeartStorage.cs:461` | 一次性（0.35s 重试至 5s 超时） | 否 | 是 | world-envelope inner | HeartRequestRetryInterval=0.35f 重发同一 txn（5s 超时）；主机侧 native 本地落地回报（:461）走同一 opcode | none（以主机 0x98 权威表广播体现） |
| 0x9A | MsgWithdraw | Control/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerHeartStorage.cs:439` | 一次性（0.35s 重试至 5s 超时） | 否 | 是 | world-envelope inner | 同 0x99 的重试表（HeartRequestRetryInterval=0.35f，5s 超时） | none（以主机 0x98 权威表广播体现） |
| 0x9B | MsgChestCarry | Control/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerChestCarry.cs:329`<br>`multiplayer_mod/src/EtgMultiplayerChestCarry.cs:367`<br>`multiplayer_mod/src/EtgMultiplayerChestCarry.cs:377` | 一次性（0.5s 快重试 / 3s 慢重试，5s 超时） | 否 | 是 | world-envelope inner | ChestCarryAnnounceRetryInterval=0.5f（慢速 3f）重发同一 token；主机用 resolved-token 表（容量 128）去重 | 0x9C MsgChestCarryAck |
| 0xA0 | MsgDoorLockRequest | Control/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerDoorLock.cs:341`<br>`multiplayer_mod/src/EtgMultiplayerDoorLock.cs:323`<br>`multiplayer_mod/src/EtgMultiplayerDoorLock.cs:387` | 一次性（0.35s 重试至 5s 超时） | 否 | 是 | world-envelope inner | DoorLockRetryInterval=0.35f 重发同一 txn（5s 超时）；客户端本地不放行，失败即保持上锁 | 0xA1 MsgDoorLockState（txn 非 0 的定向应答） |
| 0xA1 | MsgDoorLockState | Control/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerDoorLock.cs:575`<br>`multiplayer_mod/src/EtgMultiplayerDoorLock.cs:591` | 高频（主机周期快照）+ 定向应答 | 否 | 是 | world-envelope inner | 主机周期快照 TickDoorSnapshots（:696，txn=0 的权威重锁）会重播；请求方重试换来重新定向应答 | none（它承担对 0xA0 的应答） |
| 0xA2 | MsgMapTeleportRequest | Control/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerMapTeleport.cs:134` | 一次性（0.5s × 6 次后失败关闭） | 否 | 是 | world-envelope inner | MapTeleportRetryInterval=0.5f 重发（MapTeleportMaxAttempts=6 ≈3s 后 fail-closed，客户端不放行） | 0xA3 MsgMapTeleportVerdict |
| 0xA3 | MsgMapTeleportVerdict | Control/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerMapTeleport.cs:246` | 按需响应 | 否 | 是 | world-envelope inner | 请求方 0.5s 重发触发重新裁决（同一 txn 幂等） | none（它是对 0xA2 的裁决） |

## 维持 Event 通道 / ReliableNoNagle（24）

判据：**一次性玩法事件或带显式应用级确认（ACK）的事务/单向事件**，保留可靠、不攒包；数量大、不适合抢占
Control 的高优先级。


| opcode | 名字 | 投递 | 发起方 | 发送点 | 节奏 | 完整快照 | 一次性 | 谁拥有重试 | 丢了靠什么修复 | 依赖的应用确认 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 0x31 | MsgProjectileRemove | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerProjectiles.cs:605` | 一次性（宿主弹丸移除时） | 否 | 是 | world-envelope inner | 接收端静默过期兜底：`src/EtgMultiplayerProjectiles.cs:696`（`Time.unscaledTime - state.lastPacket > 0.75f`）⇒ :711 `DestroyRemoteProjectile(id, false)`；兄弟快照 0x30 每 0.05s 覆盖（同文件 :14），所以 0x31 丢了最多让远端幽灵弹多活一个快照周期。已核实（离线读码）。 | none |
| 0x48 | MsgGoopOps | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerGoop.cs:633`<br>`multiplayer_mod/src/EtgMultiplayerGoop.cs:1119` | 每帧（每 tick 汇总一批 op） | 否 | 是 | world-envelope inner | 每 pass 从重发队列排 2 条（:1119）+ 客户端 0x49 修复请求（GoopReplayRequestSeconds=0.5f，预算 GoopRepairAttemptBudget=32）+ 0x4D-0x4F 基线升级 | 0x86 MsgGoopBaselineApplied（基线应用回执；ops 层无逐条 ACK） |
| 0x5A | MsgPickupRetract | Event/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerPickups.cs:1128` | 一次性（撤回误生成的拾取物） | 否 | 是 | world-envelope inner | V04 修复：撤回改为**待发队列 + 有界重发**（`src/EtgMultiplayerPickups.cs`：`PickupRetractResendCount=3` 是总尝试预算（Ack 时首发计第 1 次）、`PickupRetractResendInterval=0.5f`，按同一 operation id 重发；主机 `HandlePickupRetract` 按 `seenDropKeys` 幂等，重复到达是无害 no-op）。主机移除广播落地即收工（`RemovePendingRetract`，`src/EtgMultiplayerPickups.cs:878`），预算用尽记 `pickupRetractTimeouts` 并摘表。离线见证 `tests/test_v04_retransmit.ps1` W01/W02（`build/next-round/v04-retransmit-20260929-023339-672`）。 | none |
| 0x5E | MsgActiveItemUsed | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerActiveEffects.cs:2160` | 一次性（主机对道具使用的权威结果） | 否 | 是 | world-envelope inner | 请求方按 ActiveItemRetryInterval=0.15f 重发 0x5B（最多 8 次，6s 放弃），主机重新广播结果；接收端按 (initiator,ordinal) 只应用一次 | none（本身是对 0x5B 的答复） |
| 0x5F | MsgDamageCredit | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerActiveEffects.cs:2242` | 高频（≥0.2s 聚合一次账目差额） | 否 | 是 | world-envelope inner | 未结清额度留在账上，下一拍继续广播（TickDamageCreditLedger 的门控是 damageCreditSentTotal < damageCreditLedgerTotal） | none |
| 0x61 | MsgRescuePulse | Event/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerLifecycle.cs:663` | 一次性（客户端救援进度脉冲，按需） | 否 | 是 | world-envelope inner | 客户端在 tick 内按救援进度 10Hz 重发（`src/EtgMultiplayerLifecycle.cs:638`/`:663`，条件满足期间持续）；主机侧救援超时兜底 `SetLifePhase(LifePhaseCancelled)`（同文件 :709，取消路径 :778/:788-789/:793）。单包丢失由下一拍覆盖。已核实（离线读码）。 | none |
| 0x72 | MsgRocketEnd | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerRocketSync.cs:182`<br>`multiplayer_mod/src/EtgMultiplayerRocketSync.cs:353` | 一次性 + 逐端重发 | 否 | 是 | world-envelope inner | 对未确认端逐一重发 end.packet（:353）直到全部确认 | 0x73 MsgRocketAck |
| 0x75 | MsgBossAssembly | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerBossAssembly.cs:380`<br>`multiplayer_mod/src/EtgMultiplayerBossAssembly.cs:420`<br>`multiplayer_mod/src/EtgMultiplayerBossAssembly.cs:431` | 高频（0.25s 发布回合 + 相位跃迁即发） | 否 | 是 | world-envelope inner | 0.25s 发布回合重播同一 gate 包（128B，token+phase），客户端按 gate 回 0x76；相位推进依赖 ack 位图，因此不能走不可靠通道 | 0x76 MsgBossAssemblyAck |
| 0x77 | MsgPlayerShots | Event/ReliableNoNagle | both（客户端->主机，主机->其它客户端中继） | `multiplayer_mod/src/EtgMultiplayerPlayerShots.cs:405`<br>`multiplayer_mod/src/EtgMultiplayerPlayerShots.cs:406`<br>`multiplayer_mod/src/EtgMultiplayerPlayerShots.cs:620` | 高频（有新射击帧时按批发送） | 否 | 是 | world-envelope inner | 每 0.05s 的快照重发覆盖（`src/EtgMultiplayerPlayerShots.cs:697`，重发窗口 :705-716），死亡宣告后 1s 内每拍重发（同文件 :731-733，与 0x78/0x7A 同窗口）；接收端 :748 0.75s 静默过期兜底。丢包=远端少一发、下一拍补齐。已核实（离线读码）。 | none |
| 0x78 | MsgPlayerShotEnds | Event/ReliableNoNagle | both | `multiplayer_mod/src/EtgMultiplayerPlayerShots.cs:742` | 一次性（一批收束事件） | 否 | 是 | world-envelope inner | 收束包在死亡宣告后 1s 窗口内**每拍重发**（`src/EtgMultiplayerPlayerShots.cs:731-733`），接收端 :748 0.75s 静默过期兜底（丢包由窗口内后续重发覆盖）。已核实（离线读码）。 | none |
| 0x7A | MsgPlayerMeshEnds | Event/ReliableNoNagle | both | `multiplayer_mod/src/EtgMultiplayerPlayerMeshes.cs:927` | 一次性（pendingPlayerMeshEnds 到期时批量发） | 否 | 是 | world-envelope inner | 收束包在窗口内**每拍重发**（`src/EtgMultiplayerPlayerMeshes.cs:917-919`），接收端 :945 0.75s 静默过期兜底（PendingMeshReassemblySeconds=0.25f 只作用于重组侧）。已核实（离线读码）。 | none |
| 0x7C | MsgTableFlip | Event/ReliableNoNagle | both | `multiplayer_mod/src/EtgMultiplayerEnvironment.cs:878`<br>`multiplayer_mod/src/EtgMultiplayerEnvironment.cs:2157`<br>`multiplayer_mod/src/EtgMultiplayerEnvironment.cs:3249` | 一次性 + 客户端 0.1s 推力上报 | 否 | 是 | world-envelope inner | 客户端 TickClientTablePush 每 0.1s（TablePushReportInterval）重报推力；重放上限 EnvironmentReplayMaxAttempts=8 / 2s | none（0x85 EnvironmentAck 只回答请求侧） |
| 0x80 | MsgBlankUsed | Event/ReliableNoNagle | both | `multiplayer_mod/src/EtgMultiplayerBlanks.cs:515`<br>`multiplayer_mod/src/EtgMultiplayerBlanks.cs:731`<br>`multiplayer_mod/src/EtgMultiplayerBlanks.cs:832` | 一次性（客户端请求 0.4s 重试 / 主机中继 6×0.5s） | 否 | 是 | world-envelope inner | 请求侧 BlankRequestRetryInterval=0.4f 重发（BlankRequestDeadline=3f）；主机中继按 BlankRelayRetransmits=6 / 0.5s 重传 | 0x84 MsgBlankAck |
| 0x88 | MsgCorpseRemove | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerCorpses.cs:366` | 一次性 + 2s 墓碑重发（45s 窗口） | 否 | 是 | world-envelope inner | 墓碑重发 CorpseRemovalResendPeriod=2s、窗口 CorpseRemovalTombstoneSeconds=45f；接收端按 id 幂等 | none |
| 0x89 | MsgCorpseKick | Event/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerCorpses.cs:543` | 一次性（去抖后按需上报） | 否 | 是 | world-envelope inner | 慢推兜底重报：`src/EtgMultiplayerCorpses.cs:500-510` 在去抖/重复窗口（`CorpseKickRepeatSeconds`）内持续重报，直到权威尸体状态更新；另有 0x87 权威回灌（同文件 :290/:308）与墓碑路径（:333-348）兜底。已核实（离线读码）。 | none |
| 0x8A | MsgCorpseBlastFx | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerActiveEffects.cs:1494` | 一次性（权威爆炸后的一次表现广播） | 否 | 是 | world-envelope inner | **设计上允许丢失**（不做重传）：纯表现层爆炸特效，单次广播且不可重放；爆炸伤害由 0x5E 结果路径决定，与它无关（`src/EtgMultiplayerActiveEffects.cs:1494`）。已核实（离线读码）。 | none |
| 0x8F | MsgMagnificencePickup | Event/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerMagnificence.cs:508` | 高频（0.5s 累计值重报） | 否 | 是 | world-envelope inner | 每 0.5s（MagnificenceReportInterval）重报累计值，重复上报幂等 | none |
| 0x90 | MsgJammedAssign | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerJammed.cs:621`<br>`multiplayer_mod/src/EtgMultiplayerJammed.cs:713` | 一次性（变化时 + 3×0.5s 有界重发） | 否 | 是 | world-envelope inner | 有界重发环（JammedResendCount=3 / JammedResendInterval=0.5f / 容量 32），发送被阻塞时不消耗额度 | none |
| 0x92 | MsgLotJPulse | Event/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerLordOfTheJammed.cs:449`<br>`multiplayer_mod/src/EtgMultiplayerLordOfTheJammed.cs:475` | 一次性 + 3×0.5s 发件箱重发 | 否 | 是 | world-envelope inner | 发件箱重发（LotJPulseResendCount=3 / 0.5s / 容量 16） | none |
| 0x94 | MsgPlayerStats | Event/ReliableNoNagle | client->host | `multiplayer_mod/src/EtgMultiplayerStats.cs:131` | 一次性（事件驱动：statsDirty，最少间隔 0.25s，逐值去重，会话/换层后发基线） | 否 | 是 | world-envelope inner | 客户端用自己的槽位镜像与主机快照对账（HandlePlayerStatsSnapshot 的 mine 分支），值不一致时重新标脏重发；无逐包 ACK | none |
| 0x96 | MsgUse (ShrineRules) | Event/ReliableNoNagle | client->host（主机再向全体重放 28B 结果包） | `multiplayer_mod/src/EtgMultiplayerShrines.cs:531`<br>`multiplayer_mod/src/EtgMultiplayerShrines.cs:834` | 一次性（0.35s 重试至 5s 超时） | 否 | 是 | world-envelope inner | ShrineRequestRetryInterval=0.35f 重发请求（:1139/:1157 重试路径）；主机收到后向请求者直答并向全体重放结果 | 0x97 MsgState（定向到请求者，即 ACK 语义） |
| 0x97 | MsgState (ShrineRules) | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerShrines.cs:824`<br>`multiplayer_mod/src/EtgMultiplayerShrines.cs:715` | 高频（3s 重复广播）+ 按需直答 | 否 | 是 | world-envelope inner | ShrineStateRepeatSeconds=3f 周期重播同一 18B 状态；请求方 0.35s 重发会换来重新直答 | none（它承担对 0x96 的应答） |
| 0x9D | MsgChestCarryRemove | Event/ReliableNoNagle | host->client | `multiplayer_mod/src/EtgMultiplayerChestCarry.cs:797` | 一次性（主机决定箱子去向后的广播） | 否 | 是 | world-envelope inner | V04 修复：主机保留最近 128 份移除包（`ChestCarryResolvedTokenLimit`、`RememberHostCarryResolve`，`src/EtgMultiplayerChestCarry.cs`）；客户端在主机已登记（0x9C Ack）但条目仍未全部落地时按 `ChestCarryRemoveResendInterval=3f` 重发宣告，主机判重分支 `ResendHostCarryResolve` 对被判重的 token 定向补发留存的 0x9D；逾 `ChestCarryRemoveResendWindow=30f` 则停止重发并记 `chestCarryResolveTimeouts`（条目仍登记，由下一层重新宣告）。离线见证 `tests/test_v04_retransmit.ps1` W03/W05（`build/next-round/v04-retransmit-20260929-023339-672`）。 | none |
| 0x9F | MsgEnds (Companions) | Event/ReliableNoNagle | both | `multiplayer_mod/src/EtgMultiplayerCompanions.cs:515`<br>`multiplayer_mod/src/EtgMultiplayerCompanions.cs:516` | 一次性（显式移除，纯优化） | 否 | 是 | world-envelope inner | 设计上允许丢失：全量表 0x9E 的宽限期会收敛到同一结果（协议注释称其为纯优化、lossy-safe） | none |

## 原本标 `Planned` 的 6 行 → 定版 `Audited`

这 6 条不在上面 61 条里（它们迁移前就有分类，只是标注为"候选、待审计"）。定版理由按实施方案 §9.3 的命名集：

| opcode | 名字 | 定版 | 理由 |
| --- | --- | --- | --- |
| 0x14 | MsgEnemyRequest | Control/ReliableNoNagle | §9.3：请求类（`*Request`）不可丢、要重试直到被答复；与 0x19/0x49 同类。 |
| 0x16 | MsgTemplateCatalogRequest | Control/ReliableNoNagle | 同上：目录请求，答复方是 Bulk 的目录本体。 |
| 0x17 | MsgTemplateCatalog | Bulk/Reliable | §9.3 第 11/13 行：目录/基线这类大块事务走 Bulk（有序、4MiB 窗口、可暂停）。 |
| 0x19 | MsgWeaponDescriptorRequest | Control/ReliableNoNagle | 同上：请求类。 |
| 0x49 | MsgGoopRequest | Control/ReliableNoNagle | §9.3 第 12 行 `GoopBaselineApplied ⇒ Control`：goop 的请求/确认一族都不可丢。 |
| 0x4B | MsgCoinBaseline | Bulk/Reliable | §9.3 第 11 行：基线传输走 Bulk，按 peer 独立推进 cursor/credit（P4 细化）。 |

## 其余行

剩下 68 行是 §9.3 明确点名的消息（Hello/Reject/SlotAssign/Identity/Roster/RecoveryHandshake/FloorDescriptor/
FloorReady/GenAuthority/SessionStart/FloorSync/Lobby 一族/Kick/LeaveSession/RestartFoyer/Heartbeat/PlayerState/
EnemySnap/ProjectileSnapshot/VitalsSnapshot/PlayerMesh/PlayerViewport/EnemyHit/ProjectileContact/Coin 一族/Pickup 一族/
ActiveItemUse/EnemySpawn/Remove/Death/PickupSpawn/Remove/CoinSpawn/Remove/WeaponDescriptor 及对应 ACK/
GoopDefinitions/GoopBaselineBegin/Chunk/End/Checkpoint/GoopBaselineApplied），
每一行的通道与投递都在 `src/EtgMultiplayerTransportPolicy.cs` 里带行内注释（引用 §9.3 的行号），本表不重复。
