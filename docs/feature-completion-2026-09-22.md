# 挺进地牢四人联机 Mod — 已完成功能清单（截至 2026-09-22）

> **用途**：一页看清「这个 Mod 现在能做什么、证据有多硬、边界在哪」。面向玩家 / 协作者 / 接手者。
> **本文不含任何新结论** —— 所有条目都从下列既有文档转写并标注出处，未取证的内容一律写进「未完成 / 未验收」。
>
> **来源**
> - `docs/execution-todo-2026-09-21.md` —— **当前权威台账**：§1 总览（59/59）、§2 已完成条目、§3/§4 未关闭项、§0.1 证据分级
> - `docs/execution-todo-2026-09-19.md` —— 历史台账：`F.1`–`F.18x` 的逐轮取证细节（`P5-27`/`P5-28`/`P5-29` 等在此收口）
> - `PROJECT_STATUS.md`（逐轮状态与构建哈希）、`dist/pkg-v0.9.2-20260922/构建信息.txt`、`dist/pkg-v0.9.2-20260922/安装与联机教程.md`
>
> **证据分级**（沿用台账 §0.1）
> **A** 源码 / 反编译可复核 → 只能说「代码确认存在」 · **B** 离线夹具断言 → 「离线契约成立」 ·
> **C** 四端实跑读数（有 runId / TSV / 帧图）→ 「端到端成立」 · **D** 原始日志（不在工作区）→ **不得**写成「实测」。
>
> **边界声明（最重要的一条）**
> 除特别注明，本文全部 C 级证据都是 **同机四进程 + 真实 UDP 回环 / 弱网代理**。
> **没有**真实四机、跨 NAT、跨账号 Steam 的验收 ⇒ 「受控四开通过」**不等于**「四人连续通关验收」。

---

## 1. 当前基线

| 项 | 值 |
|---|---|
| Mod 版本 | **v0.9.2（测试版，2026-09-22 构建）**，F9 面板可见 |
| 协议 / 恢复格式 | **protocol 65 / recovery 6**（四端必须一致，不一致会被**直接拒绝连接**） |
| 插件 DLL SHA256 | `E149E052CCA08212A2756215C1978419433721BF78E024AC29366FC4DE63D1E6`（build = deployed = 已验证） |
| 候选标识 | `r8-e149e052cca0-p65-15aa61`（inputs=276） |
| 分发包 | `dist/EtG联机Mod_v0.9.2_测试版_20260922.zip`（10.3 MB / 19 文件；`build/make_dist.py` 自带解包复核 `files=19 mismatched=0 OK`） |
| 宣传片 | `dist/promo/EtG-四人联机Mod-宣传片.mp4`（1920×1080@30、65.5s、**无音轨**；素材 = 4 条四端实跑录像，全 `FOUR-PLAYER-PASS`） |
| 主清单进度 | **59 / 59 全部收口**（2026-09-22；台账 §3 已清空） |
| 附加条目 | `W-1`–`W-6` 全部完成；**`W-7` 未关闭**（见 §5） |
| 未关闭红项 | `W-7`（`-Scenario boss` 夹具侧两跑两红）+ 外部条件缺口（真实四机 / 跨账号 Steam） |

---

## 2. 功能速览

| 域 | 一句话状态 |
|---|---|
| 联机骨架 | 主机/加入（IP 直连 UDP + Steam 房间）、大厅、槽位、名单隔离、会话代次、失焦不暂停 —— ✅ |
| 网络层 | 可靠流（编号 + ACK 水位）、事务 ledger、tombstone、帧预算收包泵、弱网兜底 —— ✅ |
| 玩家同步 | 20Hz 位置插值、动画精确同步、幽灵渲染/描边、每人独立属性与 Curse/Coolness —— ✅ |
| 生命与死亡 | 团队生命/护甲、倒地救援、死亡表现（方向/冻结/碎裂）、复活 —— ✅ |
| 战斗 | 敌人快照/生成/移除、命中主机裁决、敌弹捕获与复制、玩家子弹/光束/平铺弹 —— ✅（外观类边界见 §5） |
| Boss | 死亡同步、客户端重放表现、个人奖励所有权、每人一份 Master Round、4P 血量/DPS 上限 —— ✅ |
| 敌人变体 | Jammed 频率表与血量公式、LotJ 生成与追击、敌人状态染色位集 —— ✅ |
| 世界环境 | Goop 全类型、破坏物、翻桌、陷阱、可交互物件、火炉、诅咒罐、门锁、房间容量 —— ✅ |
| 进度交互 | 神龛 14 种、Magnificence、生命分配器、同伴/Guon、NPC 对话、铁匠部件、Tailor 捷径、Past、矿车、地图传送/宝箱传送 —— ✅ |
| 会话韧性 | 断线重连（5 场景）、主机检查点续局、保存退出（各自存各自退）、暂停退出发 leave —— ✅ |
| HUD/UI | 四人名单 + 延迟（Host 权威）、团队血条、掉落信息面板、结算评分板、分辨率自适应（1080p/1440p/2160p）—— ✅ |
| 交付物 | dist 分发包 + 宣传片 + 可复现的打包/录制工具链 —— ✅ |

---

## 3. 分领域明细

> 每行格式：**功能** ｜ 实现（文件 / 消息） ｜ 证据 ｜ 边界 / 备注。
> 「台账 §2」= `docs/execution-todo-2026-09-21.md` 的对应条目。

### 3.1 联机骨架与网络

| 功能 | 实现 | 证据 | 边界 |
|---|---|---|---|
| 注入框架 | BepInEx 5.4.22 x64，插件 `EtgMultiplayerMod`；`src/EtgMultiplayerMod.cs` | A；烟测入口 `tests/run_runtime_smoke.ps1` | 需游戏自带 `mscorlib`（CLR 2.0 / C# 5） |
| IP 直连传输 | UDP，主机监听默认 7777（端口自动避让 +1..8），客户端主动连；`EtgMultiplayerUdpTransport.cs`、`EtgMultiplayerTransport.cs` | A + C（四开直连 / 弱网） | 公网需主机放行 UDP；跨 NAT 未验收 |
| Steam 房间 / 邀请 / P2P | `EtgMultiplayerSteamLobby.cs`、`EtgMultiplayerSteamBridge.cs`、`EtgMultiplayerSteamTransport.cs`；好友直连进房、F10 邀请、房间名单 | 批次 R13 完成（`docs/r13-steam-capability-2026-09-19.md`） | **跨账号真实 P2P 未实测**（开发机只有一个 Steam 账号） |
| 会话流程 | 主菜单【多人联机】→ 主机 / 加入；大厅「全员到齐才开局」；`EtgMultiplayerMenu.cs`、`EtgMultiplayerLobbyPanel.cs`、`EtgMultiplayerFoyerGate.cs` | A + C（foyer 档多次 `FOUR-PLAYER-PASS`） | — |
| 槽位与名单隔离 | `ROSTER(0x07)` 24B：主机 + 有效四槽位 mask + 协议修订 + 会话/epoch；不同会话不共用版本高水位 | A（`EtgMultiplayerSession.cs`）+ C | 满员拒绝、掉线回收已实现 |
| 会话代次 | 开局/换层/重连均换代次，旧包与迟到包被拒绝（含"迟到旧世代包被当新世代"的修复） | 台账 §2 `P2-9`、`P5-26`（F.137/F.138） | — |
| 失焦不暂停 | `runInBackground` + 跳过 `GameManager.OnApplicationFocus` | README（历史双开记录） | — |
| 窗口/多开参数 | `-etgm-window WxH`、`-etgm-pos X,Y`、`-etgm-client-id`、`-etgm-tag`、`-etgm-godmode` | README + 夹具 | 仅调试用 |
| 收包泵每帧预算 | 收包泵按帧预算处理、不阻塞主线程；`EtgMultiplayerWorkScheduler.cs`、`EtgMultiplayerProfiler.cs` | 台账 §2 `P0-2`、`P1-1`、`P6-3`；弱网 80/20/3 验收跑 | 发布门对"注入故障"负载另有口径（已记档） |
| 可靠流 | `EtgMultiplayerReliableStream.cs`：编号流 + 空洞推进 + prefix 语义；`AbandonMissingHead` 等 | 台账 §2 `P2-7`/`H6`、`P2-8`/`H7`、`P2-9`/`H8` | 离线 + 四端双证 |
| 事务去重 / 墓碑 | `EtgMultiplayerTransactionLedger.cs`、`EtgMultiplayerTombstoneLedger.cs`、`EtgMultiplayerTombstoneFilter.cs` | A + C（环境 exactly-once 用例） | — |
| 每连接发送/解码计数 | 心跳尾部累计计数（`peerDatagramsSent/Decoded`，`lost` 钳 0） | 台账 §2 `W-1` 批次⑤；`V-1②` 弱网读到非零（`run=20260921-183109-653`） | 口径 = 「对端自报发送 − 本端解码」，**不是**内核丢包计数 |
| 弱网注入测试链路 | `tools/UdpFaultProxy.cs`（回环代理，`LatencyMs` 单程 + ±25% 抖动 + 丢包率，固定种子） | README + 各弱网跑批 | 非公网部署证据 |

### 3.2 玩家同步与表现

| 功能 | 实现 | 证据 | 边界 |
|---|---|---|---|
| 位置同步 | 20Hz UDP + 实体插值（前包→新包线性扫） | README（历史）+ 全部四端跑批 | — |
| 动画精确同步 | clip 索引 + 帧相位 + FlipX + **sprite 锚点补偿**（`sprLocalX`） | README（踩坑记录 7/8） | — |
| 队友幽灵渲染 | `EtgMultiplayerPlayerMeshes.cs`、`EtgMultiplayerPlayerPresentation.cs`、`EtgMultiplayerEnemyViews.cs` | A + C | 只描角色不描武器（`D9`，刻意） |
| 描边 | `EtgMultiplayerOutlines.cs` | A + C | — |
| 角色/皮肤/头像 | `EtgMultiplayerWikiPortraits.cs`、`EtgMultiplayerNames.cs` | 批次 R8 完成 | — |
| 团队生命 / 护甲 | `EtgMultiplayerVitals.cs`（`0x34/0x35` 生命上报与快照）、`EtgMultiplayerConsumablesHud.cs` | A + C（vitals 档多次全绿） | 团队血条 ≠ 结算页 |
| 倒地 / 救援 / 复活 | `EtgMultiplayerLifecycle.cs`、`EtgMultiplayerSessionLeave.cs` | 台账 §2 + F.152/F.153（`P5-28` 注入原生暂停键的自动化验证 + 对照组） | — |
| 死亡表现（方向/冻结/碎裂） | `EtgMultiplayerDeathFx.cs`、`EtgMultiplayerCorpses.cs`、`EtgMultiplayerEnemyDeathProfiles.cs` | 台账「三类完整度逐类断言」（方向 9/9、冻结族、碎裂族各 `PRODUCT-PASS`） | 原生资产库**没有**带 `FreezeOnDeath` 的预制体 ⇒ 冻结/碎裂是夹具制造的条件 |
| 死亡描述符可靠投递 | `EtgMultiplayerDeathStream.cs` + `EtgMultiplayerDeathStreamWire.cs`（`0x1A` 编号描述符 + `0x1C` ACK 水位） | 台账 §2 `W-1`：`deaths` 档 `run=20260922-133631-051`（110/102/102/102，failures=0）、R1 `r1-20260922-134350-861` | legacy 退路保留为安全网（读数 `lgc0` 未触发） |
| 每玩家属性（全 20 项） | `EtgMultiplayerStats.cs` + `EtgMultiplayerStatsWire.cs`（加法型 opcode `0x94/0x95`） | 台账 §2 `P5-6` | 四项「终值」口径按裁定只传终值 |
| Curse / Coolness 权威值 | `EtgMultiplayerStats.cs`、物品映射由原生 stat + 复制承接 | 台账 §2 `P5-1`–`P5-3` | Spice / Cigarettes / Iron Coin 无需物品级代码（F.25 定性） |
| 属性重算作为离散事件 | 独立同步原语（神龛 / Curse / LotJ 共同依赖） | 台账 §2 `P5-4` | — |
| 玩家 6 种 meter | `EtgMultiplayerMeters.cs` + `EtgMultiplayerMeterWire.cs`（纯表现层） | 台账 §2 `P5-25②`（用户裁定：保持纯表现层并收口） | 若将来让石化/中毒**进入判定**，需回机制层重评（触发条件已写进条目） |
| 主动道具 / Blank / 火箭等 | `EtgMultiplayerActiveEffects.cs`、`EtgMultiplayerBlanks.cs`、`EtgMultiplayerRocketSync.cs` | 批次 R9 完成 + 台账条目 | — |

### 3.3 战斗与敌人同步

| 功能 | 实现 | 证据 | 边界 |
|---|---|---|---|
| 敌人登记与身份 | `AIActor.OnEnable` 登记 + SPAWN GUID/ID + 快照；identity = `AIActor.EnemyGuid` | README v0.6.22 + `EtgMultiplayerEntityIds.cs` | 不按本地出生顺序匹配 |
| 敌人快照 / 移除 / 请求 | `0x10` 快照（分包完整集合）、`0x11` 移除、`0x14` 请求缺失 id；`EtgMultiplayerWorld.cs` | A + C | 视口裁剪**不需要**（`V-6`：frozen 体成本小且有界） |
| 命中主机裁决 | `EtgMultiplayerCombat.cs`（`TickCombat` 已拆 ApplyDamage / 索引查询，`0x20/0x21` 序号 + ACK） | 台账 §2 `P1-1`；README v0.6.24 | 客户端不自行决定敌人生命 |
| 敌弹捕获与复制 | `EtgMultiplayerProjectiles.cs`、`EtgMultiplayerProjectile*.cs`（模板 key/缓存/描述符）、`0x30/0x31/0x32/0x33` | 批次 R5 + 台账 | 陷阱家族只认 `CartTurretController`/`SimpleTurretController` |
| 玩家子弹跨端可见 | `EtgMultiplayerPlayerShots.cs`、`EtgMultiplayerWeapons.cs`、`EtgMultiplayerShotsWeapons.cs`（夹具） | 台账 `P3-2` + 蓄力/光束取证（`run=20260921-084948-253`：蓄力 railgun/multi-level 绿、光束四形态全绿） | 平铺弹丸（tiled）在本 build 为**声明式缺口**（夹具锁不到可判复现体；产品侧捕获与 `0x77` 投递成立） |
| 敌人染色状态位集 | `EtgMultiplayerEnemyStatus.cs`（`0x8B` 位集，flags `0x0F→0x1F`；bit4 = 四标识符之外的染色源） | 台账 §2 `P5-25②` 批次⑦：`run=r1-20260922-172442-366`（A87/B86/C89/D88，failures=0） | 只覆盖 `poison/fire/freeze/charm` 四个原生标识符 + bit4 开放集合 |
| 4P 敌人血量 / Boss DPS 上限 | `EtgMultiplayerEnemyStatus.cs` 等（`D26`） | 台账 §2 `P4-3`：血量 ×1.5 四端实测；Boss DPS 上限 ×2 读数 `run=20260920-124034-398`（`bossCap=60`） | 客户端 `bossCap=-1` 属预期（主机权威量） |
| 敌人弹速倍率 | `D17`/`D36`：回到 ×1.0（Turbo ×1.3 只由主机挂一份） | 台账 §2 `P4-1`；读数 `ebs=1.3 turbo1 type0 stat1.3 coop1 sec0 p11.3`（`run=20260919-224124-020`） | `sec=0` 证明本拓扑不会变成四玩家乘积 |
| Jammed 系统 | `EtgMultiplayerJammed.cs`（`0x90/0x91`）+ 频率表/血量公式 | 台账 §2 `P5-26`：离线断言 43/43 逐格一致；运行期九个条目全 VERIFIED；其间修掉三个真实缺陷 | 特例：Beholster 4 火箭、Trigger Twins 7+ 各自判定、Double Lich、双 Dragun 独立判定 |
| Lord of the Jammed | `EtgMultiplayerLordOfTheJammed.cs`（纯逻辑 `LordOfTheJammedRules` + 有界重发） | 台账 §2 `P5-5`：定向夹具四端通过 `run=20260921-185613-711` | 跨房间/跨层追击、传送追赶途中不攻击为原生行为，无定向读数 |
| 幽灵敌人 / 复制体回收 | 补偿移除直接销毁复制体；客户端陈旧复制体窗口收紧到 1.2s | 台账 §2 `P3-2` | 三类缺口已定性 |

### 3.4 Boss、奖励与结算

| 功能 | 实现 | 证据 | 边界 |
|---|---|---|---|
| Boss 死亡同步 + 客户端重放表现 | `EtgMultiplayerBosses.cs`、`EtgMultiplayerBossDeath.cs`、`EtgMultiplayerDeathSummary.cs` | `W-7` 红跑里产品面仍 `PASS`（死亡清血条 / 客户端重放死亡表现） | `-Scenario boss` 整体红 = 夹具侧（见 §5） |
| 个人奖励所有权 | `EtgMultiplayerBossAssembly.cs`、`EtgMultiplayerPickups.cs` | `W-7` 红跑读数 `PASS personal native boss equipment appears` | — |
| Master Round 每人一份 | `CountMasteryTokenPickup` 等 | 台账 §2 `V-3`/`V-3b`：`run=20260920-130751-901` 四端各自拿到 | — |
| Boss 组装/多部件 | `EtgMultiplayerBossAssembly.cs` | 批次 R11 + 台账条目 | — |
| 结算评分板 | `EtgMultiplayerScoreboard.cs`、`EtgMultiplayerIncome.cs` | 批次 R11 完成 | — |

### 3.5 世界、环境与交互

| 功能 | 实现 | 证据 | 边界 |
|---|---|---|---|
| Goop（水/油/毒/Napalm/Phase Web/Blobulon…） | `EtgMultiplayerGoop.cs` + `EtgMultiplayerGoopBaseline.cs` + `EtgMultiplayerGoopWire.cs` + `EtgMultiplayerGoopNativeAdapter.cs` | 台账 §2 `P0-1`（按缺失 cell 精确补发）、`P2-3`、`P5-24`；基线分片重传修复（F.12） | 弱网下曾出现的到达失败已修 |
| 环境事务（破坏物等） | `EtgMultiplayerEnvironment.cs`（`ClearEnvironmentState` 清 ledger + 计数器） | 台账 §2 `P2-1`/`P2-2`：T06-03 exactly-once（含 100 次重发去重）四端 PASS | 请求携带的冻结 id 与主机不一致是**已知口径问题**（`#15` 定性，见 §5） |
| 翻桌 / 破环 | `FlippableCover` 同步 + 本地弹丸清理 | 台账 §4 第 5 条（`table-clear` 时序波动已定性） | 夹具声明"造不出静止的主机权威弹丸" |
| 可交互物件类型 | 破环/翻倒 11 类全覆盖；非破环 6 项中 4 项由既有通道覆盖 | 台账 §2 `P5-22`：火炉端到端实测、诅咒罐可达并实测、桌子部分验 | `SimpleTurretController` 全资源集不可达（见 §5） |
| 陷阱 | `BasicTrapController` 家族端到端；四类陷阱走「延迟物化」 | 台账 §2 `P5-23`；`GunberMuncher` 端到端（`shouldGiveReward=True`/`rewardSpawned=True`） | 炮塔相位未同步（已声明） |
| 门锁 / 房间容量 | `EtgMultiplayerDoorLock.cs` + `DoorLockWire.cs`；`EtgMultiplayerRoomCapacity.cs` | 台账 + F.168 ⑱（门误判修复：四端全无主体 ⇒ 具名记账） | — |
| 房间封门 / 探索 | `EtgMultiplayerRooms.cs`、`EtgMultiplayerRoomPresentation.cs` | 批次 R2/R11；`D4b`/`D22` 刻意设计 | 分头探索 + 战斗房各自封锁是**故意**的 |
| 秘密房 / 迷你奖励房 | `EtgMultiplayerRoomPresentation.cs` 等 | 台账 §2 `P5-20`（源码取证收口）、`P5-21`（多轮四端通过） | 秘密房随种子的主张改由 A 级源码支撑 |
| 矿车（4 人共乘 / 唯一驾驶权） | `EtgMultiplayerMineCart.cs`、`MineCartSeats.cs`（`D27`） | 台账 §2 `P4-8`：`run=20260920-135552-930` 四端全绿 + 三条 `VERIFIED cart:` | 乘员原生槽按裁定处置 |
| 宝箱传送器 / 地图点选传送 / 回程裂隙 | `EtgMultiplayerChestCarry.cs` + `ChestCarryWire.cs`（`0x9B–0x9D`）、`EtgMultiplayerMapTeleport.cs` + `MapTeleportWire.cs`（`0xA2/0xA3`） | 台账 §2 `P5-19`：宝箱传送 A 级；地图传送 `run=20260922-142404-796` 四端全绿；回程裂隙 `r1-20260922-191254-745`（76/76·75/75·58/58·58/58，failures=0） | 只允许跳到**已访问**房间（用户裁定）；「替换语义」无活体读数（A 级依据 + `src/` 零引用反证） |
| LotJ 镰刀弹幕纳入敌人弹丸通道 | 弹丸通道扩到 LotJ（`IsLotJBank` 短路 + `TrapOwnerFamily`） | 台账 §2 `P5-19` 裁定②：`curse -ExtraArgs '-etgm-lotj 1'` 两跑全绿（`20260922-141321-540`、`20260922-141546-396`） | 抑制 fail-open 两形态互证 |

### 3.6 进度、NPC 与元进度

| 功能 | 实现 | 证据 | 边界 |
|---|---|---|---|
| 拾取 / 个人份额 / 共享 | `EtgMultiplayerPickups.cs`、`EtgMultiplayerSharing.cs`、`EtgMultiplayerPickupHighlight.cs`、`EtgMultiplayerPickupState.cs` | 台账 §2 `P2-4`/`H3`、`P2-5`/`H4`（含"迟加入者的个人副本可被共享"）；F.173/F.174/F.176 | `D5`/`D6`：每人一份、丢弃需按 F 才公开 |
| 掉落信息 / 高亮面板 | `EtgMultiplayerDropInfoPanel.cs`、`EtgMultiplayerDropInfoText.cs` | 台账「四个 UI 问题逐条修好并验证」（F.177） | — |
| 货币 / 金币 claim / 收入 | `EtgMultiplayerCurrency.cs`、`EtgMultiplayerIncome.cs` | 台账 §2 `P2-6`/`H5`（host-resume + 现场造币 + 结果包回滚）、`V-4`（弱网兜底） | 商店**有意不同步**（`D1`/`D2`） |
| 神龛（14 种 + 兜底家族） | `EtgMultiplayerShrines.cs`、`EtgMultiplayerShrineRules.cs`、`EtgMultiplayerShrineMeta.cs`（`0x96/0x97`） | 台账 §2 `P5-7`–`P5-9`（17 行规则；「已用过」是全队共享一次性状态） | 传送时其他玩家在交互神龛的竞态：A 级取证 + 用户裁定关闭 |
| Magnificence | `EtgMultiplayerMagnificence.cs`（717 行 + 4 钩子 + 2 加法 opcode） | 台账 §2 `P5-10`：公式**独立探针 34/34 逐格一致**（`build/probe-magnificence-20260920-132821/`） | — |
| 生命分配器 | `EtgMultiplayerHeartStorage.cs` + `HeartStorageWire.cs`（`0x98/0x99/0x9A`） | 台账 §2 `P5-11`（每玩家存储 + 满血存心 / 取回 / 每层重置） | gate 默认关（按裁定） |
| 同伴 / 宠物 / Guon | `EtgMultiplayerCompanions.cs` + `CompanionsWire.cs` | 台账 §2 `P5-12`、`P5-13`（identity = `AIActor.EnemyGuid`） | — |
| NPC 交互与对话 | `P5-14` 通用钩子框架 | 台账 §2 `P5-14`；`D29` 邪教徒门禁取消（`P4-6`） | — |
| Tailor 电梯 / 捷径 | 材料提交走原生 FSM；捷径会话内按 host 放行（`D33`） | 台账 §2 `P5-16`：`sign` 在第 2 层 GUNGEON 到达厅出现，非主机端**真的交出了材料**（`nativeDetect/nativeTake/nativeTakeOk=1`、`flag=SHERPA_UNLOCK1_COMPLETE`） | 解锁**各机独立**（`D32`/`D33`） |
| 铁匠 Bullet 四部件 | 无新增协议：持有走通用物品通道，交付走原生 FSM（与 `P5-16` 同型） | 台账 §2 `P5-15`：Forge 铁匠交付四端实跑三轮全过（`20260922-035903-173`/`040632-490`/`041714-648`），含「非主机交的正是它本局原生拾到的那件」 | 两条元进度语义按用户裁定"不动"；`ArcaneGunpowder` 持有者死亡消失是原生行为（不做夹具覆盖） |
| Past（过去） | 按 `D30` 范围 | 台账 §2 `P5-18` | 原版只编码 1 个搭档槽位 |
| 电梯房保存按钮 + 元进度 | `EtgMultiplayerFloors.cs`、`EtgMultiplayerCheckpointTransfer.cs` | 台账 §2 `P5-17`：保存链路实测跑通；**并修掉**"层末电梯房保存按钮导致四端永久卡死"的软锁 | 元进度各机独立（`D32`/`D33`） |
| 商店消费持久化时机 | `V-5` 验证项 | 台账 §2 `V-5`：纯本地扣款会落盘，风险不成立 | 商店不同步（`D1`/`D2`） |

### 3.7 断线、重连、续局与保存退出

| 功能 | 实现 | 证据 | 边界 |
|---|---|---|---|
| 断线重连 | `EtgMultiplayerReconnect.cs`、`EtgMultiplayerRecoveryState.cs`、`EtgMultiplayerRecoveryJournal.cs`、`EtgMultiplayerRecoveryReadiness.cs` | README v0.8.x（5 种重连场景：同层 / 换层 / 未确认丢弃返还 / 断网 / 长断网自动重连） | 受控本地测试 |
| 重连后选错角色 | 强制回断线前角色（用户裁定维持现状） | 台账 §2 引 F.146：两条路径各 12 条 VERIFIED + `FOUR-PLAYER-PASS` | — |
| 主机检查点续局 | `EtgMultiplayerHostCheckpointState.cs`、`EtgMultiplayerHostContinuation.cs`、`EtgMultiplayerCheckpointTransfer.cs`（`0x0E` 分片传输） | README v0.8.1 + 台账 | 尚未覆盖完整原地房间/敌人状态、快速重开后的第一层检查点 |
| 保存退出（各自存各自退） | `src/EtgMultiplayerMenu.cs:177-192`（客户端分支在复位前按 M4 语义三连发 `MsgLeaveSession`） | 台账 §4 第 2 条：连续两跑判绿 `run=20260922-155016-393`、`20260922-160201-042`（`VERIFIED save-exit …`） | 主机从暂停菜单退出仍按既有语义**解散全员**（会话结束） |
| 暂停退出（主机分支回归） | 同上 | `run=20260922-160752-165`（44/44×4） | — |
| 座位释放 / 离开会话 | `EtgMultiplayerSessionLeave.cs` | 同上（`Departed seat released (explicit-leave)`） | — |
| 团灭重开 | `EtgMultiplayerRestart.cs` | README + 批次 R2 | — |

### 3.8 HUD / UI 与可用性

| 功能 | 实现 | 证据 | 边界 |
|---|---|---|---|
| 四人名单 + 延迟列 | `EtgMultiplayerHud.cs`、`EtgMultiplayerScoreboard.cs`；**Host 权威** ping 表（心跳尾部 9 字节块，5s 窗口） | 台账「Ping 计算与同步改为 Host 权威」：四端同一时刻逐字节一致 `s0=-- s1=23ms s2=22ms s3=80ms`（`run=20260922-002128-861`） | 主机自身那行恒 `--`；客户端读 5s 广播快照（A 级 `EtgMultiplayerHud.cs:206`） |
| 分辨率自适应 | 提示/toast 10 处绘制点复用 `HudScale()`；消耗品 HUD 原生自适应（不需改） | 台账 `P5-27`：三档 1080p/1440p/2160p 实测，比值与 `round(base×s)` 公式**逐像素吻合**（F.150） | 真 2160p 需用引擎帧缓冲截图（桌面截图会被物理屏裁切） |
| 联机面板 / 提示 / 横幅 | `EtgMultiplayerUiSkin.cs`、`EtgMultiplayerLobbyPanel.cs`、`EtgMultiplayerMinimap.cs` | A + C（截图判读） | 全部经 `OnGUI` 自绘 |
| 按键与入口 | 长按 E 救援、F 公开装备、F9 面板、F10 邀请、ESC → 退出当前联机、菜单「重新加入上一局」 | `安装与联机教程.md` §四；`EtgMultiplayerKeyOptions.cs`（可改键） | — |
| 诊断面板 | F9 保留诊断面板；`Debug.Enabled` / `-etgm-debug`；diag 行计数器**有界** | 台账 §2 `P6-2` | 不用"日志行有没有出现"当结论 |

### 3.9 4P 专属裁定落地（`D` 系列，台账 §2 P4 组）

| 决策 | 内容 | 状态 |
|---|---|---|
| `D17` / `D36` | 敌人弹速倍率回到 ×1.0（Turbo ×1.3 只由主机挂一份） | ✅ 四端读数一致 |
| `D18` / `D19` | 免改项（按裁定不改） | ✅ A 级复核 + 实跑无回归 |
| `D26` | 4P 敌人血量 ×1.5 + Boss DPS 上限 ×2 | ✅ 两项均有实测读数 |
| `D34` | Mimic 判定取四人 Curse **均值**（取消求和） | ✅ |
| `D21` / `D28` | Vorpal 取自己 / 每人独立装备 | ✅ |
| `D29` | 邪教徒 NPC 门禁取消（拓扑上结构性已满足） | ✅ |
| `D31` / `D32` | 元货币与账目各自独立 | ✅ |
| `D27` | 矿车容量 4 / 驾驶权唯一 | ✅ 三条 `VERIFIED` |
| `D25` | Magnificence 公式 | ✅ 独立探针 34/34 |
| `D33` | 捷径解锁各机独立，会话内按 host 放行 | ✅ |
| `D30` | Past 范围 | ✅ |
| `D37` | 商店消费持久化时机 | ✅ `V-5` |

### 3.10 工程与验证基建（支撑上面全部结论）

| 项 | 内容 | 证据 |
|---|---|---|
| 构建 | `build_and_run.ps1`（`-BuildOnly` / `-DeployOnly`）；C# 5 / CLR 2.0 + 游戏自带 `mscorlib`；编译失败**不部署** | README + 台账 §0 |
| 候选指纹 | `build/make_candidate.ps1` 出候选 profile，跑测带 `-CandidateProfile`（否则被 `R1_INVALID candidate input differs` 挡下） | 台账 §0.4 |
| 分发包工具 | `build/make_dist.py`：校验 build==deployed → 组包 → 生成 `构建信息.txt`/`SHA256SUMS.txt` → 打 zip → **解包复核** | `files=19 mismatched=0 OK` |
| 宣传片工具链 | `dist/promo/tools/{window_rects,take,compose}.py`：量客户区几何 → `ddagrab + h264_amf` 录制 → 2×2 拼 1920×1080（1:1 像素） | `dist/promo/说明.md` |
| 测试地牢 / 用例 | `tests/run_r1_dungeon.ps1`（T06/T08/T10 等 case set）、`tests/run_four_player.ps1`（多场景：foyer/routes/pickups/currency/deaths/boss/altboss/cart/curse/progression/saveexit-rejoin/stutter/弱网…） | 台账 §0.4、§2 |
| 四端实跑纪律 | 每次跑：`STUTTER` 帧时（p95>50ms 告警、>120ms 判失败）+ 随机时刻四窗口截图 + 四画面一致性核对 | 台账 §0.4（R1/R3） |
| 离线门 | R2 `11/11+11/11`、R4 `51 cases / 0 failures`、`env_vis 27 cases OK`、可达性 `values=120 reachable=120`、`_rev65_check`（`protocol=65 recovery=6`） | 台账 §2 各处；本轮候选 `r8-e149e052cca0-p65-*` |
| 证据归档 | 每跑产物 `build/four-player/<runId>/`（逐端 `player.log`、`*-result.tsv`、`stutter-summary.csv`）；截图 `build/visual/visual-<时间戳>/` | 台账 §0.4/§0.5 |
| 台账纪律 | 完成定义（DoD）、失败 attempt **全部保留**、不得删断言 / FAIL 改 SKIP、"遗留"必须写清边界 | 台账 §0.2–§0.4 |

---

## 4. 刻意如此（**不要当 bug 修**）

以下都是**受保护的设计决策**（台账 §0.6 与提示词 §3.2 的 `D` 系列）：

| 决策 | 含义 |
|---|---|
| `D1` / `D2` | **商店有意不做同步**（各机本地 RNG、本地扣款）—— 不是 desync |
| `D4b` / `D22` | **四人分头探索 + 战斗房各自封锁**是专门设计 |
| `D5` / `D6` | 每人一份个人份额；丢弃需按 F 才公开 |
| `D7` | 固定任务奖励不随机化 |
| `D8` | 地面掉落特效各端本地计算 |
| `D9` | 只描角色、不描武器 |
| `D29` | 邪教徒 NPC 门禁已取消（每进程一玩家 ⇒ 每个本地玩家都是"玩家 1"） |
| `D32` / `D33` | 元货币 / 解锁**各机独立**；捷径在会话内按 host 放行 |
| `P5-25②` | 玩家 6 种 meter **只喂表现**（火星/烟/颜色），永不作为判定输入（用户 2026-09-22 裁定） |
| 存档 | 联机局**不写入单机存档位**（教程 §七） |

---

## 5. 未完成 / 未验收（**不得据此宣称已完成**）

### 5.1 未关闭红项

| 项 | 现状 | 出处 |
|---|---|---|
| **`W-7`** `-Scenario boss` 两跑两红 | 客户端夹具在奖励阶段 `NullReferenceException`（`tests/FourPlayerBossScenario.cs:626`，`FindPersonalBossEquipment(-1)` 在捡完 Master Round 后返回 null）⇒ 客户端退出 ⇒ 主机 `boss-rewards-visible` 超时。**产品面在同一跑里全绿**（死亡同步 / 客户端死亡表现 / 奖励所有权 / 每人一份 Master Round）。待判别：① 夹具假设错（提前取 `reward` + 具名断言）② 产品误删同 owner 注册。另：run 1 的 `boss-rocket-*` 超时说明 rocket 阶段也有时序脆弱性 | 台账 §3.1 / §4 第 0 条；`run=20260922-200710-586`、`20260922-200910-814` |

### 5.2 外部条件缺口（用户裁定：如实记录，不冒充通过）

- **真实四机 + 公网长时（20 分钟以上）联机**：未验收。
- **Steam 跨账号 / 跨网络真实 P2P**：开发环境只有一个 Steam 账号 ⇒ 未实测（`R13` 已完成的只是能力实现）。
- **跨 NAT**：未验收（IP 直连需端口转发或 ZeroTier）。
- 现有全部 C 级证据 = 同机四进程 + 真实 UDP 回环 / 弱网代理。

### 5.3 结构性不可达（**不是"没做"**，是这一版资源集里没有可实现的来源）

| 项 | 证据 |
|---|---|
| `SimpleTurretController` | 30 bundles / 4207 assets 扫描，9 个候选全部否决 ⇒ 全资源集不可达 |
| Veteran 变体 prefab | `VETERAN prefab scan: bundles=30/30 assets=4207 hits=0`（`run=20260922-020404-308`）；同次扫描 `simpleTurret` 命中 9、`GunberMuncher` 命中 5 ⇒ 扫描有效 |
| `Weaken` / `Encheesed` / `Petrified` 标识符 | 装配级逐字节计数命中 0（`Fear` 只存在于逃跑行为/VFX，不是 `GameActorEffect` 标识符） |

### 5.4 已如实声明的观测缺口（有 A 级结论，但没有活体读数）

| 缺口 | 为什么不补 |
|---|---|
| Return rift「替换语义」（第二次传送换绑、旧裂隙熄灭） | 夹具不补第二轮传送（实测把客户端压到 p95≈48.5ms 并诱发掉线）；`src/` 对该套状态零引用 ⇒ Mod 不可能改坏；夹具留 `MAPTELEPORT-RETURN-GAP` 明示 |
| 传送后 LotJ 真的到达 / 途中零开火 | 原生召唤门槛 `totalCurse2 >= 10`，而现有会传送的阶段跑在 `curse=0` ⇒ 读数只会"不适用" |
| 传送落进诅咒罐圈内 | 传送落点由 `TeleporterPrototypeItem` 随机选房，"落点房里恰好有一口罐"不可控 |
| `ArcaneGunpowder` 持有者死亡消失 | 原生行为，用户裁定不做夹具覆盖 |
| 平铺弹丸（tiled）跨端可见 | 夹具锁不到可判复现体（产品侧捕获 + `0x77` 投递已成立），本 build 记**声明式缺口** |
| 敌人染色 bit4 的**真实来源**（`BroEnrage`/shader 属性名） | 用夹具自造来源代表同一判据，未逐个跑真实敌人 |

### 5.5 历史编号说明（避免误读旧文件）

- `docs/execution-todo-2026-09-19.md` 里带 `- [ ]` 的 **`C-` / `L-` / `N-` / `Q-` / `T-` / `M-` / `X-` 组**位于该文件末尾的 **「附 G：恢复残片（旧修订段落，原文保留）」**，是 2026-09-21 03:20 台账事故后按原文保留的**历史修订段**，不是当前待办。
  它们多数已由新编号条目覆盖（例：`C-3`→`P5-3`、`C-4`/`X-5`→`P5-4`、`Q-1`→`P5-14`、`T-2`→`P5-19` 遗留 3、`T-3`/`T-4`→`P5-19` 遗留 4/5、`N-7`→`P5-22`、`E-4`→`D32`/`D33` 语义）。
- **当前待办以 `docs/execution-todo-2026-09-21.md` 为准**（本文即按它整理）。
- 旧文件里出现的 `#12`/`#13`/`#15`/`#16` 等编号是 2026-09-21「★ 用户裁定」批次的**临时编号**；其对应问题在新台账里已不再列为未关闭红项
  （例：环境侧收口见台账 §2 的 `P2-1`/`P2-2` —— 环境事务 exactly-once 用例含 100 次重发去重、四端 PASS）。**不要**再从旧文件里把它们当成待办。
- 该文件另有 614 处行段占位 `<!-- [恢复缺口 行约 A–B] -->`（事故中未恢复的**过程记录段**，只增不减、不猜内容），不影响任何产品结论。

---

## 6. 证据索引（本文引用到的主要 runId）

| runId / 目录 | 内容 | 结果 |
|---|---|---|
| `r1-20260922-191254-745` | 地图点选传送 + 回程裂隙（routes） | `FOUR-PLAYER-PASS`（76/76·75/75·58/58·58/58，failures=0） |
| `r1-20260922-172442-366` | `T06-01` 敌人染色 bit4 探针 + 中毒/燃烧负对照 | `infra=PASS product=PASS`（A87/B86/C89/D88） |
| `r1-20260922-134350-861` | R1 `T10-01`（`W-1` 批次回归） | `infra=PASS product=PASS` |
| `20260922-133631-051` | deaths 档（死亡描述符可靠流读数闭环） | `FOUR-PLAYER-PASS`（110/102/102/102） |
| `r1-20260922-112803-366` | `W-5` 夹具复位修复 | 该 case set **首次** `infra=PASS` |
| `20260922-034250-589` / `034712-310` | `-Scenario cart` + `env-vis cart` 门 | `FOUR-PLAYER-PASS`，`ENV-VIS-CROSS-END-OK kind=cart` |
| `r1-20260922-034823-714` | `T10-01`（外观判据替换后复跑） | `product=PASS`、`ENV-VIS-CROSS-END-OK` |
| `20260922-035903-173` / `040632-490` / `041714-648` | Forge 铁匠部件交付（三轮） | 全 `FOUR-PLAYER-PASS` |
| `20260922-155016-393` / `160201-042` | 保存退出三要求（各自存各自退 / 回队友层 / 存档态装备） | 连续两跑 `FOUR-PLAYER-PASS` |
| `20260922-160752-165` / `161007-446` / `161253-179` | 联合回归（pause-exit / foyer ×2） | 全绿 |
| `20260922-141321-540` / `141546-396` | LotJ 镰刀弹幕纳入弹丸通道 | 两跑 `FOUR-PLAYER-PASS` |
| `20260922-142404-796` | 地图点选传送（routes，attempt2） | 四端全绿（A65/B64/C56/D56） |
| `20260922-002128-861` | Host 权威 ping 表 | 四端逐字节一致 |
| `20260922-020719-483` | 层倍率血量读数（`W-4`） | 四端逐字相同、跨层跟着变 |
| `20260922-020404-308` | Veteran 扫描（`W-3`） | `hits=0`（扫描有效性由对照组证明） |
| `20260921-185613-711` | LotJ 定向夹具（`P5-5`） | `FOUR-PLAYER-PASS`（A45/B42/C42/D42） |
| `20260921-084948-253` | 蓄力 / 光束跨端可见取证 | 蓄力 2 绿 1 未测到；光束四形态全绿 |
| `20260921-183109-653` | `V-1②` 弱网每连接发送/解码计数 | 弱网读到非零、单调增 |
| `20260920-130751-901` | Master Round 每人一份（`V-3b`） | 四端各自拿到 |
| `20260920-124034-398` | Boss DPS 上限 ×2（`D26`） | `bossCap=60` 与表格一致 |
| `20260920-135552-930` | 矿车（`D27`） | 四端全绿 + 三条 `VERIFIED cart:` |
| `20260922-201346-843` / `201444-336` / `201609-829` / `201800-032` | 宣传片素材（foyer / routes / pickups / deaths） | 全 `FOUR-PLAYER-PASS` |
| `20260922-200710-586` / `200910-814` | `W-7` 两跑两红（**未关闭**） | 夹具侧红，产品面同跑全绿 |

产物路径约定：实跑 `build/four-player/<runId>/`；截图 `build/visual/visual-<时间戳>/`；离线探针 `build/probe-*/`。

---

## 7. 维护约定

1. 本文件是**转写视图**，权威状态始终在 `docs/execution-todo-2026-09-21.md`（或其后继台账）。
2. 台账条目关闭/重开时，**同步更新本文**对应行（§2 速览 + §3 明细 + §5 未完成）。
3. 新发现的红项按 `W-n` 续编进台账，并**必须**出现在本文 §5.1（不得只留在台账里）。
4. 任何"通过"的表述都要带**证据等级与 runId**；无 runId 的结论只能写"未取证"。
5. 版本号 / 协议 / DLL 哈希变化时，更新本文 §1 与 `dist/` 内的 `构建信息.txt`、`安装与联机教程.md`。
