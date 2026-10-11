# 联机 Mod 代码复审 + 动画同步覆盖盘点（2026-09-19）

> 本文档承接 `nonhost-progressive-lag-analysis-2026-09-19.md`（已定位"非主机随战斗加深越来越卡"）。
> 这里做两件事：
> **第一部分**——对全部联机源文件做完整复审，列出除已知卡顿根因之外的其它真实 bug。
> **第二部分**——结合官方 Wiki 梳理《Enter the Gungeon》需要动画/表现同步的内容清单，并对照当前实现标注"已做/部分/未做"。

---

# 第一部分：代码复审发现（按严重度排序）

复审覆盖 `multiplayer_mod/src/` 全部约 80 个源文件。以下均为可从代码直接证实的逻辑 bug，已剔除风格问题与猜测项。
**已排除（上一轮已定位，不再重复）**：主机命中限速队列→客户端重传雪球（deferred 堆积）；0x53 在收包泵同步执行。

## 高危（数据/状态错误，直接影响联机正确性）

### H1. 主机环境请求幂等屏障跨层被击破 —— `ClearEnvironmentState` 漏清 `environmentLedger`
- 位置：`EtgMultiplayerEnvironment.cs:2207`（`ClearEnvironmentState`）
- 问题：主机对客户端破坏请求的去重靠每连接 `TransactionLedger environmentLedger`（`HandleEnvironmentRequest` 在 701-742 用 `IsNew/Admit` 拦截重放），但 `ClearEnvironmentState` 清了 `pendingHostEnvironmentRequests` 却**不清 ledger**。同时 `environmentRequestCounter`（客户端事务号，:69）也不复位，跨层单调递增。叠加后：旧楼层已 `Admit` 的 txn 在新楼层永久留在 ledger，`IsNew(txn)==false` 直接回 `Applied`——**主机根本没执行破坏，客户端却收到终态确认**，新楼层的破坏请求被旧楼层记录吃掉。
- 后果：跨层串扰 + 假确认。这正是真实日志中大量 "Environment request expired without a host response" 与 "target found=False" 的直接来源之一。

### H2. `environmentRequestCounter` 不参与任何楼层/会话清理
- 位置：`EtgMultiplayerEnvironment.cs:69`（定义）、`:2207`（清理缺失）
- 问题：与 H1 是同一事务体系的另一半。"请求已发但 ACK 丢失、重试到期"路径（`TickEnvironmentRequests` 1430-1463：busy 应答只 return 不删条目，靠 5s 总超时退出）跨层后，主机 ledger 里对应 txn 是"已 Admit 但从未应用"（队列随楼层清空），ledger 与 counter 永久错位。两个状态必须同生命周期清理，当前两边都没做对。

### H3. 拾取结算前置条件不满足时永久丢奖励（含 Boss 奖励）
- 位置：`EtgMultiplayerPickups.cs:807` `FinishClientPickupOutcome`
- 问题：`mine==true` 但 `!LocalVitalsReady() || mySlot==0 || localDowned || settlementPending || settlementFinalized` 时直接 `return`，`pickupOutcomes[id]` 已登记但没有任何 tick 会再次调用它；同时 `HandlePickupRemove:784` 对已在 `pickupOutcomes` 的 id 直接 return，主机重发也被吞。玩家在获胜拾取到达瞬间恰好倒地/结算中/生命未就绪 → 该装备**永久消失**，主机永远等不到 ACK 空转重发。状态机缺"延迟到条件满足再完成"的路径。

### H4. 迟加入玩家的未共享拾取对全队不可见也不可共享
- 位置：`EtgMultiplayerPickups.cs:130`（TrackPickup）+ `EtgMultiplayerSharing.cs:43`（NearestPrivatePickup）
- 问题：`RegisterPersonalWorldLoot`（WorldLoot.cs:590-608）只为主机 `ParticipantForSlot` 已知的 slot 生成个人副本；**迟加入者**（主机生成世界掉落之后才注册 participant）在主机侧根本没有条目。其本地原生掉落被打上 `owner=participantId`（私有），而三条共享路径全部要求 `netPickupsById` 有对应条目——主机没有 → 迟加入者捡不起队友副本、自己面前掉落也无法共享。准入按 participant 表过滤，却无补发/补登记路径。

### H5. 金币 claim 跨连接代际丢失 → 交易饿死
- 位置：`EtgMultiplayerCurrency.cs:628` + `EtgMultiplayerSession.cs:666-695`
- 问题：客户端 `clientClaims` 以 2.5s 无限重试，只有收到结果或币消失才移除；但主机侧 `ResetIncomeState` 的 `coinClaims.Clear()`（:2185）在换主机/会话重置时丢掉"已答过的 claimId→答案"记录。重连后同一 claimId 重复到达被当成**新 claim** 重新判定——若币已 terminal，`GrantTeamIncome:799` 直接 return、不回 `MsgCoinResult`，客户端那笔 claim 永远等不到答案，`coinClaimStarved` 无限累积，该次货币对这名玩家永久丢失。注释承诺"答案被记录、重复时回放"，但记录生命周期没越过连接代际。

### H6. 可靠流：非终态 ACK 被立即重传覆盖，永远等不到终态
- 位置：`EtgMultiplayerReliableStream.cs:609-624`（`Acknowledge`）
- 问题：`Acknowledge` 把非终态（Accepted/Executing）写进 entry 后仍留在 outbox，但重传定时基于不变的 `FirstSentAt`。接收端对 `Accepted` 槽重传一律回 `Duplicate`（:283-288），映射回发送端仍非终态，entry 永远收不到 `Executed/Aborted`，`seqByKey/outbox` 只增不减，最终撑爆发送窗口且该业务 id 永远无法重新入队。

### H7. 可靠流：重复事务同 key 重入被静默蒸发
- 位置：`EtgMultiplayerReliableStream.cs:241,257-288,546-560`
- 问题：`Enqueue` 同一业务 key 重入时若原 entry 已被 `Acknowledge` 终态移除（`seqByKey.Remove`），直接返回 existing 序号而**不重新入队**——该序号已不属于任何 outbox entry，后续 ACK/重传查无此物，业务结果永久丢失。

### H8. 客户端断线重连后整条可靠事务流序号空间永久错位
- 位置：`EtgMultiplayerSession.cs:505-511`（`ReconnectCurrentClient`）
- 问题：重连只清 `peers/remotePlayers/mySlot`，**没有**重置 `ReliableTransactionSender/Receiver`，也没通过恢复握手交换 `nextSeq/terminalPrefix`。主机 sender 的 `nextSeq` 已前进，客户端 receiver 的 `terminalPrefix` 仍是旧值（或反之），触发 `NeedBaseline` 死循环，而恢复握手本身也被这条错位的流携带——"要恢复必须先恢复"的死锁。

## 中危（特定边界下出错 / 资源累积）

### M1. 延后命中应用漏设 `landingRemoteHit`
- `EtgMultiplayerCombat.cs:586-588`。内联路径在 try/finally 设 `landingRemoteHit=true`，延后路径（694-702）只设 `applyingHitSlot` 没设它。嵌套 ApplyDamage 时"内层覆盖外层"防护缺失（`applyingHitSlot` 兜底使归属大致正确，故中危）。

### M2. `EndBossPortraitEarly` 每帧重复调用
- `EtgMultiplayerBosses.cs:273-278`。intro 越过 portrait 相位后**每 tick**都调一次，无一次性守卫。原生方法若非幂等会导致 portrait 无法停留或反复触发结束副作用。

### M3. `HandleProjectileRemove` 按 `packet[6]` 计数循环无越界检查
- `EtgMultiplayerProjectiles.cs:678-680`。本模块其它接收路径都有 `off+Size>data.Length` 检查，唯独这里没有——一个被错误拼接的 0x31 包即可抛 `ArgumentOutOfRangeException` 中断处理循环。

### M4. `PickupOutcome.acknowledged` 等不到断线者 ACK，驻留到换层
- `EtgMultiplayerPickups.cs` + `EtgMultiplayerSession.cs:687 RemoveRemotePlayer`。`RemoveRemotePlayer/DiscardConnectionWork` 只清连接级队列，不把已断线 slot 从等待集摘掉也不触发完成判定。获胜者断线时主机每 0.35s 重发针对已不存在连接的结果包直到换层；弱网频繁掉线下逐层累积内存与发送开销。`EtgMultiplayerRocketSync.cs:65` 同模式。

### M5. 模组枪 `collectionHash` 否定缓存永久毒化
- `EtgMultiplayerWeapons.cs:763`（ResolveGunVisualByHash）。hash 查不到写 `gunVisualResourcesByHash[hash]=null` 作否定缓存，无任何路径清除（描述符更新/换层/会话重置都不清）。一次解析失败 → 这把枪在该端**整局**画不出来，后续合法描述符全被这个 null 短路。

### M6. 弹道接触 512 条上限打满后静默丢弃，无降级无逐出
- `EtgMultiplayerVitals.cs:157`（QueueProjectileContact）。主机 8 秒无响应且弹幕密集时，队列被最旧 512 条占满持续重发，**之后所有真实命中都不再上报**，客户端表现为无敌。有界队列但无死信逐出策略。

### M7. 可靠流 `RetransmitsDue` 上限逻辑自相矛盾
- `EtgMultiplayerReliableStream.cs:581-592`。循环条件 `count<max`，内部又判 `count<outSeqs.Length` 才写入。若 `max>outSeqs.Length`，返回的 count 可大于数组长度，调用方按返回值遍历会读到上次残留序号，对早已终态的序号发起重传。

### M8. 可靠接收器 `AbandonMissingHead` 把空洞标 Aborted 并推进 prefix
- `EtgMultiplayerReliableStream.cs:370-392`。对 `seq==terminalPrefix` 且 slots 没有的序号直接 `decided[seq]=Aborted` 并推进 prefix。`Aborted` 是终态，若该序号数据报只是迟到到达，会被当 "covered-terminal-prefix" 返回 `Duplicate`——把一个**从未执行的**事务永久标记为已终态，业务层无从得知它其实没跑。

### M9. Steam↔UDP 双通道切换残留，旧会话包被新会话处理
- `EtgMultiplayerMod.cs:254-281`。`UseUdpTransport/UseSteamTransport` 只改 `activeTransport`，但 `peers` 的 key（UDP=endpoint / Steam=id）不互斥。主机侧 `HandlePacket` 在 `hosting` 分支直接收任何 `peers` 里已有 handle——Steam 旧 peer 的迟发包会被当合法包处理，携带旧 slot/旧 originBinding 污染新会话（`:553-556` 的 originBinding 校验只在 `data.Length>=PacketSize+4` 才生效，更短控制包直接绕过）。

### M10. 内核缓冲溢出后数据报静默丢失，上层无重同步
- `EtgMultiplayerUdpTransport.cs:110,72`；`EtgMultiplayerMod.cs:3410-3414,3538-3551`。`Available` 与 `Receive` 之间非原子；4MiB `ReceiveBufferSize` 只是请求值（Windows 可能 clamp，无回读校验）。`PumpReceive` 硬预算耗尽 break 把剩余留在内核；某帧卡顿超过缓冲窗口内核直接丢包——若丢的是 `MsgGoopBaselineBegin/Chunk/End` 这类有序不可重组传输，上层只有计数（`goopBaselineBacklogDrops/pumpHardStop` 只加不减）没有补偿重传机制。**真实日志 kernelPendingBytesMax=1.7MB 说明此路径已被真实触发。**

### M11. Goop baseline 接收态只在两条成功路径清理，换层残留
- `EtgMultiplayerGoopBaseline.cs:48-53`。`ClearGoopState` 清了 journal/cut/unresolved/definitions，但**不清** `clientGoopBaselineParts/clientGoopBaselineVerifiedIds/clientGoopBaselineId/Hash/Chunks/Floor`（只在新 Begin/hash 失配/完整 End 时清）。换层时主机若基于旧 id 续传，接收端会把上一层部分 chunk 当本层继续拼装（`HandleGoopChunk` 只比 baselineId 不比楼层）——跨层把旧 goop 装进新层。

### M12. 客户端 `pendingEnvironmentSends` 发送队列不在 `ClearEnvironmentState`
- `EtgMultiplayerEnvironment.cs:88`。换层后残留旧楼层破坏请求被照常发出，并以换层时刻为 `firstSentAt` 重新注册事务——把已作废楼层的攻击在新层重发一轮（H1/H2 错位时最危险的输入来源）。

## 低危（正确性/健壮性瑕疵）

- **L1** `EtgMultiplayerBosses.cs:374-375`：跨字典复用同一 `sprite` 变量销毁，用 intro sprite 的引用判 gun 的销毁条件。
- **L2** `EtgMultiplayerCombat.cs:765-777`：`settlementPending` 全局豁免 pending 命中过期，结算期间以 0.15s 间隔无限重发。
- **L3** `EtgMultiplayerCurrency.cs:453/1632`：`worldCoins>=1024` 打满后新币 spawn 静默丢弃且主机不重发，账本分叉到下个 baseline。
- **L4** `EtgMultiplayerActiveEffects.cs:1128-1152`：profile 7/8 的 `pendingEscape*/pendingSummon*` 在请求本地放弃时不同步清空，残留 RoomHandler 引用阻止 GC。
- **L5** `EtgMultiplayerWorkScheduler.cs:881-896`：预算扣减用 estimate 而非 actual 记账，实际成本持续高于估算时一帧 bulk 实际墙钟可超 share 2 倍，与"charged by measured union"注释不符。
- **L6** `EtgMultiplayerProfiler.cs:980-1027`：`Report()` 每 10s 全量排序+分配在主线程，profiler 自身分配被 `perfGcStalls` 捕获但无法归因，形成"越卡越报、越报越卡"。
- **L7** `EtgMultiplayerProfiler.cs:336-337,963-973`：`perfFrameWorkMs` 只在 `PerfReset` 清，而 `profileFrameMaxMs<=22.0` 不触发 Report/Reset 时跨窗口累计，下一窗口首帧误把上窗口工作量算进本帧，误判超预算。
- **L8** `EtgMultiplayerUdpTransport.cs:179-181`：handle id 回绕保护无效，`handleCounter` 溢出为负仍被认为有效，句柄稳定性承诺被打破。
- **L9** `EtgMultiplayerSteamTransport.cs:369-378`：`Close` 不清 `failedPeers`（只有 `CloseAll` 清），单 peer 反复失败→Close→重连让 `failedPeers` 只增不减。
- **L10** `EtgMultiplayerReconnect.cs:482-495`：恢复 ACK 用入包来源 `source` 而非 `peer.handle`，NAT 下地址变化会造成同一玩家双连接。

## 复审结论与"越来越卡"的关联
除上一轮的命中重传雪球外，本轮复审揭示**第二条独立的内存/状态膨胀链**：
**H1/H2/M11/M12（环境+goop 跨层残留）+ M4/M5（断线等待集、否定缓存毒化）** 都会让客户端字典随楼层数和游玩时长单调增长。它们不是帧率主因（主因仍是 combat 相位 13–16ms/帧），但会放大每帧查找成本并造成跨层串扰，建议与卡顿修复同批处理。

---

# 第二部分：需要动画/表现同步的内容清单（对照官方 Wiki）

Wiki 来源：Gungeoneers / Skins 页（MediaWiki API 抓取）。游戏视觉基于 **tk2d**（`tk2dSprite`/`tk2dSpriteAnimator`），联机要"远端看到的和我本地一致"，就要把下列会产生动画/表现的内容同步到各端。

## 当前实现的两条动画同步通道（已确认存在）
1. **玩家 ghost 身体动画**：pose 包 `[7]=clip 索引, [8]=帧相位, FlipX, sprLocalX 锚点补偿`（README:91/233，`EtgMultiplayerMod.cs:144-150,2596-2612`）。接收端 `ApplyEnemyBodyFrame` 按 (collection, spriteId) 对直接写帧，**不重放原生动画事件**（避免重复出子弹/音效）。
2. **敌人快照动画**：`0x10 ENEMY_SNAP` 每项含 `flip, clip, frame`（README:133），副本端冻结 sprite 后按帧驱动（`EtgMultiplayerMod.cs:2633-2660`）。

## A. 玩家角色（Gungeoneers）
9 名角色：Marine / Pilot / Hunter / Convict / Cultist(原版联机) / Bullet / Robot / Paradox / Gunslinger。

| 内容 | 需要同步的表现 | 当前状态 |
|---|---|---|
| 基础动作（idle/run/朝向变体） | clip 索引+帧相位+FlipX+锚点 | **已做**（ghost 帧驱动） |
| 翻滚（Dodge Roll） | 翻滚 clip + i-frame 期表现 | **已做**（走同一 clip 同步；README:101 传送在翻滚时禁用） |
| 开火/后坐/枪口火光 | muzzle flash、recoil | **部分**（枪描述符含 hand/muzzle 锚点；后坐/火光为本地 VFX） |
| 装填（Reload） | 装填 clip（部分枪有独立装填动画） | **部分**（clip 同步覆盖，但无专门 reload 事件通道） |
| 受击硬直/闪红 | 受击 flinch、闪白 | **部分**（`EtgMultiplayerPlayerPresentation` 有 flash） |
| 死亡/倒地（downed） | 灰化、隐藏枪、倒地 clip | **已做**（downedFrames/downedGrey/downedGunHidden 计数器） |
| 复活 | 复活 VFX/clip | **部分**（deaths/revivedDeaths 幂等锚点，完整演出计划 R10） |
| **皮肤/换装（Skins）** | 7 套 alt 服装（Knight/Beastmaster/Jailbird/Rogue/Termbot/Rabbit+Shell/Apple）+ **起始武器皮肤** | **已做**（`charIdentity`+`altCostume`+库名逐帧比对，PROJECT_STATUS:2962-2967 实测通过） |
| 变身（Cormorant / Resourceful Rat / Clown Mask→Dallas） | 整体模型/库替换 | **部分**（`costume=swaps` 计数器存在，非常规变身未逐一验证） |

## B. 敌人 / Boss
| 内容 | 需要同步的表现 | 当前状态 |
|---|---|---|
| 移动/攻击/朝向 | `0x10` flip+clip+frame | **已做** |
| 受击闪白/状态色 | flash、状态覆盖色 | **已做**（`0x8B MsgEnemyStatus`，PROJECT_STATUS:4531 中毒闪烁四端一致） |
| 死亡变体（普通/冻结/碎裂/溶解） | death clip 变体 + shatter VFX | **部分**（变体过线+身体自带 shatter VFX 已验；**冻结系 clip 因资产前提收窄"不可观测"**，PROJECT_STATUS:2861-2888——prefab 动画库没装 `death_freeze/death_shatter`，权威端也只能播 `die`） |
| 尸体（下沉/可踢/爆炸） | corpse 状态/踢动/爆裂 | **已做**（`0x87 CorpseState / 0x89 Kick / 0x8A BlastFx`） |
| Boss 登场演出 | intro 聚集、portrait、开场 | **部分**（BossAssembly 就位；M2 有每帧重复 EndBossPortraitEarly 的 bug） |
| 敌人附加身体件（多部件 Boss、召唤物） | part/anchor/sorting/material | **部分**（计划 §406 列为"同伴/多部件/特殊动画"待覆盖项） |

## C. 同伴 / 宠物 / 跟班（Companions）
Wiki 涉及：Dog(Hunter)、Super Space Turtle、Owl、Chicken、Police Officer、R2G2、Baby Good Shelleton、Phoenix、Blank Companion's Ring 等。

| 内容 | 需要同步的表现 | 当前状态 |
|---|---|---|
| Hunter 的狗 Jr 及其它跟随宠 | 跟随移动+idle/动作动画 | **未做/部分**（源码无 `Companion/Pet/Follower` 专属同步钩子；目前只能靠"它是 owned entity"的通用副本逻辑间接呈现，**远端很可能看不到队友的宠物或宠物无动画**） |
| 战斗型跟班（攻击/发射） | 攻击动画+弹丸 | **未做**（同上，跟班自身弹丸未纳入 `0x77 MsgPlayerShots` 的归属） |

## D. 武器 / 道具表现
| 内容 | 需要同步的表现 | 当前状态 |
|---|---|---|
| 枪外观/朝向 | 枪 sprite + hand/muzzle 锚点 | **已做**（描述符含锚点+clip map 校验） |
| 枪开火弹丸 | 弹丸生成/消亡 | **已做**（`0x77/0x78`） |
| 装填/charge/特殊枪动画 | charge 蓄力、beam 定向 | **部分**（计划 §1474 列 beam End 定向丢包为未关闭项） |
| 主动道具 12 类效果 | 打击/goop圈/线/护盾/治疗/逃脱等 | **部分**（hooks 12/11 PARTIAL，缺一个 hook 的部分本地跑） |
| Blank 消弹 | 全屏消弹+波纹 | **已做**（`EtgMultiplayerBlanks` 可靠事务） |

## E. 环境 / 互动物
| 内容 | 需要同步的表现 | 当前状态 |
|---|---|---|
| 可破坏物/桌子/箱子 | 破坏/掀桌/开箱 | **已做**（host 权威，掀桌推动同步） |
| Goop（水/油/火/毒等） | 地面 blob 表现+点燃 | **部分**（5/5 原语+6/6 变换 hooks，但 M11 baseline 换层残留 + 火焰跟随身体的 sprite 动画对象**未做**，PROJECT_STATUS:5279） |
| 神龛(Shrine)/NPC 互动 | 互动/供奉动画 | **部分**（起始武器皮肤神龛属表现，未单独同步） |
| 电梯/下楼 | 平台集合、出发 | **已做**（Exit gate 全员上台才出发） |

---

## 动画同步缺口总结（建议排期依据）

**真正"没做"且影响联机观感的：**
1. **同伴/宠物系统（C 类）** —— 完全无专属同步，远端看不到队友的狗/跟班或其动画。这是 Wiki 明确列出、玩家高频感知的内容，**优先级最高**。
2. **Goop 火焰等跟随身体的 sprite 动画对象**（E 类）—— 已知未做（PROJECT_STATUS:5279）。
3. **冻结系敌人死亡 clip**（B 类）—— 资产前提收窄，权威端也只能播 `die`，属"游戏资产本身限制"，非 mod 能补。
4. **装填/charge/beam 定向等枪的次级动画**（D 类）—— 计划已列为未关闭项。

**已覆盖但存在 bug 的：** Boss portrait 重复调用（M2）、敌人冻结变体播放受资产限制。

**覆盖良好的：** 玩家基础动作/翻滚/倒地/皮肤换装、敌人移动攻击/受击/中毒闪烁、尸体、Blank、箱子桌子破坏、电梯。

---

## 附：修复优先级建议（综合两部分）
| 优先级 | 项 | 理由 |
|---|---|---|
| P0 | 命中 ACK+幂等（上一轮）+ H6/H7/H8 可靠流 | 直接解卡顿主因，可靠流死锁会放大一切 |
| P0 | H1/H2 环境事务跨层清理 | 真实日志已出现，破坏同步失效 |
| P1 | H3/H4/H5 拾取/货币跨代际丢失 | 玩家奖励/货币永久丢失，体验硬伤 |
| P1 | M10 内核缓冲溢出无补偿 + M11/M12 goop/环境换层残留 | 真实触发（1.7MB 内核积压） |
| P2 | 同伴/宠物同步（C 类新功能） | 观感缺口，工作量独立于 bug 修复 |
| P2 | M4/M5 等待集/否定缓存 | 慢累积，长跑会话才显现 |
| P3 | 各低危 L1-L10 | 随大版本顺手清理 |

